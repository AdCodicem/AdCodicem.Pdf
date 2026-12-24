using System.Globalization;
using System.IO.Compression;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.Filters;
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
/// Its memory is the buffer and one offset of 8 bytes per object reserved, in an array that doubles as it fills: up to
/// about 16 bytes per object, 24 while it grows — 16 MB for a file of a million objects —, which the cross-reference table
/// needs whatever writes it. Object streams add the group's buffer and the buffer an object stream or
/// the cross-reference stream is compressed into, the second as large as the compressed rows. An exception thrown once an object's first byte is written, or one the
/// stream throws as it is given bytes, leaves the output unfinished: every later call but <see cref="Dispose"/> refuses,
/// and what was written is to be discarded.
/// </para>
/// <para>
/// A writer made by <see cref="ForRevision"/> writes a revision appended to a file instead (M03, *Incremental update*): no
/// header, objects under the numbers and generations the caller declares, rows of the caller's own — free entries, objects
/// of the file the section lists again —, a section listing only those, in subsections, and a trailer naming the previous
/// section. It holds the whole revision until <see cref="Commit"/> gives it to the stream, so that a region of it can be
/// patched until then (<see cref="Patch"/>): ADR 18's space reserved, which M26 signs through. Its memory is the revision,
/// or, given a spill directory, what of it the limit leaves, the rest in a temporary file (<see cref="PdfOutputBuffer"/>),
/// and one row per number it lists.
/// </para>
/// </remarks>
internal sealed class PdfWriter : IObjectOutput, IDisposable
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
    private static readonly PdfName IndexKey = PdfName.Get("Index");

    /// <summary>
    /// Whether <see cref="FinishRevision"/> writes its own value for the trailer's entry <paramref name="key"/>, or leaves it
    /// out, whatever the trailer holds there: <c>/Size</c>, <c>/Prev</c>, <c>/XRefStm</c>, <c>/ID</c> and the entries of a
    /// cross-reference stream's dictionary, for either kind of section.
    /// </summary>
    internal static bool ReplacesInRevision(PdfName key)
    {
        if (key == Size || key == Prev || key == XRefStm || key == Id)
        {
            return true;
        }

        foreach (var (entry, _) in StreamTrailerEntries)
        {
            if (key == entry)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives the replacement that leaves the entry under <paramref name="key"/> out of a dictionary written.</summary>
    internal static KeyValuePair<PdfName, PdfObject?> Without(PdfName key) => new(key, value: null);

    /// <summary>A dictionary with no entry, which the writer completes with the entries of a stream it builds itself.</summary>
    private static readonly PdfDictionary NoEntries = new(0);

    /// <summary>
    /// The entries of a cross-reference stream's dictionary, which a trailer read from one carries and a classic trailer
    /// does not (ISO 32000-1, 7.5.8.2 and 7.3.8.2): the writer leaves them out.
    /// </summary>
    private static readonly KeyValuePair<PdfName, PdfObject?>[] StreamTrailerEntries =
    [
        Without(PdfName.Type),
        Without(PdfName.Get("W")),
        Without(PdfName.Get("Index")),
        Without(PdfName.Length),
        Without(PdfName.Get("Filter")),
        Without(PdfName.Get("DecodeParms")),
        Without(PdfName.Get("F")),
        Without(PdfName.Get("FFilter")),
        Without(PdfName.Get("FDecodeParms")),
        Without(PdfName.Get("DL")),
    ];

    /// <summary>
    /// The entries of a cross-reference stream's dictionary the writer does not give its own cross-reference stream, left
    /// out of the trailer it is given: the stream has no filter parameters, holds every number from 0, and lies in the file.
    /// </summary>
    private static readonly KeyValuePair<PdfName, PdfObject?>[] StreamOnlyEntries =
    [
        Without(PdfName.Get("Index")),
        Without(PdfName.Get("DecodeParms")),
        Without(PdfName.Get("F")),
        Without(PdfName.Get("FFilter")),
        Without(PdfName.Get("FDecodeParms")),
        Without(PdfName.Get("DL")),
    ];

    private readonly PdfOutputBuffer _output;
    private readonly PdfObjectSerializer _serializer;
    private readonly bool _hashIdentifier;
    private readonly long _origin;
    private readonly bool _crossReferenceStream;

    /// <summary>
    /// What the section of a revision says of each number it lists, by number; null for a whole file, whose numbers
    /// <see cref="_offsets"/> tracks.
    /// </summary>
    private readonly Dictionary<int, Row>? _rows;

    /// <summary>The number a revision's <see cref="Reserve"/> gives next: one above the highest it listed.</summary>
    private long _next;

    /// <summary>The numbers a revision skips when it comes to them (<see cref="ForRevision"/>); none for a whole file.</summary>
    private NamedNumbers _named = new(0);

    /// <summary>
    /// The <c>/Size</c> a revision's trailer gives: one above the highest number the file defines, or the revision lists or
    /// reserves.
    /// </summary>
    private long _size;

    private bool _committed;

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
        : this(output, maxDepth, hashIdentifier, origin, deferred, crossReferenceStream, objectStreams, revision: false, hashSeed: default, CheckedVersion(version))
    {
        // The header, then a comment of four bytes above 127: the binary marker that tells a transfer the file is binary,
        // which PDF/A requires (ISO 19005-1, 6.1.2).
        _output.Write("%PDF-"u8);
        WriteAscii(version);
        _output.Write([(byte)'\n', (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);
    }

    private PdfWriter(
        Stream output,
        int maxDepth,
        bool hashIdentifier,
        long origin,
        bool deferred,
        bool crossReferenceStream,
        bool objectStreams,
        bool revision,
        ReadOnlySpan<byte> hashSeed,
        string? version = null,
        string? spillDirectory = null,
        long spillPast = long.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(output);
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

        if (version is null && !revision)
        {
            throw new ArgumentNullException(nameof(version));
        }

        if (objectStreams && !crossReferenceStream)
        {
            throw new ArgumentException("Object streams need a cross-reference stream: a classic table cannot say where in a stream an object is.", nameof(objectStreams));
        }

        // The serializer checks its depth before the buffer is rented, so that a refusal leaves nothing to return.
        _serializer = new PdfObjectSerializer(maxDepth);
        _output = new PdfOutputBuffer(output, hashIdentifier, hashSeed, deferred: deferred, held: revision, spillDirectory, spillPast);
        _hashIdentifier = hashIdentifier;
        _origin = origin;
        _crossReferenceStream = crossReferenceStream;
        _group = objectStreams ? new ObjectStreamGroup() : null;
        _rows = revision ? new Dictionary<int, Row>(SeededComparer.Instance) : null;
    }

    /// <summary>
    /// Makes a writer of a revision appended to a file (M03, *Incremental update*), held whole until <see cref="Commit"/>.
    /// </summary>
    /// <param name="output">The stream the revision goes to, after the file's bytes; the caller's, never closed here.</param>
    /// <param name="maxDepth">How deeply containers may nest: the reading document's <c>MaxNestingDepth</c>.</param>
    /// <param name="origin">
    /// The offset, in the frame the file's own offsets count in — from its header —, of the first byte written here: the
    /// file's length less the bytes before its header.
    /// </param>
    /// <param name="previousIdentifier">
    /// The second element of the file's identifier, which the hash of an identifier computed here takes before the bytes
    /// written; empty when the file has none.
    /// </param>
    /// <param name="crossReferenceStream">Whether <see cref="FinishRevision"/> writes a cross-reference stream rather than a table.</param>
    /// <param name="lineFeedFirst">Whether a line feed goes first, so that the revision does not run into a file that does not end on one.</param>
    /// <param name="size">
    /// The least <c>/Size</c> the revision's trailer gives: one above the highest number any section of the file defines or the
    /// caller declares. A number listed or reserved past it raises it.
    /// </param>
    /// <param name="firstNumber">
    /// The number <see cref="Reserve"/> gives first: <paramref name="size"/> or above — above every number the file names, so
    /// that no reference it holds to an object it lacks reads one written here (#654) —, so that none is used twice.
    /// </param>
    /// <param name="named">
    /// The numbers the file names past the window its scan counted in, which <see cref="Reserve"/> skips when it comes to
    /// them (#662); null for none.
    /// </param>
    /// <param name="spillDirectory">
    /// Where the revision goes on in a temporary file once it would hold more than <paramref name="spillPast"/> bytes in
    /// memory; null, the default, to hold it whole in memory.
    /// </param>
    /// <param name="spillPast">How many bytes of the revision memory holds at most, with a <paramref name="spillDirectory"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="output"/> does not write.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="maxDepth"/> or <paramref name="size"/> is less than 1, <paramref name="firstNumber"/> is less than
    /// <paramref name="size"/>, or <paramref name="origin"/> is negative, or past <see cref="MaxTableOffset"/> for a writer of a
    /// classic table.
    /// </exception>
    public static PdfWriter ForRevision(
        Stream output,
        int maxDepth,
        long origin,
        ReadOnlySpan<byte> previousIdentifier,
        bool crossReferenceStream,
        bool lineFeedFirst,
        long size,
        long firstNumber,
        NamedNumbers? named = null,
        string? spillDirectory = null,
        long spillPast = long.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(firstNumber, size);
        var writer = new PdfWriter(
            output, maxDepth, hashIdentifier: true, origin, deferred: false, crossReferenceStream, objectStreams: false, revision: true, previousIdentifier, spillDirectory: spillDirectory, spillPast: spillPast)
        {
            _next = firstNumber,
            _size = size,
            _named = named ?? new(0),
        };

        if (lineFeedFirst)
        {
            writer._output.Write("\n"u8);
        }

        return writer;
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

    /// <summary>Reserves the next object number, of generation 0, whose body <see cref="WriteObject"/> or <see cref="BeginStream(PdfObjectId, PdfDictionary, bool, IPdfReferenceMap?)"/> writes.</summary>
    /// <remarks>
    /// A number may be reserved while a stream is open or an object is being written — for a reference its value holds, as
    /// a map gives them while the value is written —, and after a write failed, which leaves the output as it is. A
    /// revision's numbers start above the highest the file names (<see cref="ForRevision"/>).
    /// </remarks>
    /// <exception cref="InvalidOperationException">The file is finished, or every object number is taken.</exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A revision's scan of the numbers the file names was cut by a guard, and could not see them all (<see cref="NamedNumbers.Next"/>).
    /// </exception>
    public PdfObjectId Reserve()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFinished();

        if (_rows is not null)
        {
            // A revision's numbers are listed by number, not tracked in an array: only the largest number bounds them. A number
            // the file names past the window its scan counted in is skipped, never given (#662).
            _next = _named.Next(_next);

            if (_next > int.MaxValue)
            {
                throw new InvalidOperationException("Every object number is taken: the file names, or the revision declares, 2147483647.");
            }

            var next = (int)_next++;
            _size = Math.Max(_size, _next);
            _rows.Add(next, new Row(1, Reserved, 0, Own: true));
            _reserved++;
            return new PdfObjectId(next);
        }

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

    /// <summary>
    /// Declares that a revision writes object <paramref name="id"/>, under its own number and generation: a changed object of
    /// the file, or one the caller added. <see cref="WriteObject"/> or <see cref="BeginStream(PdfObjectId, PdfDictionary, bool, IPdfReferenceMap?)"/> then writes its body.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="id"/>'s number is not positive, or its generation is not between 0 and 65,535.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The writer writes a whole file; the revision lists the number already; or the file is finished.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public void Declare(PdfObjectId id)
    {
        CheckRow(id.Number, id.Generation);
        _rows!.Add(id.Number, new Row(1, Reserved, id.Generation, Own: true));
        _reserved++;
    }

    /// <summary>
    /// Lists, in a revision's section, object <paramref name="number"/> as free: its row names <paramref name="next"/>, the
    /// next free number, and <paramref name="generation"/>, the one a later object of that number would take (ISO 32000-1,
    /// 7.5.4).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="number"/> or <paramref name="next"/> is negative, or <paramref name="generation"/> is not between 0 and
    /// 65,535.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The writer writes a whole file; the revision lists the number already; or the file is finished.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public void ListFree(int number, int next, int generation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(next);
        CheckRow(number, generation, allowZero: true);
        _rows!.Add(number, new Row(0, next, generation));
    }

    /// <summary>
    /// Lists, in a revision's section, object <paramref name="number"/> of the file where it already is: at
    /// <paramref name="offset"/>, counted in the file's frame, under <paramref name="generation"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="number"/> is not positive, <paramref name="offset"/> is negative, or <paramref name="generation"/> is not
    /// between 0 and 65,535.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The writer writes a whole file; the revision lists the number already; or the file is finished.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public void ListPlaced(int number, long offset, int generation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        CheckRow(number, generation);
        _rows!.Add(number, new Row(1, offset, generation));
    }

    /// <summary>
    /// Lists, in a revision's section, object <paramref name="number"/> of the file where it already is: the
    /// <paramref name="index"/>th object of the object stream <paramref name="objectStream"/>. Only a cross-reference stream
    /// says so (ISO 32000-1, 7.5.8.3).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="number"/> or <paramref name="objectStream"/> is not positive, or <paramref name="index"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The writer writes a whole file, or a classic table; the revision lists the number already; or the file is finished.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public void ListCompressed(int number, int objectStream, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(objectStream);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        CheckRow(number, 0);

        if (!_crossReferenceStream)
        {
            throw new InvalidOperationException("A classic table cannot say where in an object stream an object is: only a cross-reference stream lists it.");
        }

        _rows!.Add(number, new Row(2, objectStream, index));
    }

    /// <summary>
    /// Has every object written after it that holds <paramref name="array"/> — that instance — write after its elements a
    /// reference to each of <paramref name="references"/>, as <see cref="PdfObjectSerializer.Continue"/> says: the pages a
    /// repair attaches at a page tree root's end, which no array holds (#849).
    /// </summary>
    /// <param name="array">The array continued, known by its identity.</param>
    /// <param name="references">The objects referred to, as the document written names them, mapped as the object's own references are.</param>
    internal void ContinueArray(PdfArray array, ReadOnlyMemory<PdfObjectId> references) => _serializer.Continue(array, references);

    /// <summary>Writes the indirect object <paramref name="id"/>, whose value is <paramref name="value"/>.</summary>
    /// <param name="id">The object's number, reserved.</param>
    /// <param name="value">The object's value.</param>
    /// <param name="map">What gives each reference the value holds its identifier in the file written; null to write them as they are.</param>
    /// <param name="compressed">
    /// Whether the object goes into an object stream, as <see cref="ObjectStreamGroup"/> groups them, rather than on its own:
    /// only for a writer built with object streams. The object is written on its own all the same when it is larger than
    /// a group.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is a stream, which <see cref="BeginStream(PdfObjectId, PdfDictionary, bool, IPdfReferenceMap?)"/> writes.</exception>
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

    /// <inheritdoc/>
    /// <remarks>The data is copied a piece at a time, as <see cref="StreamCopy"/> copies it.</remarks>
    public ValueTask WriteStream(
        PdfObjectId id, PdfStream stream, PdfFileReader monitor, byte[] buffer, IPdfReferenceMap map, bool flush, CancellationToken cancellationToken) =>
        StreamCopy.Write(this, monitor, id, stream, buffer, map, flush, cancellationToken);

    /// <summary>
    /// Writes the stream <paramref name="id"/>'s dictionary and opens its data, produced on the fly, which the caller writes
    /// into the stream returned and the writer ends with <see cref="EndStream"/>: an object written after the stream gives its
    /// length.
    /// </summary>
    /// <param name="id">The stream's number, reserved.</param>
    /// <param name="dictionary">
    /// The stream's dictionary, written with its <c>/Length</c> replaced by the writer's — and, when compressing, a
    /// <c>/Filter /FlateDecode</c> added.
    /// </param>
    /// <param name="compress">
    /// Whether the writer compresses the data with Flate as it comes: only for a dictionary that names no filter and no filter
    /// parameters, since the data would otherwise be decoded with filters it was not encoded with.
    /// </param>
    /// <param name="map">What gives each reference the dictionary holds its identifier in the file written; none to write them as they are.</param>
    /// <returns>The data, write-only, forward-only, until <see cref="EndStream"/>.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="compress"/> is asked for a dictionary that names a filter or filter parameters.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; the file is finished; or an earlier
    /// write failed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">The dictionary holds a value no file holds.</exception>
    public Stream BeginStream(PdfObjectId id, PdfDictionary dictionary, bool compress, IPdfReferenceMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(dictionary);

        if (compress)
        {
            ThrowIfFiltered(dictionary);
        }

        // Every refusal comes before the length's number is reserved, so that a refused call reserves nothing.
        CheckObject(id);
        return StartStream(id, dictionary, compress, map);
    }

    /// <summary>
    /// Writes the stream <paramref name="id"/>'s dictionary and opens its data, as
    /// <see cref="BeginStream(PdfObjectId, PdfDictionary, bool, IPdfReferenceMap?)"/> does, where the data's length is known
    /// before the data: written directly, and checked when the stream ends.
    /// </summary>
    /// <param name="id">The stream's number, reserved.</param>
    /// <param name="dictionary">The stream's dictionary, written with its <c>/Length</c> replaced by the writer's.</param>
    /// <param name="length">The data's length, as the file holds it.</param>
    /// <param name="compress">Refused: data compressed as it comes has no length known before it.</param>
    /// <param name="map">What gives each reference the dictionary holds its identifier in the file written; none to write them as they are.</param>
    /// <returns>The data, write-only, forward-only, until <see cref="EndStream"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="compress"/> is asked for.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="id"/> was not reserved, or is written already; a stream is open; the file is finished; or an earlier
    /// write failed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">The dictionary holds a value no file holds.</exception>
    public Stream BeginStream(PdfObjectId id, PdfDictionary dictionary, long length, bool compress, IPdfReferenceMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        if (compress)
        {
            throw new ArgumentException("A stream compressed on the fly is given its length after its data, which the compressor writes.", nameof(length));
        }

        CheckObject(id);
        return StartStream(id, dictionary, compress: false, map, length);
    }

    private static void ThrowIfFiltered(PdfDictionary dictionary)
    {
        if (dictionary.ContainsKey(Filter) || dictionary.ContainsKey(DecodeParms))
        {
            throw new ArgumentException("A stream compressed on the fly names no filter and no filter parameters of its own: its data would be decoded with filters it was not encoded with.", nameof(dictionary));
        }
    }

    /// <summary>Starts a stream whose arguments were checked, its rows predicted as <paramref name="predicted"/> shapes them where they are.</summary>
    private Stream StartStream(PdfObjectId id, PdfDictionary dictionary, bool compress, IPdfReferenceMap? map, long? length = null, SampleRows? predicted = null)
    {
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

        if (predicted is { } rows)
        {
            data = new PngPredictorStream(data, rows);
        }

        _open = new OpenStream(id, body, data, length, lengthId);
        _faulted = false;
        return data;
    }

    /// <summary>
    /// Starts the stream of an image whose plain samples are given next: compressed with Flate as they come, each row predicted
    /// where its samples are bytes (<see cref="PngPredictorStream"/>), under an indirect length.
    /// </summary>
    /// <param name="id">The stream's identifier, reserved.</param>
    /// <param name="dictionary">The image's dictionary, which names no filter and no filter parameters.</param>
    /// <param name="samples">The shape of the rows.</param>
    /// <param name="map">What gives each reference the dictionary holds its identifier in the file written; null to write them as they are.</param>
    /// <returns>The samples, write-only, forward-only, until <see cref="EndStream"/>.</returns>
    /// <exception cref="ArgumentException">The dictionary names a filter or filter parameters.</exception>
    public Stream BeginSamples(PdfObjectId id, PdfDictionary dictionary, SampleRows samples, IPdfReferenceMap? map = null)
    {
        if (!samples.Predicted)
        {
            return BeginStream(id, dictionary, compress: true, map);
        }

        ThrowIfFiltered(dictionary);
        CheckObject(id);
        var predicted = new PdfDictionary(dictionary.Count + 1);

        foreach (var (key, value) in dictionary)
        {
            predicted.Set(key, value);
        }

        var parameters = new PdfDictionary(4);
        parameters.Set(PdfName.Get("Predictor"), PdfInteger.Create(15));
        parameters.Set(PdfName.Get("Colors"), PdfInteger.Create(samples.Colors));
        parameters.Set(PdfName.Get("BitsPerComponent"), PdfInteger.Create(samples.BitsPerComponent));
        parameters.Set(PdfName.Get("Columns"), PdfInteger.Create(samples.Columns));
        predicted.Set(DecodeParms, parameters);
        return StartStream(id, predicted, compress: true, map, predicted: samples);
    }

    /// <summary>
    /// Ends the stream <see cref="BeginStream(PdfObjectId, PdfDictionary, bool, IPdfReferenceMap?)"/> opened: its data flushed, <c>endstream</c>, and the object giving its length
    /// when the length is indirect.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// No stream is open; an earlier write failed; or the data's length is not the one <see cref="BeginStream(PdfObjectId, PdfDictionary, long, bool, IPdfReferenceMap?)"/> was given.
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

        ThrowIfRevision();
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

    /// <summary>
    /// Finishes a revision: its section — a classic table or a cross-reference stream, listing in subsections the numbers the
    /// revision declared, reserved or listed —, its trailer, <c>startxref</c> and <c>%%EOF</c>, held with the rest until
    /// <see cref="Commit"/>.
    /// </summary>
    /// <param name="trailer">
    /// The trailer's entries: the previous trailer's, and what the caller changed. The writer gives <c>/Size</c> — one above
    /// the highest number the file defines or the revision lists —, <c>/Prev</c> and <c>/ID</c>, and leaves out an
    /// <c>/XRefStm</c> and the entries of a cross-reference stream's dictionary, which describe a section this one is not.
    /// </param>
    /// <param name="previous">The offset of the file's newest section, which <c>/Prev</c> names; -1 for none, a section that lists every object itself.</param>
    /// <param name="first">The identifier's first element; empty to take the second.</param>
    /// <param name="second">
    /// The identifier's second element; empty to compute it from the file's previous one and the bytes written before the
    /// trailer — before the cross-reference stream, which holds it.
    /// </param>
    /// <param name="map">
    /// What gives the trailer's references and direct streams their numbers, or null to write each reference as it is. A
    /// stream it maps must already be written: no number is reserved once the section is.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// The writer writes a whole file; a number was declared or reserved and never written; a stream is open; the file is
    /// finished; or an earlier write failed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">
    /// The trailer holds a value no file holds, or an object starts past the offset a classic table can give.
    /// </exception>
    public void FinishRevision(
        PdfDictionary trailer, long previous, ReadOnlySpan<byte> first = default, ReadOnlySpan<byte> second = default, IPdfReferenceMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(trailer);
        ArgumentOutOfRangeException.ThrowIfLessThan(previous, -1);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_rows is null)
        {
            throw new InvalidOperationException("The writer writes a whole file: Finish ends it.");
        }

        CheckFinish(second.IsEmpty);
        PdfObject? prev = previous >= 0 ? PdfInteger.Create(previous) : null;

        if (_crossReferenceStream)
        {
            var self = Reserve();
            var position = Position;
            _faulted = true;
            var id = Identifier(first, second);
            _rows[self.Number] = _rows[self.Number] with { Second = position };
            var numbers = SortedNumbers();
            long largest = 0;
            var largestThird = 0;

            foreach (var number in numbers)
            {
                var row = _rows[number];
                largest = Math.Max(largest, row.Second);
                largestThird = Math.Max(largestThird, row.Third);
            }

            var secondWidth = Width(largest);
            var thirdWidth = Width(largestThird);
            var index = new PdfArray();
            var compressed = _compressed ??= new MemoryStream();
            WriteRevisionRows(compressed, numbers, secondWidth, thirdWidth, index);

            StartObject(self);
            _serializer.WriteDictionary(
                trailer,
                _output,
                [
                    new(Prev, prev),
                    Without(XRefStm),
                    .. StreamOnlyEntries,
                    new(PdfName.Type, XRef),
                    new(Size, PdfInteger.Create(_size)),
                    new(IndexKey, index),
                    new(W, new PdfArray(3) { PdfInteger.Create(1), PdfInteger.Create(secondWidth), PdfInteger.Create(thirdWidth) }),
                    new(Filter, FlateDecode),
                    new(PdfName.Length, PdfInteger.Create(compressed.Length)),
                    new(Id, id),
                ],
                map);
            _output.Write("\nstream\n"u8);
            _output.Write(compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
            _output.Write("\nendstream\nendobj\n"u8);
            WriteEnd(position);
        }
        else
        {
            var table = Position;
            _faulted = true;
            _output.Write("xref\n"u8);
            var numbers = SortedNumbers();

            for (var start = 0; start < numbers.Length;)
            {
                var end = RunEnd(numbers, start);
                WriteNumber(numbers[start]);
                _output.Write(" "u8);
                WriteNumber(end - start);
                _output.Write("\n"u8);

                for (var i = start; i < end; i++)
                {
                    var row = _rows[numbers[i]];
                    WriteRow(numbers[i], row.Second, row.Third, free: row.Type == 0);
                }

                start = end;
            }

            var id = Identifier(first, second);
            _output.Write("trailer\n"u8);
            _serializer.WriteDictionary(
                trailer,
                _output,
                [
                    new(Size, PdfInteger.Create(_size)),
                    new(Prev, prev),
                    Without(XRefStm),
                    .. StreamTrailerEntries,
                    new(Id, id),
                ],
                map);
            WriteEnd(table);
        }

        _finished = true;
        _faulted = false;
    }

    /// <summary>
    /// Overwrites, in a revision not yet given to the stream, the bytes at <paramref name="position"/> — an offset in the
    /// file's frame, as <see cref="Position"/> gives them — with <paramref name="bytes"/>: a region the caller wrote to patch,
    /// a signature's placeholder (ADR 18). The identifier computed when the revision was finished is not computed again.
    /// </summary>
    /// <exception cref="InvalidOperationException">The writer writes a whole file, or the revision was given to the stream.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The bytes do not lie wholly within the revision.</exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public void Patch(long position, ReadOnlySpan<byte> bytes)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_rows is null || _committed)
        {
            throw new InvalidOperationException("Only a revision not yet given to the stream can be patched: a whole file's bytes go to the stream as they are written.");
        }

        _output.Patch(position - _origin, bytes);
    }

    /// <summary>Gives the stream a finished revision, through its synchronous <c>Write</c>: nothing can be patched after.</summary>
    /// <exception cref="InvalidOperationException">The writer writes a whole file, or the revision is not finished, or was given already.</exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public void Commit()
    {
        CheckCommit();
        _committed = true;
        _output.Flush();
    }

    /// <summary>Gives the stream a finished revision, through its <c>WriteAsync</c> alone: nothing can be patched after.</summary>
    /// <param name="cancellationToken">Given to the stream's write.</param>
    /// <exception cref="InvalidOperationException">The writer writes a whole file, or the revision is not finished, or was given already.</exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public ValueTask CommitAsync(CancellationToken cancellationToken)
    {
        CheckCommit();
        _committed = true;
        return _output.FlushAsync(cancellationToken);
    }

    /// <summary>
    /// Gets the bytes of a finished revision not yet given to the stream — the line feed that may go first included —: what the
    /// file will hold past its own bytes once committed, read from memory and from the temporary file that holds what memory
    /// does not, valid until <see cref="Commit"/> or <see cref="Dispose"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The writer writes a whole file, or the revision is not finished, or was given already.</exception>
    /// <exception cref="ObjectDisposedException">The writer is disposed of.</exception>
    public PdfFileSource FinishedRevision
    {
        get
        {
            CheckCommit();
            return new HeldRevision(_output);
        }
    }

    /// <summary>Gets how many bytes the writer has written, those it holds included.</summary>
    public long BytesWritten => _output.Position;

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

        if (_rows is not null)
        {
            if (!_rows.TryGetValue(id.Number, out var row) || !row.Own || row.Third != id.Generation)
            {
                throw new InvalidOperationException($"Object {id} was not declared or reserved by this writer.");
            }

            if (row.Second != Reserved)
            {
                throw new InvalidOperationException($"Object {id} is written already.");
            }

            return;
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

    /// <summary>Refuses a row a revision cannot list: from a whole file's writer, of an impossible number or generation, or listed already.</summary>
    private void CheckRow(int number, int generation, bool allowZero = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFinished();

        if (_rows is null)
        {
            throw new InvalidOperationException("The writer writes a whole file: it lists only the objects it writes.");
        }

        if (allowZero ? number < 0 : number < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(number), number, "An object's number is positive (ISO 32000-1, 7.3.10); 0 heads the free list.");
        }

        if ((uint)generation > 65_535)
        {
            throw new ArgumentOutOfRangeException(nameof(generation), generation, "A generation is between 0 and 65,535 (ISO 32000-1, 7.3.10).");
        }

        if (_rows.ContainsKey(number))
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The revision lists object {number} already."));
        }

        _next = Math.Max(_next, number + 1L);
        _size = Math.Max(_size, number + 1L);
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
                Without(Prev),
                Without(XRefStm),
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

        if (_rows is not null)
        {
            _rows[id.Number] = _rows[id.Number] with { Second = Position };
        }
        else
        {
            _offsets[id.Number] = Position;
        }

        WriteNumber(id.Number);
        _output.Write(" "u8);
        WriteNumber(id.Generation);
        _output.Write(" obj\n"u8);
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

        if (_rows is not null)
        {
            foreach (var (number, row) in _rows)
            {
                if (row.Own && row.Second == Reserved)
                {
                    throw new InvalidOperationException(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Object {number} was declared or reserved and never written: the section would place it nowhere."));
                }
            }

            return;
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
    private void WriteRow(int number) => WriteRow(number, _offsets[number], 0, free: false);

    /// <summary>
    /// Writes a table's row: <paramref name="offset"/> — or, free, the next free number — and <paramref name="generation"/>.
    /// </summary>
    private void WriteRow(int number, long offset, int generation, bool free)
    {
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

        row[10] = (byte)' ';
        _ = generation.TryFormat(row.Slice(11, 5), out _, "D5", CultureInfo.InvariantCulture);
        (free ? " f\r\n"u8 : " n\r\n"u8).CopyTo(row[16..]);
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
                Without(Prev),
                Without(XRefStm),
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

    /// <summary>Refuses a version a header cannot name, and returns it.</summary>
    private static string CheckedVersion(string version)
    {
        ArgumentNullException.ThrowIfNull(version);

        // As the reader yields a version (ISO 32000-1, 7.5.2): one digit, a point, one digit.
        if (version is not [>= '0' and <= '9', '.', >= '0' and <= '9'])
        {
            throw new ArgumentException($"The version {version} is not one digit, a point and one digit.", nameof(version));
        }

        return version;
    }

    /// <summary>The numbers a revision lists, in order.</summary>
    private int[] SortedNumbers()
    {
        var numbers = new int[_rows!.Count];
        _rows.Keys.CopyTo(numbers, 0);
        Array.Sort(numbers);
        return numbers;
    }

    /// <summary>Where the run of consecutive numbers starting at <paramref name="start"/> ends: a subsection of a section.</summary>
    private static int RunEnd(int[] numbers, int start)
    {
        var end = start + 1;

        while (end < numbers.Length && numbers[end] == numbers[end - 1] + 1)
        {
            end++;
        }

        return end;
    }

    /// <summary>
    /// Compresses into <paramref name="compressed"/>, emptied first, a revision's rows for <paramref name="numbers"/>, its fields
    /// 1, <paramref name="second"/> and <paramref name="third"/> bytes wide, big-endian, and puts each subsection's first
    /// number and count in <paramref name="index"/>.
    /// </summary>
    private void WriteRevisionRows(MemoryStream compressed, int[] numbers, int second, int third, PdfArray index)
    {
        var width = 1 + second + third;
        Span<byte> chunk = stackalloc byte[4096];
        var rows = chunk.Length / width;
        var used = 0;
        compressed.SetLength(0);

        using var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true);

        for (var start = 0; start < numbers.Length;)
        {
            var end = RunEnd(numbers, start);
            index.Add(PdfInteger.Create(numbers[start]));
            index.Add(PdfInteger.Create(end - start));

            for (var i = start; i < end; i++)
            {
                var value = _rows![numbers[i]];
                var row = chunk.Slice(used * width, width);
                row[0] = value.Type;
                Fill(row.Slice(1, second), value.Second);
                Fill(row.Slice(1 + second, third), value.Third);

                if (++used == rows)
                {
                    zlib.Write(chunk[..(used * width)]);
                    used = 0;
                }
            }

            start = end;
        }

        zlib.Write(chunk[..(used * width)]);
    }

    private void CheckCommit()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();

        if (_rows is null || !_finished || _committed)
        {
            throw new InvalidOperationException("Only a finished revision, not yet given to the stream, is committed.");
        }
    }

    private void ThrowIfRevision()
    {
        if (_rows is not null)
        {
            throw new InvalidOperationException("The writer writes a revision: FinishRevision ends it.");
        }
    }

    private sealed record OpenStream(PdfObjectId Id, PdfStreamBody Body, Stream Data, long? Length, PdfObjectId LengthId);

    /// <summary>
    /// One row of a revision's section, as a cross-reference stream holds it (ISO 32000-1, 7.5.8.3): its type — 0 free, 1 at
    /// an offset, 2 in an object stream — and its two fields. <see cref="Own"/> marks an object the revision writes, whose
    /// offset is <see cref="Reserved"/> until it is.
    /// </summary>
    private readonly record struct Row(byte Type, long Second, int Third, bool Own = false);
}
