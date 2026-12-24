namespace AdCodicem.Pdf.Objects;

/// <summary>
/// Supplies the raw, still-encoded bytes of a stream.
/// </summary>
/// <remarks>
/// Stream data is deliberately indirect. A stream read from a file knows only where its bytes live, and
/// touches them when — and only when — the caller asks. Copying a stream between documents therefore
/// moves encoded bytes without a decompress/recompress cycle.
/// </remarks>
public abstract class PdfStreamData
{
    /// <summary>Gets the number of encoded bytes.</summary>
    public abstract int Length { get; }

    /// <summary>
    /// Gets the offset in the file the data was read from, or -1 when it never came from one. A
    /// diagnostic about a stream is only actionable if it says which stream.
    /// </summary>
    public virtual long Position => -1;

    /// <summary>
    /// Gets the guards decoding the data works under: those of the document it was read from, however long
    /// after opening it is decoded, or the defaults for data that never came from one.
    /// </summary>
    internal virtual IO.PdfLimitGuard LimitGuard => IO.PdfLimitGuard.Default;

    /// <summary>
    /// Gets a value indicating whether the reader cut the data at one of its guards, rather than finding it
    /// cut in the file: decoding it then says nothing of the tail it lost, which the guard already reported.
    /// </summary>
    internal virtual bool CutByGuard => false;

    /// <summary>
    /// Gets a value indicating whether where the data ends is the guard's to hide, though the data is the file's: an
    /// <c>endstream</c> proven the stream's own ended it under a <c>/Length</c> a guard hid, with white space, or comments,
    /// before the keyword that only the length could say are the data's or not (#224). Its first filter decodes it up to
    /// where that run starts, what lies before it the file's, its running out there saying nothing of the file, and the
    /// end of what it may lack the guard's; Flate data whose deflate body ends in the data as taken is whole.
    /// </summary>
    internal virtual bool EndHidden => false;

    /// <summary>
    /// Gets or sets a value indicating whether nothing in the file proves where the data ends, which the parser that reads the
    /// stream says: it found no <c>endstream</c> after it, or ended it before the one it found, streams whose data overlap having
    /// kept as much of the file as they may. The data may then lack what followed it.
    /// </summary>
    internal bool EndUnproven { get; set; }

    /// <summary>
    /// Gets a value indicating whether the data starts past spaces or tabs between the <c>stream</c> keyword and its end of
    /// line, which the declared length, confirmed from there, says are not the data's
    /// (<see cref="Diagnostics.PdfDiagnosticCode.StreamKeywordWhiteSpace"/>). False for data that never came from a document.
    /// </summary>
    internal virtual bool AfterKeywordWhiteSpace => false;

    /// <summary>
    /// Gets a value indicating whether the data may be encrypted: the trailer of the document it was read from gives
    /// <c>/Encrypt</c> — read as encrypted, or one the reader could not use, or a rebuild found after opening —, where a crypt
    /// filter a <c>/Crypt</c> filter names is the security handler's to read (#162). False for data that never came from a
    /// document.
    /// </summary>
    internal virtual bool MayBeEncrypted => false;

    /// <summary>
    /// Gets the shape of the data where it is an image's plain samples, made as they are read: a save compresses them as it
    /// writes them, the stream naming no filter until then. Null for data a save copies as it is encoded.
    /// </summary>
    internal virtual IO.SampleRows? Samples => null;

    /// <summary>Returns the encoded bytes, as they appear in the file, up to the reader's bound.</summary>
    /// <remarks>
    /// Data read from a document held in memory is a view of that memory, which keeps it alive and changes as it does. Data
    /// read from a document gives no more than <see cref="Documents.PdfReaderLimits.MaxStreamLength"/> bytes: past it,
    /// what lies within it comes back, fewer bytes than <see cref="Length"/> says, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitStreamLength"/> is reported once in the document's diagnostics.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The data was read from a document that is disposed.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// The data runs past <see cref="Documents.PdfReaderLimits.MaxStreamLength"/>, and its document was opened with
    /// <see cref="Documents.PdfReaderOptions.ThrowOnLimit"/>.
    /// </exception>
    public abstract ReadOnlyMemory<byte> GetBytes();

    /// <summary>
    /// Gets a value indicating whether the data is read from a document's source, which can end before it: data that came from
    /// no file is the caller's, whatever its <see cref="Position"/> says.
    /// </summary>
    internal virtual bool ReadFromSource => false;

    /// <summary>
    /// Gives the encoded bytes from <paramref name="start"/> on, as many as <paramref name="buffer"/> holds or fewer where the
    /// data ends: what a save copies of a stream a piece at a time, without holding it whole.
    /// </summary>
    /// <remarks>
    /// The pieces are asked for in order, from 0. Data read from a document lends a piece where the bytes are held in memory,
    /// and reads it into <paramref name="buffer"/> otherwise, the whole data, past
    /// <see cref="Documents.PdfReaderLimits.MaxStreamLength"/> too: that guard bounds what a read holds in memory, and a copy
    /// holds one buffer; it gives an empty piece from <see cref="Length"/> on, and before it only where the source ends — a
    /// file another process cut since the document was read. Other data — the caller's, whose bytes may be made each time
    /// they are asked for — is asked for them once, at the first piece, kept in <paramref name="whole"/>, and given from there.
    /// </remarks>
    /// <param name="start">The first byte of the piece, counted from the data's start; 0 or more.</param>
    /// <param name="buffer">Where the piece is read when it is not lent; its length bounds the piece's.</param>
    /// <param name="whole">The caller's data, which the first piece fills; the copy's to keep between pieces.</param>
    /// <returns>The piece: empty once the data has given every byte it has.</returns>
    /// <exception cref="ObjectDisposedException">The data was read from a document that is disposed.</exception>
    internal virtual ReadOnlyMemory<byte> ReadPiece(long start, byte[] buffer, ref ReadOnlyMemory<byte> whole)
    {
        if (start == 0)
        {
            whole = GetBytes();
        }

        return start >= whole.Length ? default : whole.Slice((int)start, (int)Math.Min(buffer.Length, whole.Length - start));
    }

    /// <summary>Creates stream data over bytes already in memory.</summary>
    public static PdfStreamData FromMemory(ReadOnlyMemory<byte> bytes) => new MemoryStreamData(bytes);

    private sealed class MemoryStreamData(ReadOnlyMemory<byte> bytes) : PdfStreamData
    {
        public override int Length => bytes.Length;

        public override ReadOnlyMemory<byte> GetBytes() => bytes;
    }
}
