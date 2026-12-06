using System.Globalization;
using System.IO.Compression;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Writes a PDF file forward only: the header, indirect objects under numbers reserved ahead, streams whose data is known
/// or produced on the fly, then a classic cross-reference table, the trailer, <c>startxref</c> and <c>%%EOF</c>.
/// </summary>
/// <remarks>
/// <para>
/// It is the one place that knows a byte offset (CLAUDE.md, *Known traps*): an object's offset is the output's position when
/// its <c>N G obj</c> starts, recorded as it is written, and the table lists them when <see cref="Finish"/> writes it. A
/// number is reserved when a reference to it is first needed — <see cref="Reserve"/>, numbers from 1 up — and its body
/// written when its turn comes; <see cref="Finish"/> refuses a number reserved and never written, which would leave a
/// reference to nothing.
/// </para>
/// <para>
/// A stream's data is either known before it is written, then given its length directly — a stream copied encoded, whose
/// length its source knows —, or produced on the fly, compressed with Flate or not, then given an indirect <c>/Length</c>
/// whose object follows the stream (ISO 32000-1, 7.3.10). The bytes go through one pooled buffer of
/// <see cref="PdfOutputBuffer.Capacity"/> bytes to the stream; memory does not grow with the data.
/// </para>
/// <para>
/// The file identifier's second element is, unless the caller gives it, the first 16 bytes of a SHA-256 of every byte
/// written before the trailer — the table included —, the first element the caller's or else the second (M03, *The
/// identifier*). Same objects, same calls, same bytes (invariant 6); compression is deterministic per runtime.
/// </para>
/// </remarks>
internal sealed class PdfWriter : IDisposable
{
    /// <summary>The largest offset a classic table's row holds: ten digits.</summary>
    /// <remarks>
    /// An internal bound: only an output past 9.3 GiB reaches it, which a cross-reference stream writes instead (slice 4);
    /// a classic table cannot say where an object past it starts.
    /// </remarks>
    internal const long MaxTableOffset = 9_999_999_999;

    private const int IdentifierLength = 16;

    private static readonly PdfName Size = PdfName.Get("Size");
    private static readonly PdfName Id = PdfName.Get("ID");
    private static readonly PdfName Prev = PdfName.Get("Prev");
    private static readonly PdfName XRefStm = PdfName.Get("XRefStm");
    private static readonly PdfName Filter = PdfName.Get("Filter");
    private static readonly PdfName FlateDecode = PdfName.Get("FlateDecode");

    private readonly PdfOutputBuffer _output;
    private readonly PdfObjectSerializer _serializer;
    private readonly bool _hashIdentifier;
    private readonly long _origin;

    /// <summary>The offset of each object written, by number; -1 for one reserved and not yet written.</summary>
    private long[] _offsets = new long[64];

    private int _reserved;
    private OpenStream? _open;
    private bool _finished;

    /// <summary>Initializes a writer of a whole file, and writes its header.</summary>
    /// <param name="output">The stream the file goes to, written forward only; the caller's, never closed here.</param>
    /// <param name="version">The version the header names: <c>1.7</c>, <c>2.0</c>, or the version a file was read in.</param>
    /// <param name="maxDepth">How deeply containers may nest: the reading document's <c>MaxNestingDepth</c>.</param>
    /// <param name="hashIdentifier">Whether <see cref="Finish"/> may compute the identifier from the bytes written.</param>
    /// <param name="origin">
    /// The offset in the file of the first byte written here: 0 for a whole file, the length of the bytes before it for a
    /// revision appended to them. Every offset the writer writes counts from the file's start.
    /// </param>
    public PdfWriter(Stream output, string version, int maxDepth = PdfObjectParser.DefaultMaxDepth, bool hashIdentifier = true, long origin = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(origin);
        ArgumentException.ThrowIfNullOrEmpty(version);

        foreach (var character in version)
        {
            if (!char.IsAsciiDigit(character) && character != '.')
            {
                throw new ArgumentException($"The version {version} is not written as digits and a point.", nameof(version));
            }
        }

        _output = new PdfOutputBuffer(output, hashIdentifier);
        _serializer = new PdfObjectSerializer(maxDepth);
        _hashIdentifier = hashIdentifier;
        _origin = origin;

        // The header, then a comment of four bytes above 127: the binary marker that tells a transfer the file is binary,
        // which PDF/A requires (ISO 19005-1, 6.1.2).
        _output.Write("%PDF-"u8);
        WriteAscii(version);
        _output.Write([(byte)'\n', (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);
    }

    /// <summary>Gets the offset in the file the next byte will have: the origin and every byte written since.</summary>
    public long Position => _origin + _output.Position;

    /// <summary>Gets how many object numbers were reserved, the highest of them included.</summary>
    public int Count => _reserved;

    /// <summary>Reserves the next object number, of generation 0, whose body <see cref="WriteObject"/> or <see cref="BeginStream"/> writes.</summary>
    /// <exception cref="InvalidOperationException">The file is finished, or every object number is taken.</exception>
    public PdfObjectId Reserve()
    {
        ThrowIfFinished();

        // The offsets are kept in one array, indexed by number: past its largest length, no number can be tracked.
        if (_reserved == Array.MaxLength - 1)
        {
            throw new InvalidOperationException("Every object number the writer can track is reserved.");
        }

        var number = ++_reserved;

        if (number == _offsets.Length)
        {
            Array.Resize(ref _offsets, (int)Math.Min(2L * _offsets.Length, Array.MaxLength));
        }

        _offsets[number] = -1;
        return new PdfObjectId(number);
    }

    /// <summary>Writes the indirect object <paramref name="id"/>, whose value is <paramref name="value"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="value"/> is a stream, which <see cref="BeginStream"/> writes.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; or the file is finished.
    /// </exception>
    /// <exception cref="Diagnostics.PdfWriteException">The value holds a value no file holds.</exception>
    public void WriteObject(PdfObjectId id, PdfObject value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value is PdfStream)
        {
            throw new ArgumentException("A stream is written with BeginStream, its dictionary and its data apart.", nameof(value));
        }

        StartObject(id);
        _serializer.Write(value, _output);
        _output.Write("\nendobj\n"u8);
    }

    /// <summary>Writes the stream <paramref name="id"/>, whose encoded data is <paramref name="data"/>, under its length given directly.</summary>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; or the file is finished.
    /// </exception>
    /// <exception cref="Diagnostics.PdfWriteException">The dictionary holds a value no file holds.</exception>
    public void WriteStream(PdfObjectId id, PdfDictionary dictionary, ReadOnlySpan<byte> data)
    {
        var body = BeginStream(id, dictionary, data.Length, compress: false);
        body.Write(data);
        EndStream();
    }

    /// <summary>
    /// Writes the stream <paramref name="id"/>'s dictionary and opens its data, which the caller writes into the stream
    /// returned and the writer ends with <see cref="EndStream"/>.
    /// </summary>
    /// <param name="id">The stream's number, reserved.</param>
    /// <param name="dictionary">
    /// The stream's dictionary, written with its <c>/Length</c> replaced by the writer's — and, when compressing, a
    /// <c>/Filter /FlateDecode</c> added.
    /// </param>
    /// <param name="length">
    /// The data's length when it is known before the data, written directly and checked when the stream ends; null for
    /// data produced on the fly, whose length an object written after the stream gives.
    /// </param>
    /// <param name="compress">
    /// Whether the writer compresses the data with Flate as it comes, the length then always indirect: only for a
    /// dictionary that names no filter, since the data would otherwise be decoded with filters it was not encoded with.
    /// </param>
    /// <returns>The data, write-only, forward-only, until <see cref="EndStream"/>.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="length"/> is negative, or <paramref name="compress"/> is asked for a dictionary that names a filter.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; or the file is finished.
    /// </exception>
    /// <exception cref="Diagnostics.PdfWriteException">The dictionary holds a value no file holds.</exception>
    public Stream BeginStream(PdfObjectId id, PdfDictionary dictionary, long? length, bool compress)
    {
        ArgumentNullException.ThrowIfNull(dictionary);

        if (length < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "A stream's length is 0 or more.");
        }

        if (compress && dictionary.ContainsKey(Filter))
        {
            throw new ArgumentException("A stream compressed on the fly names no filter of its own: its data would be decoded with filters it was not encoded with.", nameof(dictionary));
        }

        var direct = length is not null && !compress;
        var lengthId = direct ? default : Reserve();
        StartObject(id);

        // A stream written as it was encoded keeps its own /Filter; only one compressed here is given Flate's.
        PdfObject lengthValue = direct ? PdfInteger.Create(length!.Value) : new PdfReference(lengthId);
        _serializer.WriteDictionary(
            dictionary,
            _output,
            compress ? [new(PdfName.Length, lengthValue), new(Filter, FlateDecode)] : [new(PdfName.Length, lengthValue)]);
        _output.Write("\nstream\n"u8);

        var body = new PdfStreamBody(_output);
        Stream data = compress ? new ZLibStream(body, CompressionLevel.Optimal, leaveOpen: true) : body;
        _open = new OpenStream(id, body, data, direct ? length : null, lengthId);
        return data;
    }

    /// <summary>
    /// Ends the stream <see cref="BeginStream"/> opened: its data flushed, <c>endstream</c>, and the object giving its length
    /// when the length is indirect.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// No stream is open, or the data's length is not the one <see cref="BeginStream"/> was given.
    /// </exception>
    public void EndStream()
    {
        var open = _open ?? throw new InvalidOperationException("No stream is open.");
        _open = null;

        if (!ReferenceEquals(open.Data, open.Body))
        {
            open.Data.Dispose();
        }

        open.Body.End();

        if (open.Length is { } length && open.Body.Count != length)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"The stream {open.Id} was declared {length} bytes long and given {open.Body.Count}: its /Length would lie."));
        }

        _output.Write("\nendstream\nendobj\n"u8);

        if (open.Length is null)
        {
            WriteObject(open.LengthId, PdfInteger.Create(open.Body.Count));
        }
    }

    /// <summary>
    /// Writes the cross-reference table, the trailer, <c>startxref</c> and <c>%%EOF</c>, and gives the stream the bytes
    /// still buffered.
    /// </summary>
    /// <param name="trailer">
    /// The trailer's entries: <c>/Root</c>, <c>/Info</c>, and what else the file carries. The writer gives <c>/Size</c> and
    /// <c>/ID</c>, and leaves out a <c>/Prev</c> and an <c>/XRefStm</c>, which name sections of another file.
    /// </param>
    /// <param name="first">The identifier's first element; empty to take the second.</param>
    /// <param name="second">
    /// The identifier's second element; empty to compute it from the bytes written before the trailer.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// A number was reserved and never written; a stream is open; the file is finished; or the identifier is to be
    /// computed by a writer built not to hash.
    /// </exception>
    /// <exception cref="Diagnostics.PdfWriteException">
    /// The trailer holds a value no file holds, or an object starts past the offset a classic table can give.
    /// </exception>
    public void Finish(PdfDictionary trailer, ReadOnlySpan<byte> first = default, ReadOnlySpan<byte> second = default)
    {
        ArgumentNullException.ThrowIfNull(trailer);
        ThrowIfFinished();
        ThrowIfStreamOpen();

        for (var number = 1; number <= _reserved; number++)
        {
            if (_offsets[number] < 0)
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Object {number} was reserved and never written: a reference to it would name nothing."));
            }
        }

        if (second.IsEmpty && !_hashIdentifier)
        {
            throw new InvalidOperationException("The writer was built not to hash, and no identifier was given.");
        }

        var table = Position;
        WriteTable();

        var secondElement = second.IsEmpty ? _output.GetHash(IdentifierLength) : second.ToArray();
        var firstElement = first.IsEmpty ? secondElement : first.ToArray();
        var id = new PdfArray(2)
        {
            new PdfString(firstElement, hexadecimal: true),
            new PdfString(secondElement, hexadecimal: true),
        };

        _output.Write("trailer\n"u8);
        _serializer.WriteDictionary(
            trailer,
            _output,
            [new(Size, PdfInteger.Create(_reserved + 1L)), new(Prev, null), new(XRefStm, null), new(Id, id)]);
        _output.Write("\nstartxref\n"u8);
        WriteNumber(table);
        _output.Write("\n%%EOF\n"u8);
        _output.Flush();
        _finished = true;
    }

    /// <summary>Returns the pooled buffer; what was not finished is left unfinished in the stream.</summary>
    public void Dispose()
    {
        if (_open is { } open && !ReferenceEquals(open.Data, open.Body))
        {
            // The compressor's native state is released; what it still held is dropped, since nothing ends the stream.
            _open = null;
            open.Body.Abandon();
            open.Data.Dispose();
        }

        _output.Dispose();
    }

    private void StartObject(PdfObjectId id)
    {
        ThrowIfFinished();
        ThrowIfStreamOpen();

        if (id.Generation != 0 || id.Number < 1 || id.Number > _reserved)
        {
            throw new InvalidOperationException($"Object {id} was not reserved by this writer.");
        }

        if (_offsets[id.Number] >= 0)
        {
            throw new InvalidOperationException($"Object {id} is written already.");
        }

        _offsets[id.Number] = Position;
        WriteNumber(id.Number);
        _output.Write(" 0 obj\n"u8);
    }

    private void WriteTable()
    {
        _output.Write("xref\n0 "u8);
        WriteNumber(_reserved + 1L);
        _output.Write("\n0000000000 65535 f\r\n"u8);

        for (var number = 1; number <= _reserved; number++)
        {
            var offset = _offsets[number];

            if (offset > MaxTableOffset)
            {
                throw new Diagnostics.PdfWriteException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Object {number} starts at byte {offset}, past the {MaxTableOffset} a classic table's row can give: a cross-reference stream says where it is."));
            }

            // Ten digits, a space, five digits, a space, n, CR LF: twenty bytes exactly (ISO 32000-1, 7.5.4).
            var row = _output.GetSpan(20);
            _ = offset.TryFormat(row[..10], out _, "D10", CultureInfo.InvariantCulture);
            " 00000 n\r\n"u8.CopyTo(row[10..]);
            _output.Advance(20);
        }
    }

    private void WriteNumber(long value)
    {
        var room = _output.GetSpan(20);
        _ = value.TryFormat(room, out var written, default, CultureInfo.InvariantCulture);
        _output.Advance(written);
    }

    private void WriteAscii(string text)
    {
        var room = _output.GetSpan(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            room[i] = (byte)text[i];
        }

        _output.Advance(text.Length);
    }

    private void ThrowIfFinished()
    {
        if (_finished)
        {
            throw new InvalidOperationException("The file is finished: its trailer is written.");
        }
    }

    private void ThrowIfStreamOpen()
    {
        if (_open is not null)
        {
            throw new InvalidOperationException($"The stream {_open.Id} is open: EndStream ends it first.");
        }
    }

    private sealed record OpenStream(PdfObjectId Id, PdfStreamBody Body, Stream Data, long? Length, PdfObjectId LengthId);
}
