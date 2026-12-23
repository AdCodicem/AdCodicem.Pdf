using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Writes a stream's data as it is encoded, a piece at a time: what a full rewrite and an incremental update share.</summary>
internal static class StreamCopy
{
    /// <summary>
    /// Writes stream <paramref name="id"/>, an image's samples made as they are read compressed on the way
    /// (<see cref="PdfStreamData.Samples"/>), any other data copied a piece of <see cref="DocumentRewriter.CopyBufferLength"/> bytes at a
    /// time under the length its data has: the token checked before each piece past the first, and the copy of data longer than
    /// one piece reported as a stage of its own, <see cref="PdfProgressStage.Copying"/>, one unit a byte, within the object's
    /// <see cref="PdfProgressStage.Writing"/>.
    /// </summary>
    /// <param name="writer">The writer the stream goes to.</param>
    /// <param name="reader">The reader whose operation the save is: its monitor checks and reports.</param>
    /// <param name="id">The stream's identifier in the file written.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="buffer">The copy buffer, <see cref="DocumentRewriter.CopyBufferLength"/> bytes at least.</param>
    /// <param name="map">What gives each reference the dictionary holds its identifier in the file written.</param>
    /// <param name="flush">
    /// Whether the writer is deferred, and is flushed through its <c>WriteAsync</c> as the data goes, a buffer's room at a time.
    /// </param>
    /// <param name="cancellationToken">The token given to the stream's asynchronous writes.</param>
    /// <exception cref="PdfWriteException">The data is the caller's, and gave another count of bytes than its length.</exception>
    /// <exception cref="IOException">The source ended before the data did: the file changed since it was read.</exception>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    public static async ValueTask Write(
        PdfWriter writer, PdfFileReader reader, PdfObjectId id, PdfStream stream, byte[] buffer, IPdfReferenceMap map, bool flush, CancellationToken cancellationToken)
    {
        var data = stream.Data;

        // An attachment the caller added: read from the caller's stream as it is written, its length known only after.
        if (data is AttachmentContent attachment)
        {
            await attachment.Write(writer, reader, id, stream.Dictionary, buffer, map, flush, cancellationToken).ConfigureAwait(false);
            return;
        }

        var length = data.Length;
        var body = data.Samples is { } samples
            ? writer.BeginSamples(id, stream.Dictionary, samples, map)
            : writer.BeginStream(id, stream.Dictionary, length, compress: false, map);
        var pieces = length > DocumentRewriter.CopyBufferLength;
        var writing = pieces ? reader.Monitor.Suspend() : default;

        if (pieces)
        {
            reader.Monitor.Start(PdfProgressStage.Copying, length);
        }

        // The caller's data, asked for its bytes once, at the first piece (PdfStreamData.ReadPiece).
        var whole = ReadOnlyMemory<byte>.Empty;
        var copied = 0L;

        while (copied < length)
        {
            if (copied > 0 && pieces)
            {
                reader.Monitor.Advance(copied);
            }
            else if (copied > 0)
            {
                // Data of one piece that gave fewer bytes: the source ended, which the next piece, empty, says.
                reader.Monitor.Check();
            }

            var piece = data.ReadPiece(copied, buffer, ref whole);

            if (piece.IsEmpty)
            {
                break;
            }

            copied += piece.Length;

            // Synchronous, the piece goes to the buffer, which gives the stream its bytes a buffer at a time; asynchronous, it
            // goes as much as the buffer has room for at a time, given to the stream in between.
            while (!piece.IsEmpty)
            {
                if (flush)
                {
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                var count = flush ? Math.Min(piece.Length, writer.Room) : piece.Length;
                body.Write(piece.Span[..count]);
                piece = piece[count..];
            }
        }

        if (pieces)
        {
            reader.Monitor.End(copied);
            reader.Monitor.Resume(writing);
        }

        if (copied != length && !data.ReadFromSource)
        {
            // Data that came from no file is the caller's: a PdfStreamData of their own whose bytes and length disagree.
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The data of the stream written as object {id.Number} gave {copied} bytes where its Length says {length}: data that came from no file gives as many bytes as its Length says."));
        }

        if (copied != length)
        {
            throw new IOException(string.Create(
                CultureInfo.InvariantCulture,
                $"The source ended {length - copied} bytes before the end of a stream's data, at byte {data.Position + copied}: the file changed since the document was read."));
        }

        writer.EndStream();
    }
}
