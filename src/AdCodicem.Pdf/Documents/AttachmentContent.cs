using System.IO.Compression;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The data of an embedded file the caller attached (M06, slice 8): read from the caller's stream only as a save writes it,
/// compressed with Flate as it comes, its size and MD5 counted on the way into the embedded file's <c>/Params</c>, which the
/// save writes after the stream (M06, *Attachments and associated files*).
/// </summary>
/// <remarks>
/// <para>
/// A save meets the stream before its <c>/Params</c>: a full rewrite numbers the parameters when it writes the stream's
/// dictionary, which alone refers to them, and an incremental update writes the change set by number, the stream added first
/// (<see cref="PdfAttachmentCollection"/>). <see cref="Write"/> fills <see cref="Parameters"/> — <c>/Size</c> and
/// <c>/CheckSum</c> — once the data is written, before the parameters' turn.
/// </para>
/// <para>
/// Whatever else reads the data — <see cref="GetBytes"/>, which a decode of the stream before a save reaches — reads it whole,
/// from a stream of its own, and fills the parameters too. Keying it for deduplication would read it twice: a copy of pages
/// keys it by identity (<see cref="StructuralKeys"/>).
/// </para>
/// </remarks>
internal sealed class AttachmentContent : PdfStreamData
{
    private static readonly PdfName CheckSum = PdfName.Get("CheckSum");

    private readonly Func<Stream> _open;

    /// <summary>Initializes the data of a file whose bytes <paramref name="open"/> gives.</summary>
    /// <param name="open">Opens the caller's bytes, a new stream each call.</param>
    /// <param name="compress">Whether the data is compressed with Flate, the stream's dictionary naming the filter.</param>
    /// <param name="parameters">The embedded file's <c>/Params</c>, which the data fills.</param>
    public AttachmentContent(Func<Stream> open, bool compress, PdfDictionary parameters)
    {
        _open = open;
        Compressed = compress;
        Parameters = parameters;
    }

    /// <summary>Gets a value indicating whether the data is compressed with Flate.</summary>
    public bool Compressed { get; }

    /// <summary>Gets the embedded file's <c>/Params</c>, which writing or reading the data fills with its size and checksum.</summary>
    public PdfDictionary Parameters { get; }

    /// <summary>Gets the encoded length, which only reading the whole data tells: <see cref="GetBytes"/>'s.</summary>
    public override int Length => GetBytes().Length;

    /// <summary>Opens the caller's bytes as they are, not compressed: what reading the attachment before a save gives.</summary>
    /// <exception cref="InvalidOperationException">The caller's callback gave no stream, or one that does not read.</exception>
    public Stream OpenSource()
    {
        var source = _open() ?? throw new InvalidOperationException("The attachment's content callback gave no stream.");

        if (!source.CanRead)
        {
            source.Dispose();
            throw new InvalidOperationException("The attachment's content callback gave a stream that does not read.");
        }

        return source;
    }

    /// <summary>Reads the whole data, from a stream of its own, encoded as the stream's dictionary says, and fills the parameters.</summary>
    public override ReadOnlyMemory<byte> GetBytes()
    {
        using var source = OpenSource();
        using var encoded = new MemoryStream();
        var md5 = new Md5();
        var buffer = new byte[64 * 1024];

        // The compressor is disposed to end its data; the bytes written as they are stay open for what follows.
        using (var compressor = Compressed ? new ZLibStream(encoded, CompressionLevel.Optimal, leaveOpen: true) : null)
        {
            var target = compressor ?? (Stream)encoded;
            int read;

            while ((read = source.Read(buffer)) > 0)
            {
                md5.Append(buffer.AsSpan(0, read));
                target.Write(buffer, 0, read);
            }
        }

        Fill(md5);
        return encoded.GetBuffer().AsMemory(0, (int)encoded.Length);
    }

    /// <summary>
    /// Writes the stream <paramref name="id"/>: its dictionary, then the caller's bytes as they are read, a buffer at a time,
    /// compressed when <see cref="Compressed"/>, under an indirect <c>/Length</c>; then fills the parameters.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="reader">The reader whose operation the save is: its monitor is checked between pieces.</param>
    /// <param name="id">The stream's identifier in the file written.</param>
    /// <param name="dictionary">The stream's dictionary.</param>
    /// <param name="buffer">The copy buffer.</param>
    /// <param name="map">What gives each reference the dictionary holds its identifier in the file written.</param>
    /// <param name="flush">Whether the writer is deferred, flushed through its <c>WriteAsync</c> before each piece.</param>
    /// <param name="cancellationToken">The token given to the asynchronous reads and writes.</param>
    /// <exception cref="InvalidOperationException">The caller's callback gave no stream, or one that does not read.</exception>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    public async ValueTask Write(
        PdfWriter writer, PdfFileReader reader, PdfObjectId id, PdfDictionary dictionary, byte[] buffer, IPdfReferenceMap map, bool flush, CancellationToken cancellationToken)
    {
        var source = OpenSource();

        try
        {
            var body = writer.BeginStream(id, dictionary, length: null, compress: false, map);
            var md5 = new Md5();

            var compressor = Compressed ? new ZLibStream(body, CompressionLevel.Optimal, leaveOpen: true) : null;
            var target = compressor ?? body;

            try
            {
                while (true)
                {
                    reader.Monitor.Check();

                    if (flush)
                    {
                        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }

                    // Deferred, no more than the buffer has room for, so that it holds about its capacity.
                    var room = flush ? Math.Clamp(writer.Room, 1, buffer.Length) : buffer.Length;
                    var read = flush
                        ? await source.ReadAsync(buffer.AsMemory(0, room), cancellationToken).ConfigureAwait(false)
                        : source.Read(buffer, 0, room);

                    if (read == 0)
                    {
                        break;
                    }

                    md5.Append(buffer.AsSpan(0, read));
                    target.Write(buffer, 0, read);
                }
            }
            finally
            {
                // The compressor's last block goes into the data before the stream ends; the body is the writer's to end.
                compressor?.Dispose();
            }

            writer.EndStream();
            Fill(md5);
        }
        finally
        {
            if (flush)
            {
                await source.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                source.Dispose();
            }
        }
    }

    /// <summary>Writes the size and the checksum <paramref name="md5"/> counted into the parameters.</summary>
    private void Fill(Md5 md5)
    {
        var hash = new byte[Md5.HashLength];
        var length = md5.Length;
        md5.Finish(hash);
        Parameters.Set(PdfName.Size, PdfInteger.Create(length));
        Parameters.Set(CheckSum, new PdfString(hash, hexadecimal: true));
    }
}
