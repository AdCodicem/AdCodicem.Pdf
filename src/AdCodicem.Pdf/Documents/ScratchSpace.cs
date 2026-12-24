using System.Buffers;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The scratch storage of one unpacking (<see cref="PdfUnpackOptions.ScratchStorage"/>): one stream, opened when the first
/// member is written, which holds the members decoded one after another, each read through its own window.
/// </summary>
internal sealed class ScratchSpace(PdfScratchStorage storage, long maxLength) : IDisposable
{
    private Stream? _stream;
    private StreamSource? _source;
    private long _length;

    /// <summary>Gets how many bytes were written in all, those removed since included: what the bound counts.</summary>
    public long Written { get; private set; }

    /// <summary>What became of a member's bytes (<see cref="TryAdd"/>).</summary>
    internal enum Result
    {
        /// <summary>They are held whole.</summary>
        Held,

        /// <summary>They pass <see cref="PdfUnpackOptions.MaxScratchLength"/>.</summary>
        PastScratch,

        /// <summary>They pass the bound of one member.</summary>
        PastMember,
    }

    /// <summary>
    /// Copies <paramref name="head"/>, the first bytes read, and the rest of <paramref name="content"/> into the storage and gives its window; nothing of it stays there where it passes a
    /// bound, <paramref name="maxMember"/> its own, or where its reading fails.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The caller's storage opened no stream, or one that does not write, read and seek.
    /// </exception>
    public Result TryAdd(ReadOnlySpan<byte> head, Stream content, long maxMember, ref OperationMonitor monitor, out SourceWindow? window)
    {
        window = null;
        var stream = _stream ??= Open();
        _source ??= new StreamSource(stream);
        var start = _length;
        var length = 0L;
        var buffer = ArrayPool<byte>.Shared.Rent(AttachmentReading.PieceLength);
        var held = false;

        try
        {
            for (var read = head.Length; read > 0; read = content.Read(buffer))
            {
                if (length == 0)
                {
                    head.CopyTo(buffer);
                }

                monitor.Check();

                if (length + read > maxMember)
                {
                    return Result.PastMember;
                }

                if (Written + read > maxLength)
                {
                    return Result.PastScratch;
                }

                // Placed for each piece: a member of a nested portfolio is read from this same stream.
                stream.Position = start + length;
                stream.Write(buffer, 0, read);
                length += read;
                Written += read;
            }

            stream.Flush();
            held = true;
            _length = start + length;
            window = new SourceWindow(_source, start, length);
            return Result.Held;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);

            if (!held)
            {
                stream.SetLength(start);
            }
        }
    }

    /// <summary>Removes the bytes <paramref name="window"/> reads, where nothing was written after them; they stay otherwise.</summary>
    public void Remove(SourceWindow window)
    {
        if (window.EndsAt(_source, _length))
        {
            _length -= window.Length;
            _stream!.SetLength(_length);
        }
    }

    /// <summary>Closes the storage's stream, and with it what it holds.</summary>
    public void Dispose()
    {
        _stream?.Dispose();
        _stream = null;
    }

    private Stream Open()
    {
        var stream = storage switch
        {
            PdfTemporaryFileScratchStorage => SpoolFile.Open(Path.GetTempPath()),
            PdfDirectoryScratchStorage directory => SpoolFile.Open(directory.Directory),
            PdfStreamScratchStorage given => given.OpenStream() ?? throw new InvalidOperationException("The scratch storage's callback gave no stream."),
        };

        if (stream is not { CanRead: true, CanWrite: true, CanSeek: true })
        {
            stream.Dispose();
            throw new InvalidOperationException("The scratch storage's callback gave a stream that does not write, read and seek: a member is written there, then read at any offset.");
        }

        return stream;
    }

    /// <summary>The storage's stream, read at an offset.</summary>
    private sealed class StreamSource(Stream stream) : PdfFileSource
    {
        public override long Length => stream.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            stream.Position = offset;
            return stream.Read(buffer);
        }
    }
}
