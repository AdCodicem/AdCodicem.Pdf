using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Opens the decoded bytes of an embedded file (M06, slice 8): streamed a buffer at a time where the stream is stored as it is
/// or compressed with Flate alone, which is how writers store attached files; decoded whole, under the document's reader
/// limits, through the filter pipeline otherwise.
/// </summary>
internal static class AttachmentReading
{
    /// <summary>The buffer a streamed read takes its pieces into.</summary>
    internal const int PieceLength = 64 * 1024;

    /// <summary>Opens the bytes of <paramref name="stream"/>, an embedded file of <paramref name="document"/>, decoded.</summary>
    /// <remarks>
    /// <para>
    /// A file the caller attached since the document was read gives the caller's bytes, from its callback. A stream with no
    /// filter gives its data a piece at a time, as a save copies it: never held whole, so no bound on what a read holds
    /// applies to it. A stream compressed with Flate alone, with no parameters and a plain zlib header, is inflated a
    /// piece at a time the same way: data that ceases to decode, or runs out before its last block ends, ends the stream
    /// there, reported as <see cref="PdfDiagnosticCode.FilterFailed"/>, and a zlib checksum that disagrees with what the
    /// data decoded to is reported as <see cref="PdfDiagnosticCode.FilterChecksumMismatch"/> once the data has given its
    /// last byte. Any other stream is decoded whole, as <c>PdfStreamDecodingExtensions.Decode</c> decodes it, under the
    /// document's reader limits, and given from memory.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The caller's callback gave no stream, or one that does not read.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// Decoding whole reaches one of the document's guards, and the document was opened to throw when it does.
    /// </exception>
    /// <param name="document">The document the stream was read from.</param>
    /// <param name="stream">The embedded file's stream.</param>
    /// <param name="reported">The data whose streamed decoding reported a fault already, which reports none again.</param>
    public static Stream Open(PdfDocument document, PdfStream stream, HashSet<PdfStreamData> reported)
    {
        document.ThrowIfDisposed();

        if (stream.Data is AttachmentContent content)
        {
            return content.OpenSource();
        }

        var filter = stream.Dictionary.GetRaw(PdfName.Filter)?.Resolve();
        var parameters = stream.Dictionary.GetRaw(PdfName.DecodeParms)?.Resolve();

        if (filter is null or PdfNull)
        {
            return new PieceStream(stream.Data);
        }

        if (IsLoneFlate(filter) && parameters is null or PdfNull && PlainHeader(stream.Data))
        {
            return new InflatingStream(document, stream.Data, reported);
        }

        var decoded = PdfFilterPipeline.Decode(stream, diagnostics: null);

        return MemoryMarshal.TryGetArray(decoded, out var segment)
            ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(decoded.ToArray(), writable: false);
    }

    private static bool IsLoneFlate(PdfObject filter) =>
        filter is PdfName name
            ? name == PdfName.FlateDecode
            : filter is PdfArray { Count: 1 } array && array.Resolved(0) is PdfName only && only == PdfName.FlateDecode;

    private static bool PlainHeader(PdfStreamData data)
    {
        var whole = ReadOnlyMemory<byte>.Empty;
        var header = new byte[2];
        var piece = data.ReadPiece(0, header, ref whole);
        return FlateFilter.HasPlainZlibHeader(piece.Span);
    }

    /// <summary>
    /// The encoded data of a stream, a piece at a time from <see cref="PdfStreamData.ReadPiece"/>: a piece read into the
    /// buffer is good until the next is asked for.
    /// </summary>
    private sealed class Pieces(PdfStreamData data, int skip)
    {
        private readonly byte[] _buffer = new byte[PieceLength];
        private ReadOnlyMemory<byte> _whole;
        private long _next;
        private bool _ended;

        /// <summary>Gives the next piece, never empty but at the end of the data.</summary>
        public ReadOnlyMemory<byte> Next()
        {
            while (!_ended)
            {
                var start = _next;
                var piece = data.ReadPiece(start, _buffer, ref _whole);
                _next += piece.Length;
                _ended = piece.IsEmpty;

                // What the read skips is dropped from the first pieces.
                var skipped = (int)Math.Clamp(skip - start, 0, piece.Length);

                if (skipped < piece.Length)
                {
                    return piece[skipped..];
                }
            }

            return ReadOnlyMemory<byte>.Empty;
        }
    }

    /// <summary>A stream that only reads forward.</summary>
    private abstract class ForwardStream : Stream
    {
        public sealed override bool CanRead => true;

        public sealed override bool CanSeek => false;

        public sealed override bool CanWrite => false;

        public sealed override long Length => throw new NotSupportedException();

        public sealed override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public sealed override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public abstract override int Read(Span<byte> buffer);

        public sealed override void Flush()
        {
        }

        public sealed override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public sealed override void SetLength(long value) => throw new NotSupportedException();

        public sealed override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>The data of a stream with no filter, as it is.</summary>
    private sealed class PieceStream(PdfStreamData data) : ForwardStream
    {
        private readonly Pieces _pieces = new(data, skip: 0);
        private ReadOnlyMemory<byte> _piece;

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            if (_piece.IsEmpty)
            {
                _piece = _pieces.Next();
            }

            var length = Math.Min(buffer.Length, _piece.Length);
            _piece.Span[..length].CopyTo(buffer);
            _piece = _piece[length..];
            return length;
        }
    }

    /// <summary>
    /// Flate data inflated as it is read, past its zlib header: data that ceases to decode, or runs out before its last block
    /// ends, ends the stream there, and a checksum that disagrees with what it decoded to is reported once it is read.
    /// </summary>
    private sealed class InflatingStream(PdfDocument document, PdfStreamData data, HashSet<PdfStreamData> reported) : ForwardStream
    {
        private readonly Pieces _pieces = new(data, skip: 2);
        private readonly DeflateDecoder _decoder = new();
        private ReadOnlyMemory<byte> _piece;
        private uint _adler = Adler32.Initial;
        private long _given;
        private bool _ended;

        public override int Read(Span<byte> buffer)
        {
            while (!_ended && !buffer.IsEmpty)
            {
                if (_piece.IsEmpty)
                {
                    _piece = _pieces.Next();

                    if (_piece.IsEmpty)
                    {
                        End("runs out before its last block ends");
                        return 0;
                    }
                }

                var status = _decoder.Decompress(_piece.Span, buffer, out var consumed, out var written);
                _piece = _piece[consumed..];
                _adler = Adler32.Update(_adler, buffer[..written]);
                _given += written;

                if (status == OperationStatus.InvalidData)
                {
                    End("ceases to decode");
                }
                else if (status == OperationStatus.Done)
                {
                    _ended = true;
                    Check();
                }

                if (written > 0)
                {
                    return written;
                }
            }

            return 0;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _decoder.Dispose();
            }

            base.Dispose(disposing);
        }

        private void End(string fault)
        {
            _ended = true;

            if (!reported.Add(data))
            {
                return;
            }

            document.Diagnostics.RecordWarning(
                PdfDiagnosticCode.FilterFailed,
                $"An embedded file's Flate data {fault} after {_given} bytes: the bytes before are given, the rest is lost.");
        }

        /// <summary>Compares the checksum that follows the deflate data, as much of it as the data keeps, with what it decoded to.</summary>
        private void Check()
        {
            Span<byte> expected = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(expected, _adler);
            var kept = 0;

            while (kept < expected.Length)
            {
                if (_piece.IsEmpty && (_piece = _pieces.Next()).IsEmpty)
                {
                    break;
                }

                var length = Math.Min(expected.Length - kept, _piece.Length);

                if (!_piece.Span[..length].SequenceEqual(expected.Slice(kept, length)))
                {
                    if (reported.Add(data))
                    {
                        document.Diagnostics.RecordWarning(
                            PdfDiagnosticCode.FilterChecksumMismatch,
                            $"An embedded file's Flate data decoded to its end, {_given} bytes, but its checksum disagrees: some of it may be wrong.");
                    }

                    return;
                }

                kept += length;
                _piece = _piece[length..];
            }
        }
    }
}
