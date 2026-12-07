using System.Globalization;
using System.IO.Compression;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Writes a PDF file forward only: the header, indirect objects under numbers reserved ahead — on their own, or gathered
/// into object streams —, streams whose data is known or produced on the fly, then a classic cross-reference table and the
/// trailer, or a cross-reference stream, <c>startxref</c> and <c>%%EOF</c>.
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
/// A writer built with object streams takes the objects it is asked to compress into an <see cref="ObjectStreamGroup"/>,
/// written as an object stream compressed with Flate, under its length given directly, once it holds as many objects or
/// bytes as a group holds, or when <see cref="Finish"/> comes; an object larger than a group is written on its own. Object
/// streams need a cross-reference stream, which says where in them each object is (ISO 32000-1, 7.5.8): its rows, of the
/// widths the largest offset, number and index need, are compressed with Flate as well, and its dictionary is the trailer.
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
/// <para>
/// Its memory is the buffer and one offset of 8 bytes per object reserved: 8 MB for a file of a million objects, which the
/// cross-reference table needs whatever writes it. Object streams add the group's buffer and the buffer an object stream or
/// the cross-reference stream is compressed into, the second as large as the compressed rows. An exception thrown once an object's first byte is written, or one the
/// stream throws as it is given bytes, leaves the output unfinished: every later call but <see cref="Dispose"/> refuses,
/// and what was written is to be discarded.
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

    /// <summary>The length of a classic table's row: ten digits, a space, five digits, a space, a letter, CR LF.</summary>
    private const int RowLength = 20;

    /// <summary>What <see cref="_offsets"/> holds for a number reserved and not yet written.</summary>
    private const long Reserved = -1;

    /// <summary>What <see cref="_offsets"/> holds for an object in the group not yet written as an object stream.</summary>
    private const long Grouped = -2;

    /// <summary>
    /// Where <see cref="_offsets"/>' encoding of an object written in an object stream starts: <c>-3 - (stream × 100 +
    /// index)</c>, every value at or below it.
    /// </summary>
    private const long FirstCompressed = -3;

    private static readonly PdfName Size = PdfName.Get("Size");
    private static readonly PdfName Id = PdfName.Get("ID");
    private static readonly PdfName Prev = PdfName.Get("Prev");
    private static readonly PdfName XRefStm = PdfName.Get("XRefStm");
    private static readonly PdfName Filter = PdfName.Get("Filter");
    private static readonly PdfName FlateDecode = PdfName.Get("FlateDecode");
    private static readonly PdfName DecodeParms = PdfName.Get("DecodeParms");
    private static readonly PdfName ObjStm = PdfName.Get("ObjStm");
    private static readonly PdfName XRef = PdfName.Get("XRef");
    private static readonly PdfName N = PdfName.Get("N");
    private static readonly PdfName First = PdfName.Get("First");
    private static readonly PdfName W = PdfName.Get("W");

    /// <summary>A dictionary with no entry, which the writer completes with the entries of a stream it builds itself.</summary>
    private static readonly PdfDictionary NoEntries = new(0);

    /// <summary>
    /// The entries of a cross-reference stream's dictionary, which a trailer read from one carries and a classic trailer
    /// does not (ISO 32000-1, 7.5.8.2 and 7.3.8.2): the writer leaves them out.
    /// </summary>
    private static readonly KeyValuePair<PdfName, PdfObject?>[] StreamTrailerEntries =
    [
        new(PdfName.Type, null),
        new(PdfName.Get("W"), null),
        new(PdfName.Get("Index"), null),
        new(PdfName.Length, null),
        new(PdfName.Get("Filter"), null),
        new(PdfName.Get("DecodeParms"), null),
        new(PdfName.Get("F"), null),
        new(PdfName.Get("FFilter"), null),
        new(PdfName.Get("FDecodeParms"), null),
        new(PdfName.Get("DL"), null),
    ];

    /// <summary>
    /// The entries of a cross-reference stream's dictionary the writer does not give its own cross-reference stream, left
    /// out of the trailer it is given: the stream has no filter parameters, holds every number from 0, and lies in the file.
    /// </summary>
    private static readonly KeyValuePair<PdfName, PdfObject?>[] StreamOnlyEntries =
    [
        new(PdfName.Get("Index"), null),
        new(PdfName.Get("DecodeParms"), null),
        new(PdfName.Get("F"), null),
        new(PdfName.Get("FFilter"), null),
        new(PdfName.Get("FDecodeParms"), null),
        new(PdfName.Get("DL"), null),
    ];

    private readonly PdfOutputBuffer _output;
    private readonly PdfObjectSerializer _serializer;
    private readonly bool _hashIdentifier;
    private readonly long _origin;
    private readonly bool _crossReferenceStream;

    /// <summary>The objects gathered for the next object stream; null for a writer built without object streams.</summary>
    private readonly ObjectStreamGroup? _group;

    /// <summary>
    /// What an object stream or the cross-reference stream compresses into before it is written under its length: reused
    /// for the save, created at its first use.
    /// </summary>
    private MemoryStream? _compressed;

    /// <summary>
    /// The offset of each object written, by number; <see cref="Reserved"/> for one reserved and not yet written,
    /// <see cref="Grouped"/> for one in the group, and from <see cref="FirstCompressed"/> down one written in an object stream.
    /// </summary>
    private long[] _offsets = new long[64];

    private int _reserved;
    private OpenStream? _open;
    private bool _finished;
    private bool _faulted;
    private bool _disposed;

    /// <summary>Initializes a writer of a whole file, and writes its header.</summary>
    /// <param name="output">The stream the file goes to, written forward only; the caller's, never closed here.</param>
    /// <param name="version">The version the header names: <c>1.7</c>, <c>2.0</c>, or the version a file was read in.</param>
    /// <param name="maxDepth">How deeply containers may nest: the reading document's <c>MaxNestingDepth</c>.</param>
    /// <param name="hashIdentifier">Whether <see cref="Finish"/> may compute the identifier from the bytes written.</param>
    /// <param name="origin">
    /// The offset in the file of the first byte written here: 0 for a whole file, the length of the bytes before it for a
    /// revision appended to them, at most <see cref="MaxTableOffset"/>. Every offset the writer writes counts from the
    /// file's start.
    /// </param>
    /// <param name="crossReferenceStream">
    /// Whether <see cref="Finish"/> writes a cross-reference stream (ISO 32000-1, 7.5.8) rather than a classic table.
    /// </param>
    /// <param name="objectStreams">
    /// Whether objects may be written into object streams (7.5.7), which only a cross-reference stream can locate.
    /// </param>
    /// <param name="deferred">
    /// Whether the bytes go to the stream only through <see cref="FlushAsync"/> and <see cref="FinishAsync"/>, never through
    /// its synchronous <c>Write</c>: the buffer then grows to hold what an object needs, and the caller flushes it between
    /// objects.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="version"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> does not write; <paramref name="version"/> is not one digit, a point and one digit; or
    /// <paramref name="objectStreams"/> is asked without <paramref name="crossReferenceStream"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="maxDepth"/> is less than 1, or <paramref name="origin"/> is negative, or past
    /// <see cref="MaxTableOffset"/> for a writer of a classic table.
    /// </exception>
    public PdfWriter(
        Stream output,
        string version,
        int maxDepth = PdfObjectParser.DefaultMaxDepth,
        bool hashIdentifier = true,
        long origin = 0,
        bool deferred = false,
        bool crossReferenceStream = false,
        bool objectStreams = false)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentOutOfRangeException.ThrowIfNegative(origin);

        // A cross-reference stream's offsets are as wide as they need: only a classic table's ten digits bound the origin.
        if (!crossReferenceStream)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(origin, MaxTableOffset);
        }

        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }

        // As the reader yields a version (ISO 32000-1, 7.5.2): one digit, a point, one digit.
        if (version is not [>= '0' and <= '9', '.', >= '0' and <= '9'])
        {
            throw new ArgumentException($"The version {version} is not one digit, a point and one digit.", nameof(version));
        }

        if (objectStreams && !crossReferenceStream)
        {
            throw new ArgumentException("Object streams need a cross-reference stream: a classic table cannot say where in a stream an object is.", nameof(objectStreams));
        }

        // The serializer checks its depth before the buffer is rented, so that a refusal leaves nothing to return.
        _serializer = new PdfObjectSerializer(maxDepth);
        _output = new PdfOutputBuffer(output, hashIdentifier, deferred: deferred);
        _hashIdentifier = hashIdentifier;
        _origin = origin;
        _crossReferenceStream = crossReferenceStream;
        _group = objectStreams ? new ObjectStreamGroup() : null;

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

    /// <summary>
    /// Gets how many more bytes the buffer holds before it is full: what a deferred writer's caller writes of a stream's data
    /// before it flushes.
    /// </summary>
    public int Room => _output.Room;

    /// <summary>
    /// Gives the stream, through its <c>WriteAsync</c>, what the buffer holds once it holds <see cref="PdfOutputBuffer.Capacity"/>
    /// bytes or more: a deferred writer's caller calls it between objects and between the pieces of a stream's data, so that
    /// the buffer holds about its capacity and the object being written.
    /// </summary>
    /// <param name="cancellationToken">Given to the stream's write.</param>
    /// <returns>A task completed at once when the buffer holds less.</returns>
    /// <exception cref="InvalidOperationException">The writer is not deferred, or an earlier write failed.</exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public ValueTask FlushAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        ThrowIfNotDeferred();
        return _output.Pending < PdfOutputBuffer.Capacity ? ValueTask.CompletedTask : _output.FlushAsync(cancellationToken);
    }

    /// <summary>Reserves the next object number, of generation 0, whose body <see cref="WriteObject"/> or <see cref="BeginStream"/> writes.</summary>
    /// <remarks>
    /// A number may be reserved while a stream is open or an object is being written — for a reference its value holds, as
    /// a map gives them while the value is written —, and after a write failed, which leaves the output as it is.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The file is finished, or every object number is taken.</exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public PdfObjectId Reserve()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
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

        _offsets[number] = Reserved;
        return new PdfObjectId(number);
    }

    /// <summary>Writes the indirect object <paramref name="id"/>, whose value is <paramref name="value"/>.</summary>
    /// <param name="id">The object's number, reserved.</param>
    /// <param name="value">The object's value.</param>
    /// <param name="map">What gives each reference the value holds its identifier in the file written; null to write them as they are.</param>
    /// <param name="compressed">
    /// Whether the object goes into an object stream, as <see cref="ObjectStreamGroup"/> groups them, rather than on its own:
    /// only for a writer built with object streams. The object is written on its own all the same when it is larger than
    /// a group.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is a stream, which <see cref="BeginStream"/> writes.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; the file is finished; an earlier
    /// write failed; or the object is to be compressed by a writer built without object streams.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">The value holds a value no file holds.</exception>
    public void WriteObject(PdfObjectId id, PdfObject value, IPdfReferenceMap? map = null, bool compressed = false)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value is PdfStream)
        {
            throw new ArgumentException("A stream is written with BeginStream, its dictionary and its data apart.", nameof(value));
        }

        CheckObject(id, compressed);

        if (compressed)
        {
            var start = StartGrouped();
            _serializer.Write(value, _group!, map);
            EndGrouped(id, start);
            return;
        }

        StartObject(id);
        _serializer.Write(value, _output, map);
        _output.Write("\nendobj\n"u8);
        _faulted = false;
    }

    /// <summary>
    /// Writes the indirect object <paramref name="id"/>, a dictionary written with some of its entries replaced, as
    /// <see cref="PdfObjectSerializer.WriteDictionary"/>
    /// says: what a rewrite removes from a dictionary it does not own. It goes into an object stream when
    /// <paramref name="compressed"/> is set, as <see cref="WriteObject"/> says.
    /// </summary>
    /// <exception cref="ArgumentException">A replacing value is a dictionary, a stream, or an array holding a container.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; the file is finished; an earlier
    /// write failed; or the dictionary is to be compressed by a writer built without object streams.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">The dictionary holds a value no file holds.</exception>
    public void WriteDictionary(PdfObjectId id, PdfDictionary dictionary, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced, IPdfReferenceMap? map, bool compressed = false)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        CheckObject(id, compressed);

        if (compressed)
        {
            var start = StartGrouped();
            _serializer.WriteDictionary(dictionary, _group!, replaced, map);
            EndGrouped(id, start);
            return;
        }

        StartObject(id);
        _serializer.WriteDictionary(dictionary, _output, replaced, map);
        _output.Write("\nendobj\n"u8);
        _faulted = false;
    }

    /// <summary>Writes the stream <paramref name="id"/>, whose encoded data is <paramref name="data"/>, under its length given directly.</summary>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; the file is finished; or an earlier
    /// write failed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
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
    /// Whether the writer compresses the data with Flate as it comes, the length then indirect: only for a dictionary that
    /// names no filter and no filter parameters, since the data would otherwise be decoded with filters it was not encoded
    /// with, and with no <paramref name="length"/>, which the compressed data does not have.
    /// </param>
    /// <param name="map">What gives each reference the dictionary holds its identifier in the file written; null to write them as they are.</param>
    /// <returns>The data, write-only, forward-only, until <see cref="EndStream"/>.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="compress"/> is asked for a dictionary that names a filter or filter parameters, or with a
    /// <paramref name="length"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; the file is finished; or an earlier
    /// write failed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">The dictionary holds a value no file holds.</exception>
    public Stream BeginStream(PdfObjectId id, PdfDictionary dictionary, long? length, bool compress, IPdfReferenceMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(dictionary);

        if (length < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "A stream's length is 0 or more.");
        }

        if (compress && (dictionary.ContainsKey(Filter) || dictionary.ContainsKey(DecodeParms)))
        {
            throw new ArgumentException("A stream compressed on the fly names no filter and no filter parameters of its own: its data would be decoded with filters it was not encoded with.", nameof(dictionary));
        }

        if (compress && length is not null)
        {
            throw new ArgumentException("A stream compressed on the fly is given its length after its data, which the compressor writes.", nameof(length));
        }

        // Every refusal comes before the length's number is reserved, so that a refused call reserves nothing.
        CheckObject(id);
        var direct = length is not null;
        var lengthId = direct ? default : Reserve();
        StartObject(id);

        // A stream written as it was encoded keeps its own /Filter; only one compressed here is given Flate's.
        PdfObject lengthValue = direct ? PdfInteger.Create(length!.Value) : new PdfReference(lengthId);
        _serializer.WriteDictionary(
            dictionary,
            _output,
            compress ? [new(PdfName.Length, lengthValue), new(Filter, FlateDecode)] : [new(PdfName.Length, lengthValue)],
            map);
        _output.Write("\nstream\n"u8);

        var body = new PdfStreamBody(_output);
        Stream data = compress ? new ZLibStream(body, CompressionLevel.Optimal, leaveOpen: true) : body;
        _open = new OpenStream(id, body, data, length, lengthId);
        _faulted = false;
        return data;
    }

    /// <summary>
    /// Ends the stream <see cref="BeginStream"/> opened: its data flushed, <c>endstream</c>, and the object giving its length
    /// when the length is indirect.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// No stream is open; an earlier write failed; or the data's length is not the one <see cref="BeginStream"/> was given.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public void EndStream()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        var open = _open ?? throw new InvalidOperationException("No stream is open.");
        _open = null;
        _faulted = true;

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
            StartObject(open.LengthId);
            _serializer.Write(PdfInteger.Create(open.Body.Count), _output);
            _output.Write("\nendobj\n"u8);
        }

        _faulted = false;
    }

    /// <summary>
    /// Writes the object stream the group still holds, then the cross-reference table and the trailer — or the
    /// cross-reference stream, whose dictionary is the trailer, under the next number —, <c>startxref</c> and <c>%%EOF</c>,
    /// and gives the stream the bytes still buffered.
    /// </summary>
    /// <param name="trailer">
    /// The trailer's entries: <c>/Root</c>, <c>/Info</c>, and what else the file carries. The writer gives <c>/Size</c> and
    /// <c>/ID</c> — and, for a cross-reference stream, its <c>/Type</c>, <c>/W</c>, <c>/Filter</c> and <c>/Length</c> —,
    /// and leaves out a <c>/Prev</c> and an <c>/XRefStm</c>, which name sections of another file, and the entries of a
    /// cross-reference stream's dictionary, which describe a stream this file does not have.
    /// </param>
    /// <param name="first">The identifier's first element; empty to take the second.</param>
    /// <param name="second">
    /// The identifier's second element; empty to compute it from the bytes written before the trailer — before the
    /// cross-reference stream, which holds it.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// A number was reserved and never written; a stream is open; the file is finished; an earlier write failed; or the
    /// identifier is to be computed by a writer built not to hash.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">
    /// The trailer holds a value no file holds, or an object starts past the offset a classic table can give.
    /// </exception>
    public void Finish(PdfDictionary trailer, ReadOnlySpan<byte> first = default, ReadOnlySpan<byte> second = default)
    {
        ArgumentNullException.ThrowIfNull(trailer);

        if (_output.Deferred)
        {
            throw new InvalidOperationException("A deferred writer finishes with FinishAsync.");
        }

        CheckFinish(second.IsEmpty);

        if (_crossReferenceStream)
        {
            WriteCrossReferenceStream(trailer, first, second);
        }
        else
        {
            var table = BeginTable();

            for (var number = 1; number <= _reserved; number++)
            {
                WriteRow(number);
            }

            WriteTrailer(trailer, table, first, second);
        }

        _output.Flush();
        _finished = true;
        _faulted = false;
    }

    /// <summary>
    /// Finishes the file as <see cref="Finish"/> does, a deferred writer's way: the table's rows given to the stream through
    /// its <c>WriteAsync</c> a buffer at a time, then the trailer — or the cross-reference stream, whole.
    /// </summary>
    /// <param name="trailer">The trailer's entries, as <see cref="Finish"/> takes them.</param>
    /// <param name="first">The identifier's first element; empty to take the second.</param>
    /// <param name="second">The identifier's second element; empty to compute it from the bytes written before the trailer.</param>
    /// <param name="cancellationToken">Given to the stream's writes.</param>
    /// <exception cref="InvalidOperationException">
    /// The writer is not deferred; or as <see cref="Finish"/> says.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">
    /// The trailer holds a value no file holds, or an object starts past the offset a classic table can give.
    /// </exception>
    public async ValueTask FinishAsync(PdfDictionary trailer, ReadOnlyMemory<byte> first, ReadOnlyMemory<byte> second, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trailer);
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfNotDeferred();
        CheckFinish(second.IsEmpty);

        if (_crossReferenceStream)
        {
            // The stream's data is compressed before it is written, under its length: the buffer holds it until the flush.
            WriteCrossReferenceStream(trailer, first.Span, second.Span);
        }
        else
        {
            var table = BeginTable();

            for (var number = 1; number <= _reserved; number++)
            {
                WriteRow(number);

                if (_output.Pending >= PdfOutputBuffer.Capacity)
                {
                    await _output.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            WriteTrailer(trailer, table, first.Span, second.Span);
        }

        await _output.FlushAsync(cancellationToken).ConfigureAwait(false);
        _finished = true;
        _faulted = false;
    }

    /// <summary>Returns the pooled buffer; what was not finished is left unfinished in the stream, and nothing more is written.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_open is { } open && !ReferenceEquals(open.Data, open.Body))
        {
            // The compressor's native state is released; what it still held is dropped, since nothing ends the stream.
            _open = null;
            open.Body.Abandon();
            open.Data.Dispose();
        }

        _group?.Dispose();
        _compressed?.Dispose();
        _output.Dispose();
    }

    /// <summary>Refuses to start <paramref name="id"/> for any reason that leaves the output as it is.</summary>
    private void CheckObject(PdfObjectId id, bool compressed = false)
    {
        ThrowIfUnusable();
        ThrowIfStreamOpen();

        if (compressed && _group is null)
        {
            throw new InvalidOperationException("The writer was built without object streams: an object it writes stands on its own.");
        }

        if (id.Generation != 0 || id.Number < 1 || id.Number > _reserved)
        {
            throw new InvalidOperationException($"Object {id} was not reserved by this writer.");
        }

        if (_offsets[id.Number] != Reserved)
        {
            throw new InvalidOperationException($"Object {id} is written already.");
        }
    }

    /// <summary>
    /// Marks the writer faulted until the object being serialized into the group is placed, and returns where its bytes
    /// start: an exception thrown from here on leaves the group, or the output, half written.
    /// </summary>
    private int StartGrouped()
    {
        _faulted = true;
        return _group!.Length;
    }

    /// <summary>
    /// Places object <paramref name="id"/>, serialized into the group from <paramref name="start"/>: on its own when no group
    /// holds it; otherwise in the group, once the objects it holds are written as an object stream when it does not fit
    /// among them.
    /// </summary>
    private void EndGrouped(PdfObjectId id, int start)
    {
        var group = _group!;

        // A line feed ends each object, so that two numbers, or a number and a keyword, do not run together.
        group.GetSpan(1)[0] = (byte)'\n';
        group.Advance(1);

        if (!group.FitsAlone(id.Number, start))
        {
            // Larger than a group: written on its own, its bytes as they were serialized, the line feed included, and the
            // group goes on without it.
            StartObject(id);
            _output.Write(group.From(start));
            _output.Write("endobj\n"u8);
            group.Truncate(start);
            group.Shrink();
        }
        else
        {
            if (!group.Fits(id.Number, start))
            {
                WriteGroup(start);
                group.Clear(start);
                start = 0;
            }

            group.Add(id.Number, start);
            _offsets[id.Number] = Grouped;
        }

        _faulted = false;
    }

    /// <summary>
    /// Writes the group's objects, whose bytes end at <paramref name="end"/>, as an object stream under the next number,
    /// compressed with Flate under its length given directly, and records where each of them is.
    /// </summary>
    private void WriteGroup(int end)
    {
        var group = _group!;
        var id = Reserve();
        var compressed = _compressed ??= new MemoryStream();
        var first = group.Compress(compressed, end);

        StartObject(id);
        _serializer.WriteDictionary(
            NoEntries,
            _output,
            [
                new(PdfName.Type, ObjStm),
                new(N, PdfInteger.Create(group.Count)),
                new(First, PdfInteger.Create(first)),
                new(Filter, FlateDecode),
                new(PdfName.Length, PdfInteger.Create(compressed.Length)),
            ]);
        _output.Write("\nstream\n"u8);
        _output.Write(compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        _output.Write("\nendstream\nendobj\n"u8);

        for (var index = 0; index < group.Count; index++)
        {
            _offsets[group.NumberAt(index)] = FirstCompressed - ((long)id.Number * ObjectStreamGroup.MaxObjects) - index;
        }
    }

    /// <summary>
    /// Writes the cross-reference stream under the next number — a row for each object, from 0 to itself, compressed with
    /// Flate under its length given directly —, its dictionary the trailer's entries, then <c>startxref</c> and <c>%%EOF</c>.
    /// </summary>
    private void WriteCrossReferenceStream(PdfDictionary trailer, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        var self = Reserve();
        var position = Position;
        _faulted = true;

        // The identifier is computed from every byte before the stream, which holds it.
        var id = Identifier(first, second);
        _offsets[self.Number] = position;

        // Each field as wide as its largest value needs (ISO 32000-1, 7.5.8.2), the type one byte, and the other two at
        // least one: the object numbers and offsets of the second field, the indexes within an object stream of the third,
        // whose free head and in-use objects are all of generation 0, as qpdf writes them.
        long largest = 0;
        var largestIndex = 0;

        for (var number = 1; number <= _reserved; number++)
        {
            var value = _offsets[number];

            if (value >= 0)
            {
                largest = Math.Max(largest, value);
            }
            else
            {
                var located = FirstCompressed - value;
                largest = Math.Max(largest, located / ObjectStreamGroup.MaxObjects);
                largestIndex = Math.Max(largestIndex, (int)(located % ObjectStreamGroup.MaxObjects));
            }
        }

        var numberWidth = Width(largest);
        var indexWidth = Width(largestIndex);
        var compressed = _compressed ??= new MemoryStream();
        WriteRows(compressed, numberWidth, indexWidth);

        StartObject(self);
        _serializer.WriteDictionary(
            trailer,
            _output,
            [
                new(Prev, null),
                new(XRefStm, null),
                .. StreamOnlyEntries,
                new(PdfName.Type, XRef),
                new(Size, PdfInteger.Create(_reserved + 1L)),
                new(W, new PdfArray(3) { PdfInteger.Create(1), PdfInteger.Create(numberWidth), PdfInteger.Create(indexWidth) }),
                new(Filter, FlateDecode),
                new(PdfName.Length, PdfInteger.Create(compressed.Length)),
                new(Id, id),
            ]);
        _output.Write("\nstream\n"u8);
        _output.Write(compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        _output.Write("\nendstream\nendobj\n"u8);
        WriteEnd(position);
    }

    /// <summary>
    /// Compresses into <paramref name="compressed"/>, emptied first, a cross-reference stream's rows for every object from
    /// 0 to the last reserved, its fields 1, <paramref name="second"/> and <paramref name="third"/> bytes wide, big-endian.
    /// </summary>
    private void WriteRows(MemoryStream compressed, int second, int third)
    {
        var width = 1 + second + third;
        Span<byte> chunk = stackalloc byte[4096];
        var rows = chunk.Length / width;
        var used = 0;
        compressed.SetLength(0);

        using var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true);

        for (var number = 0; number <= _reserved; number++)
        {
            var row = chunk.Slice(used * width, width);
            var value = number == 0 ? 0 : _offsets[number];

            if (number == 0)
            {
                // The head of the free list, which no object follows: type 0, next free 0, generation 0.
                row[0] = 0;
                Fill(row.Slice(1, second), 0);
                Fill(row.Slice(1 + second, third), 0);
            }
            else if (value >= 0)
            {
                row[0] = 1;
                Fill(row.Slice(1, second), value);
                Fill(row.Slice(1 + second, third), 0);
            }
            else
            {
                var located = FirstCompressed - value;
                row[0] = 2;
                Fill(row.Slice(1, second), located / ObjectStreamGroup.MaxObjects);
                Fill(row.Slice(1 + second, third), located % ObjectStreamGroup.MaxObjects);
            }

            if (++used == rows)
            {
                zlib.Write(chunk[..(used * width)]);
                used = 0;
            }
        }

        zlib.Write(chunk[..(used * width)]);
    }

    /// <summary>Writes <paramref name="value"/> big-endian into <paramref name="field"/>, which is wide enough.</summary>
    private static void Fill(Span<byte> field, long value)
    {
        for (var i = field.Length - 1; i >= 0; i--)
        {
            field[i] = (byte)value;
            value >>= 8;
        }
    }

    /// <summary>The bytes <paramref name="value"/> needs, at least one.</summary>
    private static int Width(long value)
    {
        var width = 1;

        while ((value >>= 8) > 0)
        {
            width++;
        }

        return width;
    }

    /// <summary>The <c>/ID</c> array: <paramref name="first"/> or else the second element, and <paramref name="second"/> or else the hash so far.</summary>
    private PdfArray Identifier(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        var secondElement = second.IsEmpty ? _output.GetHash(IdentifierLength) : second.ToArray();
        var firstElement = first.IsEmpty ? secondElement : first.ToArray();
        return new PdfArray(2)
        {
            new PdfString(firstElement, hexadecimal: true),
            new PdfString(secondElement, hexadecimal: true),
        };
    }

    /// <summary>Writes <c>startxref</c>, <paramref name="section"/>'s offset and <c>%%EOF</c>.</summary>
    private void WriteEnd(long section)
    {
        _output.Write("\nstartxref\n"u8);
        WriteNumber(section);
        _output.Write("\n%%EOF\n"u8);
    }

    /// <summary>
    /// Writes <paramref name="id"/>'s <c>N 0 obj</c>, checked, and marks the writer faulted until the call that started it
    /// ends: an exception thrown from here on leaves an object half written.
    /// </summary>
    private void StartObject(PdfObjectId id)
    {
        _faulted = true;
        _offsets[id.Number] = Position;
        WriteNumber(id.Number);
        _output.Write(" 0 obj\n"u8);
    }

    /// <summary>
    /// Refuses to finish for any reason that leaves the output as it is, once the group's objects are written: what
    /// <see cref="Finish"/> and <see cref="FinishAsync"/> share.
    /// </summary>
    private void CheckFinish(bool hashed)
    {
        ThrowIfUnusable();
        ThrowIfStreamOpen();

        if (hashed && !_hashIdentifier)
        {
            throw new InvalidOperationException("The writer was built not to hash, and no identifier was given.");
        }

        // The objects still gathered are written first: their numbers are reserved, and the check below counts them.
        if (_group is { Count: > 0 })
        {
            _faulted = true;
            WriteGroup(_group.Length);
            _group.Clear(_group.Length);
            _faulted = false;
        }

        for (var number = 1; number <= _reserved; number++)
        {
            if (_offsets[number] == Reserved)
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Object {number} was reserved and never written: a reference to it would name nothing."));
            }
        }
    }

    /// <summary>Writes a classic table's head, and returns the table's offset.</summary>
    private long BeginTable()
    {
        var table = Position;
        _faulted = true;
        _output.Write("xref\n0 "u8);
        WriteNumber(_reserved + 1L);
        _output.Write("\n0000000000 65535 f\r\n"u8);
        return table;
    }

    /// <summary>Writes the table's row for object <paramref name="number"/>.</summary>
    private void WriteRow(int number)
    {
        var offset = _offsets[number];

        if (offset > MaxTableOffset)
        {
            throw new Diagnostics.PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"Object {number} starts at byte {offset}, past the {MaxTableOffset} a classic table's row can give: a cross-reference stream says where it is."));
        }

        // Ten digits, a space, five digits, a space, n, CR LF: twenty bytes exactly (ISO 32000-1, 7.5.4).
        var row = _output.GetSpan(RowLength);

        // An offset from 0 to MaxTableOffset is ten digits exactly; the result is checked all the same.
        if (!offset.TryFormat(row[..10], out _, "D10", CultureInfo.InvariantCulture))
        {
            throw new InvalidOperationException($"Object {number}'s offset {offset} does not fit ten digits.");
        }

        " 00000 n\r\n"u8.CopyTo(row[10..]);
        _output.Advance(RowLength);
    }

    /// <summary>Writes the trailer, <c>startxref</c> and <c>%%EOF</c> after the table at <paramref name="table"/>.</summary>
    private void WriteTrailer(PdfDictionary trailer, long table, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        var id = Identifier(first, second);
        _output.Write("trailer\n"u8);
        _serializer.WriteDictionary(
            trailer,
            _output,
            [
                new(Size, PdfInteger.Create(_reserved + 1L)),
                new(Prev, null),
                new(XRefStm, null),
                .. StreamTrailerEntries,
                new(Id, id),
            ]);
        WriteEnd(table);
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

    private void ThrowIfUnusable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        ThrowIfFinished();
    }

    private void ThrowIfFinished()
    {
        if (_finished)
        {
            throw new InvalidOperationException("The file is finished: its trailer is written.");
        }
    }

    private void ThrowIfFaulted()
    {
        if (_faulted || _output.Faulted)
        {
            throw new InvalidOperationException("An earlier write failed: the output is unfinished, and is to be discarded.");
        }
    }

    private void ThrowIfNotDeferred()
    {
        if (!_output.Deferred)
        {
            throw new InvalidOperationException("The writer gives its bytes to the stream through its synchronous Write: it was not built deferred.");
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
