using System.Globalization;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Builds objects from PDF syntax.
/// </summary>
/// <remarks>
/// The parser assumes nothing about the file being correct. Every loop terminates on end of input, nesting
/// is bounded, and a construct it cannot make sense of becomes a null object plus a diagnostic — never an
/// exception, and never an unbounded amount of work.
/// </remarks>
internal ref struct PdfObjectParser
{

    /// <summary>
    /// How many bytes after a stream's data the reader reads first to decide whether <c>endstream</c> follows it, and
    /// whether <c>endobj</c> follows that: the few bytes of white space or comment files put before and between the two
    /// keywords, and the keywords with the byte after each.
    /// </summary>
    /// <remarks>
    /// No bound (ADR 34): a first read, not what the reader reads. White space and comments that run past it are read on as
    /// far as they go (#174), and what follows them decides.
    /// </remarks>
    internal const int EndObjLookahead = 64;

    /// <summary>The nesting a parser follows when it is given none, <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>'s default.</summary>
    internal const int DefaultMaxDepth = Documents.PdfReaderLimits.DefaultNestingDepth;

    private static ReadOnlySpan<byte> EndStreamKeyword => StreamEnds.EndStreamKeyword;

    private readonly ReadOnlyMemory<byte> _memory;
    private readonly IPdfObjectSource? _source;
    private readonly PdfDiagnostics? _diagnostics;
    private readonly IPdfStreamDataProvider? _streamData;
    private readonly IPdfFileEdge? _fileEdge;
    private readonly long _baseOffset;

    /// <summary>
    /// Whether the parse reads the stream a dictionary introduces, or stops at its <c>stream</c> keyword: an object stream
    /// member's parse stops there, a member written as a stream being no value (#161), and so does the parse of what follows
    /// a <c>trailer</c> keyword in a rebuild's scan for trailers, which takes the dictionary alone and loads nothing (#171).
    /// </summary>
    private readonly bool _readsStreams;

    /// <summary>
    /// Whether the buffer ends where the data does — the file, or an object stream's decoded data —, rather than at the
    /// edge of a window the reader may grow: only then is what the end of the buffer cuts short the data's fault.
    /// </summary>
    private readonly bool _endsData;

    /// <summary>
    /// Whether the buffer ends where a guard stops the reading — the largest window it allows, short of the end of the data
    /// —, rather than at the edge of a window the reader may still grow: a token that edge parts is then no value of the
    /// file's, and dropped (<see cref="EndsAtGuardEdge"/>).
    /// </summary>
    private readonly bool _guardEdge;

    /// <summary>
    /// Whether the bytes end at a place an index gives another object, the first of more than
    /// <see cref="PdfFileReader.MaxPlacedHeadersInValue"/> inside this one, rather than where the file does: its reports name
    /// it.
    /// </summary>
    private readonly bool _endsAtPlacedHeader;

    /// <summary>
    /// Whether the value just parsed was dropped, a token a guard's edge parted, or an integer that may start a reference
    /// that edge cuts: an array leaves it out, a dictionary the key it was the value of.
    /// </summary>
    private bool _parted;

    private PdfLexer _lexer;

    /// <summary>Whether the parse met the end of its buffer, where it may have cut an object short.</summary>
    private bool _truncated;

    /// <summary>
    /// Where the value of the last indirect object read ends, where the end of the buffer cut nothing of it
    /// (<see cref="WholeValueEnd"/>); -1 otherwise.
    /// </summary>
    private int _wholeValueEnd = -1;

    /// <summary>
    /// Whether the end of the data was reported already: a cut leaves every construct around it open, and is reported
    /// once, for the innermost.
    /// </summary>
    private bool _cutReported;

    /// <summary>
    /// Where the header of the object after this one starts, in the buffer, when one ended the containers this object left
    /// open, where a value or a key was expected (#230); -1 when none did.
    /// </summary>
    private int _headerAt = -1;

    /// <summary>
    /// Whether the header <see cref="_headerAt"/> says is one a window's edge left undecided, which a larger window may show
    /// is none: what the edge made of it, which ends the containers as a header does, but reports nothing and gives the key
    /// before it no value (#230).
    /// </summary>
    private bool _headerUndecided;

    /// <summary>
    /// Whether a window's edge left the look-ahead of an integer undecided — "12 0" that may be what the edge left of
    /// "12 0 R", or "12 0 R" that may be what it left of "12 0 RG" —: what the parse reads after the integer is what the
    /// edge made of the reference, not what follows the object (#224).
    /// </summary>
    private bool _lookAheadCut;

    /// <summary>
    /// Whether the last stream read kept a declared length that neither <c>endstream</c> nor <c>endobj</c> follows: where
    /// its object ends is unknown, and its <c>endobj</c> is not judged.
    /// </summary>
    private bool _endObjUnknown;

    private EndObjState _endObj;

    /// <summary>What was found of the last stream read, when the file did not confirm its length.</summary>
    private StreamLengthFault? _lengthFault;

    /// <summary>
    /// Whether the data of the last stream read starts past white space between its <c>stream</c> keyword and the end of
    /// line (<see cref="PdfDiagnosticCode.StreamKeywordWhiteSpace"/>).
    /// </summary>
    private bool _keywordWhiteSpace;

    /// <summary>
    /// What follows the data of the last stream read, when the provider was asked: what follows its <c>endstream</c>, or,
    /// when it has none, whether its object's <c>endobj</c> ends it; null otherwise.
    /// </summary>
    private EndObjState? _endObjAfterStream;

    /// <summary>
    /// The number of the indirect object being read, whose own entries in the indexes do not end a search for its
    /// stream's <c>endstream</c>; 0 for a value read alone.
    /// </summary>
    private int _objectNumber;

    /// <summary>
    /// Whether the value is an indirect object's, read after its header: a report of the header that ended a container left
    /// open names the object it ended, which a trailer, or a value read alone, is not.
    /// </summary>
    private bool _inObject;

    /// <summary>
    /// The object stream member the buffer holds, when it is an object stream's decoded data rather than bytes of the
    /// file; null otherwise.
    /// </summary>
    private ObjectStreamMember? _member;

    /// <summary>
    /// Where the <c>stream</c> keyword a parse that reads no stream stopped at starts, or -1 when it met none.
    /// </summary>
    private int _streamStop = -1;

    /// <summary>
    /// How many containers were open around the dictionary whose <c>stream</c> keyword a parse that reads no stream stopped
    /// at, or -1 when it met none.
    /// </summary>
    private int _streamStopDepth = -1;

    /// <summary>How deeply containers may nest, <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>.</summary>
    private readonly int _maxDepth;

    /// <summary>
    /// The document's guards, which word the report of a container nested past <see cref="_maxDepth"/>, and say whether the
    /// document throws on a guard; null for the default guards. The parser throws nothing: the reader throws, where the
    /// document asks, for a parse it keeps (<see cref="NestingCutMessage"/>).
    /// </summary>
    private readonly PdfLimitGuard? _guard;

    /// <summary>Whether a container nested past <see cref="_maxDepth"/>, or past what the thread's stack holds, read as null.</summary>
    private bool _nestingCut;

    /// <summary>Whether the thread's stack, rather than <see cref="_maxDepth"/>, cut a container.</summary>
    private bool _cutByStack;

    /// <summary>The message of the first container cut, and where it is placed; null while none was.</summary>
    private string? _nestingCutMessage;

    private long _nestingCutAt;

    /// <summary>Where the header of the last indirect object <see cref="TryReadIndirectObject"/> read starts, in the buffer.</summary>
    private int _headerStart;

    /// <summary>
    /// Where the object number of the last indirect object <see cref="TryReadIndirectObject"/> read ends, in the buffer
    /// (<see cref="HeaderNumberEnd"/>).
    /// </summary>
    private int _headerNumberEnd;

    /// <summary>Where the <c>obj</c> keyword of the last indirect object <see cref="TryReadIndirectObject"/> read ends.</summary>
    private int _headerEnd;

    /// <summary>
    /// Whether the end of the buffer came before the value of the last indirect object <see cref="TryReadIndirectObject"/>
    /// read said what it is (<see cref="ValueKindCut"/>).
    /// </summary>
    private bool _valueKindCut;

    /// <summary>Creates a parser over <paramref name="memory"/>.</summary>
    /// <param name="memory">The bytes to parse.</param>
    /// <param name="baseOffset">Where the bytes start in the file.</param>
    /// <param name="source">Resolves what the objects read refer to.</param>
    /// <param name="diagnostics">Receives what parsing met.</param>
    /// <param name="streamData">Serves the data of a stream from the file, past the bytes given.</param>
    /// <param name="endsData">
    /// Whether the bytes end where the file does; when they end at a window's edge instead, what that edge cuts short is
    /// not reported, and <see cref="IsTruncated"/> asks for a larger window.
    /// </param>
    /// <param name="fileEdge">
    /// Says what the file holds right past the bytes given, for a parser no <paramref name="streamData"/> backs; one that
    /// serves stream data says it too.
    /// </param>
    /// <param name="readsStreams">
    /// Whether a stream a dictionary introduces is read — its data, and what its <c>/Length</c> names —; when it is not, the
    /// parse stops at its <c>stream</c> keyword, the dictionary given as it was read, and <see cref="StoppedAtStream"/> says
    /// so, <see cref="StreamStop"/> where, and <see cref="StreamStopDepth"/> inside how many containers.
    /// </param>
    /// <param name="maxDepth">How deeply containers may nest, <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>.</param>
    /// <param name="guard">The document's guards, which word the report of a container nested past it; null for the defaults.</param>
    /// <param name="guardEdge">
    /// Whether the bytes, which do not end the data, end where a guard stops the reading, the largest window it allows: a
    /// token their edge parts is then dropped, rather than kept as far as it was read (<see cref="EndsAtGuardEdge"/>).
    /// </param>
    /// <param name="endsAtPlacedHeader">
    /// Whether the bytes, which end the data, end at a place an index gives another object inside this one, the first of
    /// more than <see cref="PdfFileReader.MaxPlacedHeadersInValue"/>, which what their end cuts short is then reported to
    /// have met.
    /// </param>
    public PdfObjectParser(
        ReadOnlyMemory<byte> memory,
        long baseOffset = 0,
        IPdfObjectSource? source = null,
        PdfDiagnostics? diagnostics = null,
        IPdfStreamDataProvider? streamData = null,
        bool endsData = true,
        IPdfFileEdge? fileEdge = null,
        bool readsStreams = true,
        int maxDepth = DefaultMaxDepth,
        PdfLimitGuard? guard = null,
        bool guardEdge = false,
        bool endsAtPlacedHeader = false)
    {
        _maxDepth = maxDepth;
        _guard = guard;
        _memory = memory;
        _lexer = new PdfLexer(memory.Span);
        _baseOffset = baseOffset;
        _source = source;
        _diagnostics = diagnostics;
        _streamData = streamData;
        _fileEdge = fileEdge ?? streamData;
        _endsData = endsData;
        _guardEdge = guardEdge && !endsData;
        _endsAtPlacedHeader = endsAtPlacedHeader && endsData;
        _readsStreams = readsStreams;
    }

    /// <summary>
    /// Creates a parser over an object stream's decoded data, to read member <paramref name="objectNumber"/>. A byte of
    /// decoded data is no position in the file: what the parser meets is placed where the stream's data starts, and the
    /// member and the byte are given in the message.
    /// </summary>
    /// <param name="data">The object stream's decoded data.</param>
    /// <param name="streamNumber">The object stream's number.</param>
    /// <param name="dataStart">Where the object stream's data starts in the file.</param>
    /// <param name="objectNumber">The member being read.</param>
    /// <param name="source">Resolves what the member refers to.</param>
    /// <param name="diagnostics">Receives what parsing met.</param>
    /// <param name="endsData">
    /// Whether <paramref name="data"/> ends where the member must — at the next member's start, or at the end of the decoded
    /// data —, rather than where a guard cut it: only then is what its end cuts short the data's fault. A member's window is
    /// never grown, so one that does not end there ends at a guard's edge, which drops a token it parts.
    /// </param>
    /// <param name="endsAtNextMember">Whether <paramref name="data"/> ends at the next member's start, which its reports then name.</param>
    /// <param name="dataEdge">
    /// Says what the decoded data holds past <paramref name="data"/>'s end, where a window's edge leaves a token undecided:
    /// the data is in memory, so a member a window ends exactly with reads whole, as under a larger window.
    /// </param>
    /// <param name="maxDepth">How deeply containers may nest, <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>.</param>
    /// <param name="guard">The document's guards, which word the report of a container nested past it; null for the defaults.</param>
    public static PdfObjectParser ForObjectStreamMember(
        ReadOnlyMemory<byte> data,
        int streamNumber,
        long dataStart,
        int objectNumber,
        IPdfObjectSource source,
        PdfDiagnostics diagnostics,
        bool endsData = true,
        bool endsAtNextMember = false,
        IPdfFileEdge? dataEdge = null,
        int maxDepth = DefaultMaxDepth,
        PdfLimitGuard? guard = null)
    {
        var parser = new PdfObjectParser(
            data, 0, source, diagnostics, endsData: endsData, fileEdge: dataEdge, readsStreams: false, maxDepth: maxDepth, guard: guard, guardEdge: true);
        parser._member = new ObjectStreamMember(streamNumber, dataStart, objectNumber, diagnostics, endsAtNextMember);
        return parser;
    }

    /// <summary>
    /// Gets a value indicating whether the input ended where it may have cut an object short — a larger
    /// buffer could read differently. A caller that can offer one should; a caller whose buffer is the
    /// whole input keeps what was read.
    /// </summary>
    public readonly bool IsTruncated => _truncated;

    /// <summary>
    /// Gets a value indicating whether a container nested past <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>, or
    /// past what the thread's stack held, read as null: the value is one a guard cut.
    /// </summary>
    public readonly bool NestingCut => _nestingCut;

    /// <summary>Gets a value indicating whether the thread's stack, rather than the bound, cut a container.</summary>
    public readonly bool CutByStack => _cutByStack;

    /// <summary>
    /// Gets the message of the first container a nesting cut, for the reader to throw where the document asks and it keeps
    /// the parse; null while none was. It is worded alike whatever room the diagnostics have, an object stream member's
    /// placement included.
    /// </summary>
    public readonly string? NestingCutMessage => _nestingCutMessage;

    /// <summary>Gets where the report of the first container a nesting cut is placed.</summary>
    public readonly long NestingCutAt => _nestingCutAt;

    /// <summary>
    /// Gets where, in the buffer, the value of the last indirect object <see cref="TryReadIndirectObject"/> read ends, where
    /// the parse found it whole and only what it looks at after the value lay past the end of the buffer — the token after
    /// it, <c>endobj</c> or, after a dictionary, <c>stream</c>, or, after an integer alone, the generation and <c>R</c> that
    /// would make it a reference —; -1 where the end of the buffer cut the value, or cut nothing. A larger buffer, which
    /// <see cref="IsTruncated"/> asks for, reads that value alike, but says whether <c>endobj</c> follows it, whether a
    /// dictionary is a stream's and whether an integer is a reference's (#362).
    /// </summary>
    public readonly int WholeValueEnd => _wholeValueEnd;

    /// <summary>
    /// Gets a value indicating whether a parse that reads no stream stopped at a <c>stream</c> keyword after a dictionary,
    /// every container it had open ending there. An object stream member's parse does when the member is written as a
    /// stream, or holds one: a dictionary followed by <c>stream</c>, which an object stream cannot hold (ISO 32000-1 7.5.7),
    /// and what it read of the member is no value (#161).
    /// </summary>
    public readonly bool StoppedAtStream => _streamStop >= 0;

    /// <summary>
    /// Gets where the <c>stream</c> keyword a parse that reads no stream stopped at starts, in the buffer; -1 when it met
    /// none.
    /// </summary>
    public readonly int StreamStop => _streamStop;

    /// <summary>
    /// Gets how many containers were open around the dictionary whose <c>stream</c> keyword a parse that reads no stream
    /// stopped at; -1 when it met none.
    /// </summary>
    /// <remarks>
    /// At 0, the dictionary is the value the parse began with, which it gives whole: only the stream after it is unread, as
    /// a trailer's is (#171). Past 0, the dictionary stood inside that value — an element of an array, the value of a key —,
    /// and every container open around it ended at the keyword: a dictionary without the key whose value holds the stream,
    /// an array with the element that holds it as far as it was read, the stream's dictionary or the container around it;
    /// what follows either is unread.
    /// </remarks>
    public readonly int StreamStopDepth => _streamStopDepth;

    /// <summary>Gets where the header of the last indirect object <see cref="TryReadIndirectObject"/> read starts, in the buffer.</summary>
    public readonly int HeaderStart => _headerStart;

    /// <summary>
    /// Gets where the object number of the last indirect object <see cref="TryReadIndirectObject"/> read ends, in the
    /// buffer: past its last digit, the run of signs it may be written with read with it as one token, the first sign
    /// deciding — <c>++14 0 obj</c> is object 14, its number ending four bytes past its header's start (#327). A reading
    /// that starts at the token's first sign, at a <c>+</c> of a run a <c>+</c> starts, or at any of the number's digits,
    /// reads the same generation, dictionary and data, and ends the number at the same byte: where it ends tells the
    /// header, whatever byte of it the reading started at (#332). One that starts at a <c>-</c> past the first sign reads a
    /// negative number, no object's: from the <c>-</c> of <c>+-14</c>, -14.
    /// </summary>
    public readonly int HeaderNumberEnd => _headerNumberEnd;

    /// <summary>Gets where the <c>obj</c> keyword of the last indirect object <see cref="TryReadIndirectObject"/> read ends, in the buffer.</summary>
    public readonly int HeaderEnd => _headerEnd;

    /// <summary>
    /// Gets a value indicating whether the end of the buffer, which does not end the data, came before the value of the last
    /// indirect object <see cref="TryReadIndirectObject"/> read said what it is: no byte of the value lies within the buffer,
    /// past the header and the white space and comments after it, or its first is a <c>&lt;</c> the buffer's last byte, which
    /// a <c>&lt;</c> past it would make a dictionary's opening. Any other first byte starts what is no dictionary however it
    /// goes on: a number, a name, a string, an array, a keyword.
    /// </summary>
    public readonly bool ValueKindCut => _valueKindCut;

    /// <summary>Gets what followed the value of the last indirect object <see cref="TryReadIndirectObject"/> read.</summary>
    public readonly EndObjState EndObj => _endObj;

    /// <summary>
    /// Gets what the parser found of the last stream it read, when the file did not confirm its length; null when it
    /// did. An indirect object whose value is a stream ends with it, so this is that stream's.
    /// </summary>
    public readonly StreamLengthFault? LengthFault => _lengthFault;

    /// <summary>Gets or sets the position in the buffer.</summary>
    public int Position
    {
        readonly get => _lexer.Position;
        set => _lexer.Position = value;
    }

    /// <summary>Parses the object at the current position.</summary>
    public PdfObject ParseObject()
    {
        _headerAt = -1;
        _headerUndecided = false;
        _lookAheadCut = false;
        _parted = false;
        return ParseValue(_lexer.Read(), 0);
    }

    /// <summary>
    /// Determines whether an object header may still begin with <paramref name="number"/> and <paramref name="generation"/>,
    /// the first two tokens read from bytes <paramref name="length"/> long whose third reached their end: neither is a whole
    /// token no header begins with — a number that is no object number, a generation that is none.
    /// </summary>
    /// <remarks>
    /// A token the bytes' end reached may go on past it, and rules nothing out: <c>0000</c> may be the start of
    /// <c>00004</c>. The reader's check of the header each entry places decides alike, token by token, as it reads on past
    /// a window's edge.
    /// </remarks>
    private static bool MayBeginHeader(PdfToken number, PdfToken generation, int length)
    {
        if (number.Kind == PdfTokenKind.EndOfInput || number.End >= length)
        {
            return true;
        }

        if (number.Kind != PdfTokenKind.Integer || number.Integer is <= 0 or > PdfObjectId.MaxNumber)
        {
            return false;
        }

        return generation.Kind == PdfTokenKind.EndOfInput || generation.End >= length ||
            (generation.Kind == PdfTokenKind.Integer && generation.Integer is >= 0 and <= PdfObjectId.MaxGeneration);
    }

    /// <summary>
    /// Reads an indirect object definition — <c>N G obj … endobj</c> — at the current position.
    /// </summary>
    public bool TryReadIndirectObject(out PdfObjectId id, out PdfObject value)
    {
        id = default;
        value = PdfNull.Instance;
        _wholeValueEnd = -1;
        _valueKindCut = false;

        var start = _lexer.Position;
        var number = _lexer.Read();
        var generation = _lexer.Read();
        var keyword = _lexer.Read();

        // An obj the end of the buffer reaches is the keyword only where the file says it ends there: "5 0 objx" is no header,
        // which a larger window shows, and a header taken at one window and refused at another would make a cut depend on
        // the window it was read in (#452).
        if (number.Kind != PdfTokenKind.Integer ||
            generation.Kind != PdfTokenKind.Integer ||
            !IsWholeKeyword(keyword, "obj"u8) ||
            number.Integer is <= 0 or > PdfObjectId.MaxNumber ||
            generation.Integer is < 0 or > PdfObjectId.MaxGeneration)
        {
            // A header the end of the buffer reached — white space up to it, "5 0 o" — may be whole in a
            // larger one; one a whole token already rules out is no header however large the buffer, and no larger one
            // is asked for (#175).
            if ((keyword.Kind == PdfTokenKind.EndOfInput || keyword.End >= _memory.Length) &&
                MayBeginHeader(number, generation, _memory.Length))
            {
                _truncated = true;
            }

            _lexer.Position = start;
            return false;
        }

        id = new PdfObjectId((int)number.Integer, (int)generation.Integer);
        _objectNumber = id.Number;
        _headerStart = number.Start;

        _headerNumberEnd = number.End;
        _headerEnd = keyword.End;
        _headerAt = -1;
        _headerUndecided = false;
        _lookAheadCut = false;

        // An empty object, "2 0 obj endobj", reads its endobj as its value, and says so; that endobj is its own.
        var beforeValue = _lexer.Position;
        var first = _lexer.Read();
        var empty = first.IsKeyword("endobj"u8);
        _lexer.Position = beforeValue;
        _valueKindCut = !_endsData &&
            (first.Kind == PdfTokenKind.EndOfInput || (first.Start == _memory.Length - 1 && _memory.Span[first.Start] == (byte)'<'));

        _inObject = true;
        value = ParseObject();

        if (empty)
        {
            _endObj = EndObjState.Present;
            return true;
        }

        var afterValue = _lexer.Position;
        var next = _lexer.Read();

        // A header a window's edge left undecided ended the value, or a reference the edge cut after its generation: what
        // follows it is the edge's, not seen (#224, #230).
        var unseen = next.Kind == PdfTokenKind.EndOfInput || next.End >= _memory.Length || _headerUndecided || _lookAheadCut;

        // What follows a stream whose data runs past the buffer lies past it too: the file was asked at the stream's
        // end, and its answer stands where the buffer has none (#55).
        var endObj = IsEndObj(next);
        _endObj = endObj
            ? EndObjState.Present
            : _endObjUnknown ? EndObjState.Unknown
            : !unseen ? EndObjState.Absent
            : value is PdfStream && _endObjAfterStream is { } afterStream ? afterStream
            : EndObjState.Unseen;

        if (!endObj)
        {
            // A value followed by the end of the buffer, or by a token the end of the buffer may have cut,
            // may itself have been cut there: a string that lost its closing parenthesis, a dictionary whose
            // "stream" keyword lies beyond. Containers say so on their own; a lone value cannot, so the
            // caller is told to look further. A stream is exempt: its data is expected to run past the
            // buffer, and the reader serves it from the file.
            if (value is not PdfStream && unseen)
            {
                // Whole where the parse met no end before the token after the value, or where the value is an integer alone
                // whose token ends before it: the look-ahead that tells it from a reference met it.
                if (!_truncated || (value is PdfInteger && first.End < _memory.Length))
                {
                    _wholeValueEnd = afterValue;
                }

                _truncated = true;
            }

            _lexer.Position = afterValue;
        }

        return true;
    }

    private PdfObject ParseValue(PdfToken token, int depth)
    {
        // A value that reaches the end of the buffer may go on past it: "12" of "1234", a string without
        // its closing delimiter, the "<" of a "<<". An endobj the file says ends there does not: an empty object's. Nor,
        // at a guard's edge, does a closed string, or a token the data goes on with no regular byte after (#282).
        if (token.Kind != PdfTokenKind.EndOfInput && token.End >= _memory.Length && !IsEndObj(token) && !EndsAtGuardEdge(token))
        {
            _truncated = true;

            // What a guard's edge parted of a token — "/Flate" of "/FlateDecode", "1" of "15" or of "1.5", "(ab" of "(abc)",
            // the ">" of ">>" — is none the file wrote: it is dropped, as a value missing at the edge is (#279). An array or a
            // dictionary it opens is read as one left open there.
            if (_guardEdge && token.Kind is not (PdfTokenKind.ArrayStart or PdfTokenKind.DictionaryStart))
            {
                _parted = true;
                return PdfNull.Instance;
            }
        }

        switch (token.Kind)
        {
            case PdfTokenKind.EndOfInput:
                // Inside an array or a dictionary, the end of the data is the container's to report; here, no construct is
                // open, and the value is missing.
                _truncated = true;

                if (_endsData && !_cutReported)
                {
                    _cutReported = true;
                    Report(
                        PdfDiagnosticCode.SyntaxTruncatedObject,
                        $"{End} in the middle of an object.",
                        token.Start);
                }

                return PdfNull.Instance;

            case PdfTokenKind.Integer:
                return ParseIntegerOrReference(token, depth);

            // A token a window's edge cut is the guard's, or the next window's, to judge: nothing is reported of it.
            case PdfTokenKind.Real when !double.IsFinite(token.Real) && MayBeCut(token):
                return PdfNull.Instance;

            case PdfTokenKind.Real when !double.IsFinite(token.Real):
                // A real is a double. One past it reads as null, not as an infinity the file did not write: no valid
                // file writes one — ISO 32000-1's Annex C advises reals within 3.403 × 10^38 — and no non-finite real
                // reaches the document.
                // Hostile data can hold one at every token: the number is quoted only for a report that is kept.
                Report(
                    PdfDiagnosticCode.SyntaxNumberOutOfRange,
                    KeepsReports
                        ? $"The number {FileQuote.Keyword(_memory.Span[token.Start..token.End])} is beyond what a real can hold; it was read as null."
                        : "A number is beyond what a real can hold; it was read as null.",
                    token.Start);
                return PdfNull.Instance;

            case PdfTokenKind.Real:
                return new PdfReal(token.Real);

            case PdfTokenKind.Name:
                return ReadName(token);

            case PdfTokenKind.LiteralString:
                ReportIfUnterminated(token, "a literal string", depth);
                return new PdfString(PdfStringDecoder.DecodeLiteral(token.Text));

            case PdfTokenKind.HexString:
                ReportIfUnterminated(token, "a hexadecimal string", depth);
                return ReadHexString(token);

            case PdfTokenKind.ArrayStart:
                return ParseArray(depth, token.Start);

            case PdfTokenKind.DictionaryStart:
                return ParseDictionaryOrStream(depth, token.Start);

            case PdfTokenKind.Keyword when token.Text.SequenceEqual("true"u8):
                return PdfBoolean.True;

            case PdfTokenKind.Keyword when token.Text.SequenceEqual("false"u8):
                return PdfBoolean.False;

            case PdfTokenKind.Keyword when token.Text.SequenceEqual("null"u8):
                return PdfNull.Instance;

            default:
                if (!MayBeCut(token) || IsEndObj(token))
                {
                    Report(PdfDiagnosticCode.SyntaxUnexpectedToken, "A token was found where a value was expected.", token.Start);
                }

                return PdfNull.Instance;
        }
    }

    /// <summary>
    /// Parses an integer, or the reference it starts, inside <paramref name="depth"/> containers: inside one, the header of
    /// the next object it starts ends them (#230), and reads as null where <see cref="_headerAt"/> says.
    /// </summary>
    private PdfObject ParseIntegerOrReference(PdfToken token, int depth)
    {
        // "12 0 R" is only distinguishable from "12" by looking two tokens ahead. "0 0 R" is a reference too: object 0
        // heads the free list and is never in use (ISO 32000-1, 7.5.4), so it reads as null, as a reference to any
        // object the file lacks does (7.3.10), and keeps its place in its array or dictionary.
        var saved = _lexer.Position;
        var second = _lexer.Read();
        var third = second.Kind == PdfTokenKind.Integer ? _lexer.Read() : second;

        // An R a window's edge reaches is one only where the file says it ends there: "12 0 Rx" is no reference.
        var referenced = second.Kind == PdfTokenKind.Integer && IsWholeKeyword(third, "R"u8);

        if (referenced && token.Integer is >= 0 and <= PdfObjectId.MaxNumber && second.Integer is >= 0 and <= PdfObjectId.MaxGeneration)
        {
            return new PdfReference(new PdfObjectId((int)token.Integer, (int)second.Integer), _source);
        }

        // The next object's header where an element or a value should be: this object lost both its closing delimiter and
        // its endobj, and its containers end where the next object starts (#230). A value alone is no container.
        if (depth > 0 && IsHeader(token, second, third))
        {
            _headerAt = token.Start;
            _lexer.Position = saved;
            return PdfNull.Instance;
        }

        // Inside a container, a window's edge may have cut a keyword that obj starts with after two integers, "12 0 ob": no
        // reference, and maybe the next object's header, which a larger window shows. The containers end there, as at a
        // header, and the number is no value of the file's. "12 0" alone may be what the edge left of a reference: below.
        if (depth > 0 && third.Kind == PdfTokenKind.Keyword && HeaderUndecided(token, second, third))
        {
            _truncated = true;
            _headerAt = token.Start;
            _headerUndecided = true;
            _lexer.Position = saved;
            return PdfNull.Instance;
        }

        // The buffer ended before the look-ahead could tell: "12 0" may be all there is, or what a window's edge left of
        // "12 0 R" — or "12 0 R" what it left of "12 0 RG", which a larger window shows (#174). At a guard's edge, so may
        // "12 -", a sign the edge parts being the start of a generation written with it, "12 -0 R".
        var signParted = SignPartedAtGuardEdge(second);

        if (third.Kind == PdfTokenKind.EndOfInput || (second.Kind == PdfTokenKind.Integer && third.IsKeyword("R"u8) && !referenced) || signParted)
        {
            _truncated = true;
            _lookAheadCut = !_endsData;

            // At a guard's edge, the integer may be a reference's number, or its generation, which its own look-ahead meets
            // the edge after: either is dropped, as no value the file wrote, and a generation after the number with it (#262).
            if (_guardEdge)
            {
                _parted = true;
                _lexer.Position = second.Kind == PdfTokenKind.Integer || signParted ? second.End : saved;
                return PdfNull.Instance;
            }
        }

        _lexer.Position = saved;
        return PdfInteger.Create(token.Integer);
    }

    /// <summary>
    /// Determines whether <paramref name="token"/> is a run of signs a guard's edge parts — <c>-</c>, <c>+</c>, or several,
    /// which the lexer reads as one token —: the start of an integer the data goes on with past the edge (#422).
    /// </summary>
    private readonly bool SignPartedAtGuardEdge(PdfToken token) =>
        _guardEdge && token.Kind == PdfTokenKind.Keyword && token.End >= _memory.Length && !EndsAtGuardEdge(token) &&
        !_memory.Span[token.Start..token.End].ContainsAnyExcept((byte)'+', (byte)'-');

    /// <summary>Parses an array whose <c>[</c> starts at <paramref name="openedAt"/>, inside <paramref name="depth"/> containers.</summary>
    private PdfObject ParseArray(int depth, int openedAt)
    {
        if (depth >= _maxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            ReachNestingDepth("An array", depth, openedAt);
            SkipContainer(PdfTokenKind.ArrayEnd, openedAt, depth);
            return PdfNull.Instance;
        }

        var array = PdfArray.CreateReadOnly();

        while (true)
        {
            var token = _lexer.Read();

            switch (token.Kind)
            {
                case PdfTokenKind.ArrayEnd:
                    return array;

                case PdfTokenKind.EndOfInput:
                    _truncated = true;
                    array.IsCut = true;
                    ReportCut("an array", openedAt, depth);
                    return array;

                // A dictionary end inside an array means the file is confused; stopping here keeps the
                // damage local instead of swallowing the rest of the document into this array.
                case PdfTokenKind.DictionaryEnd:
                    array.IsCut = true;

                    if (!PastWindowEdge)
                    {
                        Report(PdfDiagnosticCode.SyntaxUnexpectedToken, "An array was closed by a dictionary end.", token.Start);
                    }

                    return array;

                // An endobj where an element should be ends the object, the array with it, as PDFBox and pdfium read it:
                // the array takes nothing past it. An object that lost its own endobj meets the next object's header
                // first, which ends it there (#230).
                case PdfTokenKind.Keyword when IsEndObj(token):
                    _lexer.Position = token.Start;
                    array.IsCut = true;
                    ReportCut("an array", openedAt, depth, atEndObj: true);
                    return array;

                default:
                    var element = ParseValue(token, depth + 1);

                    if (_headerAt >= 0)
                    {
                        array.IsCut = true;

                        // The next object's header ends the array: where an element should be, reported here; inside an
                        // array or a dictionary the element opened, reported there, and that element kept as it was read.
                        if (_headerAt == token.Start)
                        {
                            if (!_headerUndecided)
                            {
                                ReportCut("an array", openedAt, depth, atHeader: true);
                            }
                        }
                        else
                        {
                            array.AddEntry(element);
                        }

                        _lexer.Position = _headerAt;
                        return array;
                    }

                    // An element a guard's edge parted is none the file wrote: the array leaves it out.
                    if (_parted)
                    {
                        _parted = false;
                        break;
                    }

                    array.AddEntry(element);

                    if (StoppedAtStream)
                    {
                        return array;
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Parses a dictionary whose <c>&lt;&lt;</c> starts at <paramref name="openedAt"/>, inside <paramref name="depth"/>
    /// containers, and the stream it introduces if <c>stream</c> follows it.
    /// </summary>
    private PdfObject ParseDictionaryOrStream(int depth, int openedAt)
    {
        if (depth >= _maxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            ReachNestingDepth("A dictionary", depth, openedAt);
            SkipContainer(PdfTokenKind.DictionaryEnd, openedAt, depth);
            return PdfNull.Instance;
        }

        var dictionary = PdfDictionary.CreateReadOnly();
        var nullKeys = default(NullKeys);

        while (true)
        {
            var keyToken = _lexer.Read();

            if (keyToken.Kind is PdfTokenKind.DictionaryEnd)
            {
                break;
            }

            if (keyToken.Kind is PdfTokenKind.EndOfInput)
            {
                _truncated = true;
                dictionary.IsCut = true;
                ReportCut("a dictionary", openedAt, depth);
                return dictionary;
            }

            // An endobj where a key should be ends the object, the dictionary with it: the dictionary takes nothing past it.
            // An object that lost its own endobj meets the next object's header first, which ends it there (#230).
            if (IsEndObj(keyToken))
            {
                _lexer.Position = keyToken.Start;
                dictionary.IsCut = true;
                ReportCut("a dictionary", openedAt, depth, atEndObj: true);
                return dictionary;
            }

            if (keyToken.Kind != PdfTokenKind.Name)
            {
                if (StartsHeader(keyToken))
                {
                    _headerAt = keyToken.Start;
                    _lexer.Position = keyToken.Start;
                    dictionary.IsCut = true;
                    ReportCut("a dictionary", openedAt, depth, atHeader: true);
                    return dictionary;
                }

                // A string where a key should be is a string all the same, which the end of the data can leave open inside
                // the dictionary: it is the innermost construct then.
                if (keyToken.Kind is PdfTokenKind.LiteralString)
                {
                    ReportIfUnterminated(keyToken, "a literal string", depth + 1);
                }
                else if (keyToken.Kind is PdfTokenKind.HexString)
                {
                    ReportIfUnterminated(keyToken, "a hexadecimal string", depth + 1);
                }

                if (!MayBeCut(keyToken))
                {
                    Report(PdfDiagnosticCode.SyntaxUnexpectedToken, "A dictionary key was not a name.", keyToken.Start);
                }

                continue;
            }

            var key = ReadName(keyToken);
            var keyAtEdge = AtWindowEdge(keyToken);
            var valueToken = _lexer.Read();

            if (valueToken.Kind is PdfTokenKind.DictionaryEnd)
            {
                // A key with no value: the specification says an absent value is null, which removes what the key held.
                if (!PastWindowEdge)
                {
                    Report(PdfDiagnosticCode.SyntaxUnexpectedToken, "A dictionary key had no value.", valueToken.Start);
                }

                Give(dictionary, ref nullKeys, keyToken, key, PdfNull.Instance, keyAtEdge, valueCut: false);
                break;
            }

            if (valueToken.Kind is PdfTokenKind.EndOfInput)
            {
                _truncated = true;
                dictionary.IsCut = true;
                ReportCut("a dictionary", openedAt, depth, valueMissing: true);
                return dictionary;
            }

            if (IsEndObj(valueToken))
            {
                _lexer.Position = valueToken.Start;
                dictionary.IsCut = true;
                ReportCut("a dictionary", openedAt, depth, valueMissing: true, atEndObj: true);
                Give(dictionary, ref nullKeys, keyToken, key, PdfNull.Instance, keyAtEdge, valueCut: false);
                return dictionary;
            }

            var value = ParseValue(valueToken, depth + 1);

            if (StoppedAtStream)
            {
                return dictionary;
            }

            if (_headerAt >= 0)
            {
                dictionary.IsCut = true;

                // The next object's header ends the dictionary: where the value should be, the key given none and reported
                // here; inside an array or a dictionary the value opened, reported there, and that value kept.
                if (_headerAt == valueToken.Start && _headerUndecided)
                {
                    // One a window's edge left undecided is the edge's: the key keeps what it held, and nothing is said.
                    Give(dictionary, ref nullKeys, keyToken, key, PdfNull.Instance, keyAtEdge: true, valueCut: true);
                }
                else if (_headerAt == valueToken.Start)
                {
                    ReportCut("a dictionary", openedAt, depth, valueMissing: true, atHeader: true);
                    Give(dictionary, ref nullKeys, keyToken, key, PdfNull.Instance, keyAtEdge, valueCut: false);
                }
                else
                {
                    Give(dictionary, ref nullKeys, keyToken, key, value, keyAtEdge, valueCut: false);
                }

                _lexer.Position = _headerAt;
                return dictionary;
            }

            // A value the parse met a window's edge in may be what the edge made of it — a keyword cut short reads as null —:
            // it is kept as far as it was read, but removes nothing. One a guard's edge parted is dropped, null, and gives the
            // key nothing, as a value missing at the edge does (#279).
            _parted = false;
            Give(dictionary, ref nullKeys, keyToken, key, value, keyAtEdge, valueCut: PastWindowEdge);
        }

        var afterDictionary = _lexer.Position;
        var next = _lexer.Read();

        // A member's window that a guard ended may have left a stream keyword after the dictionary past it, or cut one — a
        // keyword it reaches that "stream" begins with, which a regular byte follows in the decoded data —: the member is cut
        // there, as an object written in the file whose window ends after its value is. What else follows is whole wherever
        // it lies, or cannot be a stream keyword however it goes on: "stream" the data goes on past with no regular byte is
        // the keyword, as under a larger window (#282), and "str" so followed is none (#421).
        if (_member is not null && !_endsData &&
            (next.Kind is PdfTokenKind.EndOfInput ||
             (next.Kind is PdfTokenKind.Keyword && next.End >= _memory.Length && "stream"u8.StartsWith(next.Text) &&
              !IsWholeKeyword(next, next.Text))))
        {
            _truncated = true;
            _lexer.Position = afterDictionary;
            return dictionary;
        }

        // Only a whole keyword introduces a stream, as only a whole endobj or R is taken: one a window's edge reaches is the
        // stream's where the file says it ends there, and is otherwise "streamX", or "streamline" cut short, which leaves the
        // dictionary alone, the token after it the caller's to read — what follows an object's value, or what the container
        // around the dictionary reads as what the edge left, unreported (#49) —, at a guard's edge as at any other (#294).
        if (IsWholeKeyword(next, "stream"u8))
        {
            // A parse that reads no stream stops here, the containers it had open with it: a member's stream is no value
            // (#161), and a trailer's is its dictionary alone, as it was read, its data and what its /Length names unread
            // (#171). How deep the stop is tells a stream after the value from one inside it, which cut it short.
            if (!_readsStreams)
            {
                _streamStop = next.Start;
                _streamStopDepth = depth;
                return dictionary;
            }

            return ReadStream(dictionary);
        }

        _lexer.Position = afterDictionary;
        return dictionary;
    }

    /// <summary>
    /// Reads a stream's data, whose <c>stream</c> keyword the lexer just read, and finds where it ends (#55, #174).
    /// </summary>
    /// <remarks>
    /// The declared length is confirmed by an <c>endstream</c> after it, white space and comments between, however many.
    /// Unconfirmed, or with no length to confirm, the data is searched for its first <c>endstream</c>, which ends it: in the
    /// bytes the parser holds, then in the file, up to the nearer of the first object header the bytes hold and the next
    /// object the index places, or to the end of the data. Where a guard hid the length, a header the data spells that
    /// stops the search leaves the data up to it to the guard. Stream data never counts toward the bytes the parser is given
    /// to read an object through: a window is never grown to find an <c>endstream</c>. With none before the stop, the
    /// object's <c>endobj</c> plays its part: it ends the data where it follows the declared length, or where it ends the
    /// object before the stop; without it, a declared length that ends before the stop is kept, and the data otherwise
    /// runs to the stop.
    /// </remarks>
    private PdfStream ReadStream(PdfDictionary dictionary)
    {
        var span = _memory.Span;
        var keywordEnd = _lexer.Position;

        _lexer.SkipStreamEndOfLine();

        var dataStart = _lexer.Position;
        _lengthFault = null;
        _keywordWhiteSpace = false;
        _endObjAfterStream = null;
        _endObjUnknown = false;

        // The end-of-line after "stream" is not data. A buffer that ends on the keyword, or on the carriage
        // return of a CR LF, cannot say where the data starts: the file says, as it says what follows the data, since the
        // data counts toward no window — not even one a guard ended there (#174) —; a parser the reader does not back
        // needs a larger buffer, as does a keyword a regular character goes on, which is no stream keyword and was left out
        // before the stream was read, unless the source's bytes changed between the two reads (#294). One that ends the data
        // says: the stream's data, which starts there, holds nothing.
        if (!_endsData && dataStart >= span.Length && (dataStart == keywordEnd || span[dataStart - 1] != (byte)'\n'))
        {
            var start = _streamData?.DataStart(_baseOffset + keywordEnd) ?? -1;

            if (start < 0)
            {
                _truncated = true;
            }
            else
            {
                dataStart = (int)(start - _baseOffset);
            }
        }

        var declared = ReadLength(dictionary);
        var length = declared.Form == StreamLengthForm.Integer ? (int)declared.Value.GetValueOrDefault() : -1;

        if (_truncated)
        {
            return Finish(dictionary, dataStart, Math.Max(length, 0), span.Length);
        }

        bool? confirmed;

        // Spaces or tabs between the keyword and its end of line, which ISO 32000-1 (7.3.8.1) does not allow, are no data
        // where the declared length, counted from past that end of line, is confirmed there, as qpdf reads them (#517): even
        // where it is confirmed from the keyword too, as data that ends in white space — a cross-reference stream's last
        // zero bytes — confirms it, the writer having written the white space before its end of line rather than started its
        // data with it, which no end of line would then have followed.
        if (length >= 0 && dataStart == keywordEnd &&
            PastKeywordWhiteSpace(span, keywordEnd) is var past and >= 0 &&
            ConfirmsLength(span, past, length) is var fromPast and not false)
        {
            confirmed = fromPast;
        }
        else
        {
            confirmed = ConfirmsLength(span, dataStart, length);
            past = -1;
        }

        if (confirmed == true && past >= 0)
        {
            _diagnostics?.RecordRepair(
                PdfDiagnosticCode.StreamKeywordWhiteSpace,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The stream keyword is followed by white space before its end of line; the data is taken from past the end of line, where the {CountText.Bytes(length)} the stream declares end before its endstream."),
                _baseOffset + keywordEnd);
            _keywordWhiteSpace = true;
            dataStart = past;
            confirmed = true;
        }

        if (confirmed is null)
        {
            // Undecided, the buffer a window the parser alone was given: a larger one says.
            _truncated = true;
            return Finish(dictionary, dataStart, length, span.Length);
        }

        if (confirmed == true)
        {
            // A confirmed length is taken without reading where the data ends, the one way data runs over the next object,
            // which no valid file's does: once the lengths so taken have kept as much of the file as they may, the data ends
            // at a place an index gives inside it, or reads empty (#280). Every declared length confirmed is weighed so, an
            // integer a cut object holds whole among them (#425).
            if (_streamData is { } provider)
            {
                var taken = provider.TakeUnread(_objectNumber, _baseOffset + dataStart, length, out var placed);

                if (taken != length)
                {
                    if (KeepOverlapped(declared, dataStart, taken, placed, length))
                    {
                        WarnLengthFault(PdfDiagnosticCode.StreamLengthInvalid, DescribeConfirmedOverlapped(declared, taken, placed), dataStart);
                    }

                    // The endstream that confirmed the length follows another object's data: where this one ends is unknown.
                    _endObjAfterStream = null;
                    _endObjUnknown = true;
                    return Unproven(Finish(dictionary, dataStart, taken, span.Length));
                }
            }

            return Finish(dictionary, dataStart, length, span.Length);
        }

        // A cross-reference stream whose /Length the chain could not read keeps a carriage return before the line feed as
        // data, which it may be — rows can end in 0x0D, and the length, once read, is checked against what was taken —,
        // and is not stopped by rows that spell an object header (#182, #220).
        var deferred = declared.Form == StreamLengthForm.Deferred;
        var declaredEnd = length < 0 ? -1 : _baseOffset + dataStart + length;
        var reused = false;
        var search = _streamData is not null
            ? _streamData.FindEndStream(_objectNumber, _baseOffset + dataStart, declaredEnd, span[Math.Min(dataStart, span.Length)..], deferred, out reused)
            : SearchBuffer(span, dataStart, declaredEnd, deferred);

        if (search is not { } settled)
        {
            _truncated = true;
            return Finish(dictionary, dataStart, Math.Max(length, 0), span.Length);
        }

        if (settled.Length is { } found)
        {
            // The endstream a search made for another object found — one body that many headers name — ends data this object
            // did not read the end of: its length is weighed as a confirmed one is (#280).
            if (reused && TakeSearched(declared, dataStart, found, out var cut, found: found))
            {
                return Unproven(Finish(dictionary, dataStart, cut, span.Length));
            }

            // A length read once the chain is, or one a guard left out of the index or cut, is not judged: nothing is said
            // of it, nor a message made for it.
            var hidden = declared.Form is StreamLengthForm.ObjectUnindexed or StreamLengthForm.ObjectCut;

            if (length != found && declared.Form != StreamLengthForm.Deferred && !hidden &&
                KeepLengthFault(Fault(declared, dataStart, found, EndStreamState.Found, found)))
            {
                WarnLengthFault(PdfDiagnosticCode.StreamLengthInvalid, DescribeRecovered(declared, found), dataStart);
            }

            // Where a guard cut the /Length or left it out of the index, an endstream the data spells, as a valid stream's may —
            // in a string, followed by endobj or not —, ends the search as the stream's own would: the length that tells them
            // apart is the guard's. One what follows proves its own — the next object the index places, a cross-reference
            // stream the chain read, the end of the file, a cross-reference section's keyword, after the object's endobj or
            // in its place — ends the data, the file's.
            // Any other's data is the guard's, cut by it, the object's endobj unjudged, and nothing is said of the file, as
            // at a header the data spells (#224): one past which the searches could read nothing more, too.
            if (hidden && _streamData is { } file &&
                (settled.EndObj is not (EndObjState.Absent or EndObjState.Present) ||
                    !file.IsOwnEndStream(_baseOffset + dataStart + found, settled.EndObj, settled.NextObject)))
            {
                _endObjUnknown = true;
                return Finish(dictionary, dataStart, found, span.Length, cutByGuard: true);
            }

            // Proven its own, the endstream ends data that is the file's; but white space before it, which the search left out
            // or took in, only the hidden length says is the data's or not: its end is the guard's to hide when decoded (#224).
            _endObjAfterStream = _streamData is null ? null : settled.EndObj;
            var endHidden = hidden && _streamData is { } proven && proven.EndsBesideWhiteSpace(_baseOffset + dataStart + found);
            return Finish(dictionary, dataStart, found, span.Length, endHidden: endHidden);
        }

        return Unproven(FinishWithoutEndStream(dictionary, declared, dataStart, length, settled, reused));

        static PdfStream Unproven(PdfStream stream)
        {
            stream.Data.EndUnproven = true;
            return stream;
        }
    }

    /// <summary>
    /// Ends the data of a stream whose search found no <c>endstream</c> before it stopped (#174) where
    /// <see cref="StreamEnds.EndWithoutEndStream"/> says, the stop the next object or the end of the data, and the data that
    /// no declared length fits ending where <see cref="StreamEndSearch.DataStop"/> says, which is the next object said and
    /// recorded whatever ends the data. What a search <paramref name="reused"/> from another object keeps is a length taken
    /// unread (#280).
    /// </summary>
    private PdfStream FinishWithoutEndStream(
        PdfDictionary dictionary, DeclaredLength declared, int dataStart, int length, StreamEndSearch search, bool reused)
    {
        var span = _memory.Span;
        var endOfData = _streamData is null ? span.Length : _streamData.SourceLength - _baseOffset;
        var stop = search.NextObject is { } next ? next - _baseOffset : endOfData;
        var dataStop = search.DataStop is { } row ? row - _baseOffset : endOfData;
        var upToStop = (int)Math.Min(dataStop - dataStart, int.MaxValue);
        var missing = search.DataStop is null ? EndStreamState.MissingBeforeEndOfFile : EndStreamState.MissingBeforeNextObject;
        var end = StreamEnds.EndWithoutEndStream(
            length < 0 ? -1 : dataStart + (long)length,
            stop,
            dataStop,
            search.ObjectEnd < 0 ? -1 : search.ObjectEnd - _baseOffset,
            search.EndObjAfterDeclared,
            search.DamagedEndStreamAfterDeclared,
            search.Searched,
            out var kind);
        var kept = (int)Math.Min(end - dataStart, int.MaxValue);

        if (!search.Searched)
        {
            // The document's searches read as much of the file as they may: what lies past the bytes held is not looked at,
            // and the length kept is taken without reading where the data ends, weighed as a confirmed one is (#280): once
            // the lengths so taken have kept as much of the file as they may, the data ends at a place an index gives inside
            // it, or reads empty, which is said whatever the length's form.
            var fits = kind == LostEndStreamEnd.Declared;
            var placed = -1L;
            var taken = _streamData is { } provider ? provider.TakeUnread(_objectNumber, _baseOffset + dataStart, kept, out placed) : kept;

            if (taken != kept)
            {
                if (KeepOverlapped(declared, dataStart, taken, placed))
                {
                    WarnLengthFault(PdfDiagnosticCode.StreamLengthInvalid, DescribeUnsearchedOverlapped(declared, fits, length, taken, placed), dataStart);
                }

                _endObjUnknown = true;
                return Finish(dictionary, dataStart, taken, span.Length);
            }

            // Where a /Length a guard cut or left out of the index would say how far the data runs, where it ends is the
            // guard's, as where an endstream found is not proven the stream's own: the data up to the stop is cut by it, the
            // object's endobj unjudged, and nothing is said of the file (#224).
            if (declared.Form is StreamLengthForm.ObjectCut or StreamLengthForm.ObjectUnindexed)
            {
                _endObjUnknown = true;
                return Finish(dictionary, dataStart, upToStop, span.Length, cutByGuard: true);
            }

            if (KeepLengthFault(Fault(declared, dataStart, kept, EndStreamState.NotSearched)))
            {
                WarnLengthFault(
                    PdfDiagnosticCode.StreamLengthInvalid,
                    fits
                        ? string.Create(
                            CultureInfo.InvariantCulture,
                            $"The stream declared {CountText.Bytes(length)}, and no endstream follows {(length == 1 ? "it" : "them")}; the declared length is kept without a search, the document's searches for endstream having read as much of the file as they may.")
                        : string.Create(
                            CultureInfo.InvariantCulture,
                            $"{Describe(declared)}, and no endstream follows its data in the bytes read with its object; the {CountText.Bytes(kept)} {(search.DataStop is null ? "to the end of the file" : "up to the next object")} {(kept == 1 ? "is" : "are")} taken as its data without a search, the document's searches for endstream having read as much of the file as they may."),
                    dataStart);
            }

            _endObjUnknown = true;
            return Finish(dictionary, dataStart, kept, span.Length);
        }

        // A search made for another object, whose data starts here too — one body that many headers name —, read where the
        // data ends for that object, not for this one: what the exit below keeps is weighed as a length taken unread (#280).
        if (reused && TakeSearched(declared, dataStart, kept, out var cut, stop: search.DataStop))
        {
            return Finish(dictionary, dataStart, cut, span.Length);
        }

        if (kind == LostEndStreamEnd.DeclaredBeforeEndObj)
        {
            if (KeepLengthFault(Fault(declared, dataStart, length, EndStreamState.MissingBeforeEndObj)))
            {
                WarnLengthFault(
                    PdfDiagnosticCode.StreamTruncated,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The stream has no endstream: its object's endobj follows the {CountText.Bytes(length)} it declared, which {(length == 1 ? "is" : "are")} taken as its data."),
                    dataStart);
            }

            _endObjAfterStream = EndObjState.Present;
            return Finish(dictionary, dataStart, length, span.Length);
        }

        if (kind == LostEndStreamEnd.EndObj)
        {
            if (KeepLengthFault(Fault(declared, dataStart, kept, EndStreamState.MissingBeforeEndObj, nextObject: search.DataStop)))
            {
                WarnLengthFault(
                    PdfDiagnosticCode.StreamTruncated,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{Describe(declared)}, and no endstream follows its data {Where(search.DataStop)}: its object's endobj ends it, after {CountText.Bytes(kept)}."),
                    dataStart);
            }

            _endObjAfterStream = EndObjState.Present;
            return Finish(dictionary, dataStart, kept, span.Length);
        }

        if (kind == LostEndStreamEnd.Declared)
        {
            if (KeepLengthFault(Fault(declared, dataStart, length, missing, nextObject: search.DataStop)))
            {
                WarnLengthFault(
                    PdfDiagnosticCode.StreamLengthInvalid,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The stream declared {CountText.Bytes(length)}, and no endstream follows {(length == 1 ? "it" : "them")} {Where(search.DataStop)}; the declared length is kept."),
                    dataStart);
            }

            // Where the object ends is unknown, and its endobj is not judged.
            _endObjUnknown = true;
            return Finish(dictionary, dataStart, length, span.Length);
        }

        // A /Length a guard cut or left out of the index hides where the data ends, which a header the data spells stops the
        // search at, as a valid stream's may — an embedded file's does —, no endobj of the object's own before it: the data
        // up to it is the guard's, cut by it, the object's endobj unjudged, and nothing is said of the file (#224).
        if (declared.Form is StreamLengthForm.ObjectCut or StreamLengthForm.ObjectUnindexed && search.HeaderStopped)
        {
            _endObjUnknown = true;
            return Finish(dictionary, dataStart, upToStop, span.Length, cutByGuard: true);
        }

        // The data runs to the next object, which no declared length passes, or to the end of the file: past white space at
        // the row that places it, to the row, as where none lies. The object lacks its endobj, unless what is taken as its
        // data holds one, which may be the object's own: where it ends is then unknown.
        if (KeepLengthFault(Fault(declared, dataStart, upToStop, missing, nextObject: search.DataStop)))
        {
            WarnLengthFault(
                search.DataStop is null ? PdfDiagnosticCode.StreamTruncated : PdfDiagnosticCode.StreamLengthInvalid,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Describe(declared)}, and no endstream follows its data {Where(search.DataStop)}; the {CountText.Bytes(upToStop)} {(search.DataStop is null ? "to the end of the file" : "up to that object")} {(upToStop == 1 ? "is" : "are")} taken as its data."),
                dataStart);
        }

        _endObjUnknown = search.EndObjSeen;
        _endObjAfterStream = search.EndObjSeen ? EndObjState.Unknown : EndObjState.Absent;
        return Finish(dictionary, dataStart, upToStop, span.Length);
    }

    /// <summary>Says where a search for <c>endstream</c> stopped: at <paramref name="nextObject"/>, or at the end of the file.</summary>
    private static string Where(long? nextObject) => nextObject is { } at
        ? string.Create(CultureInfo.InvariantCulture, $"before the next object, at {at}")
        : "before the end of the file";

    /// <summary>
    /// Weighs what a search made for another object keeps of the data of the stream being read, <paramref name="kept"/>
    /// bytes — up to the <c>endstream</c> it found, <paramref name="found"/> bytes in, or, where that is null, as no
    /// <c>endstream</c> before <paramref name="stop"/> leaves it — as a length taken without reading where the data ends
    /// (<see cref="IPdfStreamDataProvider.TakeUnread"/>): once the lengths so taken have kept as much of the file as they
    /// may, the data ends at a place an index gives inside it, or reads empty, which is said, the object's <c>endobj</c>
    /// then unjudged. True then, <paramref name="taken"/> bytes kept; false where the data keeps all it would.
    /// </summary>
    private bool TakeSearched(DeclaredLength declared, int dataStart, int kept, out int taken, int? found = null, long? stop = null)
    {
        // Only the reader's searches are reused, and only through the provider that keeps them.
        taken = _streamData!.TakeUnread(_objectNumber, _baseOffset + dataStart, kept, out var placed);

        if (taken == kept)
        {
            return false;
        }

        if (KeepOverlapped(declared, dataStart, taken, placed, found))
        {
            WarnLengthFault(PdfDiagnosticCode.StreamLengthInvalid, DescribeSearchedOverlapped(declared, found, stop, taken, placed), dataStart);
        }

        _endObjAfterStream = null;
        _endObjUnknown = true;
        return true;
    }

    /// <summary>
    /// Gives where the data of a stream would start past spaces and tabs that follow its <c>stream</c> keyword, which ends at
    /// <paramref name="keywordEnd"/>, then an end of line; -1 where no such run and end of line follow it within the buffer,
    /// which then cannot say.
    /// </summary>
    private readonly int PastKeywordWhiteSpace(ReadOnlySpan<byte> span, int keywordEnd)
    {
        var at = keywordEnd;

        while (at < span.Length && span[at] is (byte)' ' or (byte)'\t')
        {
            at++;
        }

        if (at == keywordEnd || at >= span.Length)
        {
            return -1;
        }

        if (span[at] == (byte)'\n')
        {
            return at + 1;
        }

        if (span[at] != (byte)'\r')
        {
            return -1;
        }

        // A carriage return the buffer ends on may be the first byte of CR LF: only the end of the data says it is not.
        at++;

        if (at < span.Length)
        {
            return span[at] == (byte)'\n' ? at + 1 : at;
        }

        return _endsData ? at : -1;
    }

    /// <summary>
    /// Determines whether the declared length is confirmed by an <c>endstream</c> after it, white space and comments
    /// between, however many: in the buffer, or, where the buffer cannot say, in the file, which the provider reads on as
    /// far as they run (#174). Null when neither can say: the buffer is a window given to the parser alone.
    /// </summary>
    private bool? ConfirmsLength(ReadOnlySpan<byte> span, int dataStart, int length)
    {
        if (length < 0)
        {
            return false;
        }

        var dataEnd = dataStart + (long)length;

        if (dataEnd <= span.Length)
        {
            var end = StreamEnds.ReadEnd(span[(int)dataEnd..], reachesEndOfFile: _endsData);

            if (end.Kind != StreamEndKind.Undecided)
            {
                // What follows an endstream the buffer holds, when the buffer ends before it shows, is read on in the file,
                // as it is past the buffer: where the window ends decides nothing of the object's endobj (#174).
                if (end is { Kind: StreamEndKind.EndStream, EndObj: EndObjState.Unseen } && _streamData is not null)
                {
                    _endObjAfterStream = _streamData.CheckEndStream(_baseOffset + dataEnd);
                }

                return end.Kind == StreamEndKind.EndStream;
            }
        }
        else if (_endsData)
        {
            return false;
        }

        if (_streamData is null)
        {
            return null;
        }

        if (_baseOffset + dataEnd > _streamData.SourceLength)
        {
            return false;
        }

        _endObjAfterStream = _streamData.CheckEndStream(_baseOffset + dataEnd);
        return _endObjAfterStream is not null;
    }

    /// <summary>
    /// Searches the buffer of a parser the reader does not back for the first <c>endstream</c> after the start of the data,
    /// up to the first object header it holds, as the reader searches the file, and says what the object's <c>endobj</c>
    /// does when it finds none; null when the buffer holds neither, and is a window a larger one may show more of.
    /// </summary>
    private readonly StreamEndSearch? SearchBuffer(ReadOnlySpan<byte> span, int dataStart, long declaredEnd, bool deferred)
    {
        Span<byte> carried = stackalloc byte[HeaderText.CarriedLength];
        Span<long> carriedAt = stackalloc long[HeaderText.CarriedLength];
        var start = _baseOffset + dataStart;
        var text = new HeaderText(carried, carriedAt, start);
        var pending = default(PendingEndStream);
        text.Read(span[dataStart..], start);

        // A keyword in a comment that what follows its line is still to decide leaves the buffer undecided, as a header the
        // end of the buffer cuts does: a larger window says (#261).
        var dataEnd = StreamEnds.SearchStretch(text, endsRange: _endsData, deferred, ref pending, out var header);

        if (dataEnd >= 0)
        {
            return new StreamEndSearch(EndObjState.Unseen, (int)(dataEnd - start));
        }

        if (header < 0 && !_endsData)
        {
            return null;
        }

        var stop = header < 0 ? span.Length : (int)(header - _baseOffset);
        var stretch = span[dataStart..stop];
        var tail = new EndObjTail(start);
        tail.Read(stretch, start, _baseOffset + stop);
        var objectEnd = tail.DataEnd(_baseOffset + stop);

        // The end of line before the object's endobj lies before the stop: the bytes held hold it.
        return new StreamEndSearch(EndObjState.Unknown, NextObject: header < 0 ? null : header)
        {
            HeaderStopped = header >= 0,
            EndObjSeen = tail.Seen,
            EndObjAfterDeclared = declaredEnd >= start && declaredEnd - _baseOffset <= stop &&
                StreamEnds.IsEndObjAt(span[..stop], (int)(declaredEnd - _baseOffset), reachesEndOfFile: true) == true,
            DamagedEndStreamAfterDeclared = declaredEnd >= start && objectEnd - declaredEnd is >= 1 and < StreamEnds.DamagedEndStreamRead &&
                StreamEnds.IsDamagedEndStream(span[(int)(declaredEnd - _baseOffset)..(int)(objectEnd + 1 - _baseOffset)]),
            ObjectEnd = objectEnd,
        };
    }

    /// <summary>
    /// Reads a stream's <c>/Length</c>: the integer it gives, and, when it gives none the parser can take as a length,
    /// how it was written — so that a report says what the file did rather than a length it never declared (#120).
    /// </summary>
    private readonly DeclaredLength ReadLength(PdfDictionary dictionary)
    {
        var written = dictionary.GetRaw(PdfName.Length);

        if (written is null)
        {
            return new DeclaredLength(StreamLengthForm.Absent);
        }

        var value = written;
        PdfObjectId? reference = null;

        if (written is PdfReference named)
        {
            reference = named.Id;
            ObjectPresence presence;

            if (_streamData is not null)
            {
                // Resolved through as many references as any, the one the /Length gives counted, and none past them (#173).
                var first = _streamData.ResolveLength(named, out presence);
                value = first is PdfReference next ? next.ResolveThrough(PdfReference.MaxChainLength - 1, named) : first;
            }
            else
            {
                // Parsed alone, a reference that resolves to nothing could not be read: whether the file holds the
                // object, only the reader can say.
                value = named.Resolve();
                presence = value is PdfNull ? ObjectPresence.Unproduced : ObjectPresence.Defined;
            }

            // What the cut left of the object the guard cut — the one a chain of references from the /Length leads to (#224)
            // — is the guard's where it is null, or an array or a dictionary the cut may have left open. A value it still
            // holds otherwise is whole, the cut dropping a token it parts or an integer a reference may start (#262, #279):
            // the file's, judged as the declared length as a length read whole is (#425).
            if (presence == ObjectPresence.Cut && value is PdfNull or PdfArray or PdfDictionary)
            {
                return new DeclaredLength(StreamLengthForm.ObjectCut, Reference: named.Target());
            }

            // The object a guard left out of the index, as the one it cut, is the one the chain of references leads to.
            if (presence == ObjectPresence.Unindexed)
            {
                return new DeclaredLength(StreamLengthForm.ObjectUnindexed, Reference: named.Target());
            }

            // A reference missing for the generation it names, at the end of a chain, is the one named (#185). A whole value an
            // object a guard cut holds is judged below, as one read whole is.
            if (presence is not ObjectPresence.Defined and not ObjectPresence.Cut)
            {
                return new DeclaredLength(
                    presence switch
                    {
                        ObjectPresence.Missing => StreamLengthForm.ObjectMissing,
                        ObjectPresence.Deferred => StreamLengthForm.Deferred,
                        _ => StreamLengthForm.ObjectUnreadable,
                    },
                    Reference: presence == ObjectPresence.Missing ? named.Target() : reference);
            }
        }

        // A chain that reaches no value reads as null: the length says so, as the resolution reports the chain (#173).
        if (value is PdfNull && written is PdfReference chained && chained.ReachesNoValue())
        {
            return new DeclaredLength(StreamLengthForm.ObjectChainCut, Reference: reference);
        }

        if (value.AsInteger() is not { } integer)
        {
            return new DeclaredLength(
                StreamLengthForm.NotAnInteger,
                Reference: reference,
                Kind: KindOf(value),
                Written: value is PdfReal or PdfName or PdfBoolean ? value : null);
        }

        return new DeclaredLength(
            integer is >= 0 and <= int.MaxValue ? StreamLengthForm.Integer : StreamLengthForm.OutOfRange, integer, reference);
    }

    /// <summary>
    /// Says what kind of value <paramref name="value"/> is, in words that quote nothing of the file: <c>an integer</c>,
    /// <c>a real number</c>, <c>a dictionary</c>; <c>null</c> for null, or for a value that resolves to none.
    /// </summary>
    internal static string KindOf(PdfObject? value) => value switch
    {
        PdfInteger => "an integer",
        PdfReal => "a real number",
        PdfName => "a name",
        PdfBoolean => "a boolean",
        PdfString => "a string",
        PdfArray => "an array",
        PdfStream => "a stream",
        PdfDictionary => "a dictionary",
        PdfNull or PdfReference or null => "null",
    };

    /// <summary>Says what was wrong with a stream's <c>/Length</c>, its <c>endstream</c> found after <paramref name="recovered"/> bytes.</summary>
    private static string DescribeRecovered(DeclaredLength declared, int recovered) => declared.Form == StreamLengthForm.Integer
        ? string.Create(CultureInfo.InvariantCulture, $"The stream declared {CountText.Bytes(declared.Value.GetValueOrDefault())} but ended after {recovered}.")
        : string.Create(CultureInfo.InvariantCulture, $"{Describe(declared)}; its data ends after {CountText.Bytes(recovered)}.");

    /// <summary>
    /// Says what was wrong with a stream's declared <c>/Length</c>, which an <c>endstream</c> confirmed, once the lengths taken
    /// without reading where the data ends had kept as much of the file as they may (<see cref="KeepOverlapped"/>).
    /// </summary>
    private static string DescribeConfirmedOverlapped(DeclaredLength declared, int taken, long placed) =>
        string.Create(CultureInfo.InvariantCulture, $"{Describe(declared)}, which an endstream follows, but {DescribeOverlapped("the data", "the stream's data", taken, placed)}");

    /// <summary>
    /// Says what was wrong with a stream's <c>/Length</c>, which no <c>endstream</c> follows in the bytes read with its object,
    /// the document's searches having read as much of the file as they may: the declared length, <paramref name="length"/>
    /// bytes, where it <paramref name="fits"/> before the next object or the end of the file, or the data up to it otherwise,
    /// was taken without a search, once the lengths taken without reading where the data ends had kept as much of the file
    /// as they may (<see cref="KeepOverlapped"/>).
    /// </summary>
    private static string DescribeUnsearchedOverlapped(DeclaredLength declared, bool fits, int length, int taken, long placed) =>
        fits
            ? string.Create(CultureInfo.InvariantCulture, $"The stream declared {CountText.Bytes(length)}, which no endstream follows, the document's searches for endstream having read as much of the file as they may; {DescribeOverlapped("the data", "its data", taken, placed, " without a search")}")
            : string.Create(CultureInfo.InvariantCulture, $"{Describe(declared)}, and no endstream follows its data in the bytes read with its object, the document's searches for endstream having read as much of the file as they may; {DescribeOverlapped("the data", "its data", taken, placed, " without a search")}");

    /// <summary>
    /// Says what was wrong with a stream's <c>/Length</c>, which a search made for another object whose data starts at the
    /// same place answered for: an <c>endstream</c> ends the data after <paramref name="found"/> bytes, or, where that is
    /// null, none follows the data before <paramref name="stop"/>; but once the lengths taken without reading where the data
    /// ends had kept as much of the file as they may, the data was kept short of it (<see cref="KeepOverlapped"/>).
    /// </summary>
    private static string DescribeSearchedOverlapped(DeclaredLength declared, int? found, long? stop, int taken, long placed) =>
        found is { } recovered
            ? string.Create(CultureInfo.InvariantCulture, $"{Describe(declared)}; an endstream ends its data after {CountText.Bytes(recovered)}, but {DescribeOverlapped("them", "the stream's data", taken, placed)}")
            : $"{Describe(declared)}, and no endstream follows its data {Where(stop)}, but {DescribeOverlapped("the data", "the stream's data", taken, placed)}";

    /// <summary>
    /// Says where the data ends, <paramref name="taken"/> bytes kept, once the lengths taken without reading where the data
    /// ends had kept as much of the file as they may: at <paramref name="placed"/>, a place an index gives an object at inside
    /// <paramref name="inside"/>, or nowhere, -1, the data reading empty.
    /// </summary>
    private static string DescribeOverlapped(string inside, string data, int taken, long placed, string how = "") => placed < 0
        ? $"{data} reads empty{how}, the streams that overlap having kept as much of the file as they may."
        : string.Create(CultureInfo.InvariantCulture, $"the index places an object inside {inside}, at {placed}, and the {CountText.Bytes(taken)} up to it {(taken == 1 ? "is" : "are")} taken as {data}{how}, the streams that overlap having kept as much of the file as they may.");

    /// <summary>
    /// Keeps what was found of the stream being read, whose length was taken without reading where the data ends — one an
    /// <c>endstream</c> confirmed or a search made for another object found, <paramref name="found"/> bytes, or, where that
    /// is null, one taken without a search or what such a search would keep of data no <c>endstream</c> follows —, its data
    /// kept short of it, <paramref name="taken"/> bytes: ended at <paramref name="placed"/>, a place an index gives an object
    /// at, or read empty where that is -1. Says whether to report it (<see cref="KeepLengthFault"/>): the caller says how.
    /// </summary>
    private bool KeepOverlapped(DeclaredLength declared, int dataStart, int taken, long placed, int? found = null) => KeepLengthFault(
        Fault(declared, dataStart, taken, placed < 0 ? EndStreamState.ReadEmpty : EndStreamState.PastPlacedObject, found, placed < 0 ? null : placed));

    /// <summary>
    /// Says how a stream's <c>/Length</c> was written, as a report starts: the length it declared, or why it gives none.
    /// </summary>
    private static string Describe(DeclaredLength declared)
    {
        if (declared.Form == StreamLengthForm.Integer)
        {
            return "The stream declared " + CountText.Bytes(declared.Value.GetValueOrDefault());
        }

        if (declared.Form == StreamLengthForm.Absent)
        {
            return "The stream has no /Length";
        }

        var written = declared.Reference is not { } reference
            ? "is " + Value(declared)
            : declared.Form switch
            {
                StreamLengthForm.ObjectMissing => Names(reference, "which the file lacks"),
                StreamLengthForm.ObjectUnreadable => Names(reference, "which could not be read"),
                StreamLengthForm.ObjectChainCut => Names(reference, PdfFileReader.ChainReachesNoValue),
                StreamLengthForm.ObjectCut => Names(reference, "which one of the reader's limits cut"),
                StreamLengthForm.ObjectUnindexed => Names(reference, "which one of the reader's limits left out of the index"),
                _ => Names(reference, "which holds " + Value(declared)),
            };

        return "The stream's /Length " + written;

        static string Names(PdfObjectId reference, string what) =>
            string.Create(CultureInfo.InvariantCulture, $"names object {reference.Number} {reference.Generation}, {what}");

        static string Value(DeclaredLength declared) => declared.Form == StreamLengthForm.NotAnInteger
            ? $"{Holds(declared)}, not a non-negative integer"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{declared.Value}, {(declared.Value < 0 ? "a length no stream can have" : "more than the reader can take as a length")}");

        // A string's or a container's content is not quoted: what it is is enough to say why it is no length.
        static string Holds(DeclaredLength declared) => declared.Written switch
        {
            PdfName name => declared.Kind + ", " + FileQuote.Name(name),
            PdfBoolean boolean => declared.Kind + (boolean.Value ? ", true" : ", false"),
            { } real => declared.Kind + ", " + real,
            _ => declared.Kind!,
        };
    }

    /// <summary>Describes what was found of the stream being read, whose data starts at <paramref name="dataStart"/>.</summary>
    private readonly StreamLengthFault Fault(
        DeclaredLength declared, int dataStart, int taken, EndStreamState endStream, int? found = null, long? nextObject = null) => new()
        {
            Form = declared.Form,
            Reference = declared.Reference,
            Declared = declared.Value,
            Kind = declared.Kind,
            Value = declared.Written,
            Taken = taken,
            Found = found,
            EndStream = endStream,
            NextObject = nextObject,
            DataStart = _baseOffset + dataStart,
        };

    /// <summary>
    /// Keeps what was found of the stream being read, and says whether to report it: unless a reading of the same stream the
    /// reader kept already has — a stream parsed again, after the cache let it go or the index was rebuilt, is reported
    /// once —, or no diagnostics are kept. Data kept short of a length taken unread is weighed against the readings that
    /// kept it short alone (<see cref="IPdfStreamDataProvider.IsLengthFaultReported"/>): a stream reported for another
    /// fault, and read short once parsed again, says so once. The message is made only then.
    /// </summary>
    private bool KeepLengthFault(StreamLengthFault fault)
    {
        // A /Length read once the cross-reference chain is: whether the data ends where it should is known then (#182). One a
        // guard left out of the index, or cut, is unknown, and the guard's report says why; a missing endstream is still the
        // file's (#224), and the only fault reported of it, where no header the data spells, nor an endstream its endobj
        // does not follow, stops the search.
        if (fault.Form == StreamLengthForm.Deferred)
        {
            return false;
        }

        _lengthFault = fault;
        return _diagnostics is not null && _streamData?.IsLengthFaultReported(fault.DataStart, fault.KeptShort) != true;
    }

    /// <summary>Reports what was found of the stream being read, whose data starts at <paramref name="dataStart"/>.</summary>
    private readonly void WarnLengthFault(PdfDiagnosticCode code, string message, int dataStart) =>
        _diagnostics!.RecordWarning(code, message, _baseOffset + dataStart);

    private PdfStream Finish(
        PdfDictionary dictionary, int dataStart, int length, int bufferLength, bool cutByGuard = false, bool endHidden = false)
    {
        length = Math.Max(length, 0);

        var data = _streamData is not null
            ? _streamData.Create(_baseOffset + dataStart, length, cutByGuard, endHidden, _keywordWhiteSpace)
            : PdfStreamData.FromMemory(_memory.Slice(dataStart, Math.Min(length, bufferLength - dataStart)));

        var afterData = (int)Math.Min((long)dataStart + length, bufferLength);
        _lexer.Position = afterData;

        var afterStream = _lexer.Position;
        if (!_lexer.Read().IsKeyword(EndStreamKeyword))
        {
            _lexer.Position = afterStream;
        }

        return new PdfStream(dictionary, data);
    }

    /// <summary>
    /// Consumes a container whose contents are being discarded, keeping nesting balanced: the one that opens at
    /// <paramref name="openedAt"/>, inside <paramref name="enclosing"/> containers.
    /// </summary>
    private void SkipContainer(PdfTokenKind endKind, int openedAt, int enclosing)
    {
        var depth = 1;

        while (depth > 0)
        {
            var token = _lexer.Read();

            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    _truncated = true;
                    ReportCut(endKind == PdfTokenKind.ArrayEnd ? "an array" : "a dictionary", openedAt, enclosing);
                    return;

                case PdfTokenKind.Keyword when IsEndObj(token):
                    _lexer.Position = token.Start;
                    ReportCut(endKind == PdfTokenKind.ArrayEnd ? "an array" : "a dictionary", openedAt, enclosing, atEndObj: true);
                    return;

                case PdfTokenKind.Integer when StartsHeader(token):
                    _headerAt = token.Start;
                    _lexer.Position = token.Start;
                    ReportCut(endKind == PdfTokenKind.ArrayEnd ? "an array" : "a dictionary", openedAt, enclosing, atHeader: true);
                    return;

                case PdfTokenKind.ArrayStart when endKind == PdfTokenKind.ArrayEnd:
                case PdfTokenKind.DictionaryStart when endKind == PdfTokenKind.DictionaryEnd:
                    depth++;
                    break;

                default:
                    if (token.Kind == endKind)
                    {
                        depth--;
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Gives <paramref name="dictionary"/> the value read for <paramref name="key"/>, and reports a key given again.
    /// </summary>
    /// <remarks>
    /// The specification says an entry whose value is null is the same as no entry at all, so the parser does not create
    /// one: every later stage is spared a null it would have to ignore. A key given again keeps its last value, as qpdf,
    /// pdf.js, PDFBox, MuPDF and pdfium read it, a null given last removing it (#172) — but for a null a window's edge
    /// made, which is no value of the file's. The repeat lies at the key, and is reported unless the edge reaches the key.
    /// </remarks>
    /// <param name="dictionary">The dictionary being read.</param>
    /// <param name="nullKeys">The keys it gave null so far.</param>
    /// <param name="keyToken">The key, as the file wrote it.</param>
    /// <param name="key">The key, as it reads.</param>
    /// <param name="value">The value read for it, null when it has none.</param>
    /// <param name="keyAtEdge">Whether the key reaches a window's edge, or comes after the parse met one.</param>
    /// <param name="valueCut">Whether the parse met a window's edge reading the value.</param>
    private readonly void Give(
        PdfDictionary dictionary, ref NullKeys nullKeys, PdfToken keyToken, PdfName key, PdfObject value, bool keyAtEdge, bool valueCut)
    {
        var isNull = ReferenceEquals(value, PdfNull.Instance);
        bool repeated;
        RepeatOutcome outcome;

        if (isNull && valueCut)
        {
            repeated = dictionary.ContainsKey(key) || nullKeys.Contains(key);
            outcome = RepeatOutcome.EarlierKept;
        }
        else if (isNull)
        {
            repeated = dictionary.RemoveEntry(key) | nullKeys.Add(key);
            outcome = RepeatOutcome.LeftOut;
        }
        else if (dictionary.TryAdd(key, value))
        {
            repeated = nullKeys.Remove(key);
            outcome = RepeatOutcome.LastKept;
        }
        else
        {
            dictionary.SetEntry(key, value);
            repeated = true;
            outcome = RepeatOutcome.LastKept;
        }

        if (repeated && !keyAtEdge)
        {
            ReportRepeatedKey(keyToken, key, outcome);
        }
    }

    /// <summary>Reports a key the dictionary gives again, at <paramref name="token"/>.</summary>
    /// <param name="token">The key given again, as the file wrote it.</param>
    /// <param name="key">The key as it reads.</param>
    /// <param name="outcome">What became of the key.</param>
    private readonly void ReportRepeatedKey(PdfToken token, PdfName key, RepeatOutcome outcome)
    {
        if (!KeepsReports)
        {
            Report(PdfDiagnosticCode.SyntaxKeyRepeated, "A dictionary gives a key more than once.", token.Start);
            return;
        }

        // A #xx escape makes the key shorter than the token that writes it; a number sign that is no escape does not.
        var written = token.Text.Length != key.Value.Length ? ", written here with #xx escapes" : string.Empty;
        var kept = outcome switch
        {
            RepeatOutcome.LeftOut => "given null last, the key is left out",
            RepeatOutcome.EarlierKept => "its last value runs past what was read, and the value given before is kept",
            _ => "the last value given is kept",
        };

        Report(PdfDiagnosticCode.SyntaxKeyRepeated, $"The dictionary gives the key {FileQuote.Name(key)} more than once{written}; {kept}.", token.Start);
    }

    /// <summary>Reads a name token, and reports a number sign in it that two hexadecimal digits do not follow.</summary>
    private readonly PdfName ReadName(PdfToken token)
    {
        var name = PdfName.Get(PdfStringDecoder.DecodeName(token.Text, out var badEscape));

        if (badEscape >= 0 && !MayBeCut(token))
        {
            Report(
                PdfDiagnosticCode.SyntaxNameEscapeInvalid,
                KeepsReports
                    ? $"A name holds a number sign that two hexadecimal digits do not follow, kept as the byte it is: the name reads as {FileQuote.Name(name)}."
                    : "A name holds a number sign that two hexadecimal digits do not follow, kept as the byte it is.",
                token.Start + 1 + badEscape);
        }

        return name;
    }

    /// <summary>Reads a hexadecimal string token, and reports the bytes in it that are neither hexadecimal digits nor white space.</summary>
    private readonly PdfString ReadHexString(PdfToken token)
    {
        var bytes = PdfStringDecoder.DecodeHex(token.Text, out var firstStray, out var strays);

        if (strays > 0 && !MayBeCut(token))
        {
            Report(
                PdfDiagnosticCode.SyntaxHexStringInvalid,
                strays == 1
                    ? "A hexadecimal string holds a byte that is neither a hexadecimal digit nor white space; it was skipped."
                    : KeepsReports
                        ? string.Create(
                            CultureInfo.InvariantCulture,
                            $"A hexadecimal string holds {strays} bytes that are neither hexadecimal digits nor white space, the first here; they were skipped.")
                        : "A hexadecimal string holds bytes that are neither hexadecimal digits nor white space; they were skipped.",
                token.Start + 1 + firstStray);
        }

        return new PdfString(bytes, hexadecimal: true);
    }

    /// <summary>
    /// Reports a string the end of the data left open — the lexer took it to that end — unless the end was a window's edge,
    /// or reported already.
    /// </summary>
    /// <param name="token">The string, whose closing delimiter, when present, is the token's last byte.</param>
    /// <param name="what">The kind of string, as the message names it.</param>
    /// <param name="depth">How many arrays and dictionaries enclose it.</param>
    private void ReportIfUnterminated(PdfToken token, string what, int depth)
    {
        // A closed string's token holds both delimiters around its text; one the data ended inside holds its opening only.
        if (token.End >= _memory.Length && token.End - token.Start - token.Text.Length == 1)
        {
            ReportCut(what, token.Start, depth, token.End - token.Start);
        }
    }

    /// <summary>
    /// Reports, once for the innermost, the construct the end of the data, or an <c>endobj</c>, cut short — at
    /// <paramref name="openedAt"/>, where it opens —, unless the end of the buffer is a window's edge rather than the end of
    /// the data.
    /// </summary>
    /// <param name="what">The construct, as the message names it.</param>
    /// <param name="openedAt">Where the construct opens, in the buffer.</param>
    /// <param name="enclosing">How many arrays and dictionaries enclose it, each left open with it.</param>
    /// <param name="swallowed">The bytes a string took to the end of the data, or 0 for an array or a dictionary.</param>
    /// <param name="valueMissing">Whether the cut came after a dictionary's key, before its value.</param>
    /// <param name="atEndObj">Whether an <c>endobj</c> made the cut, rather than the end of the data.</param>
    /// <param name="atHeader">Whether the next object's header made the cut, rather than the end of the data (#230).</param>
    private void ReportCut(
        string what, int openedAt, int enclosing, int swallowed = 0, bool valueMissing = false, bool atEndObj = false, bool atHeader = false)
    {
        if ((!_endsData && !atEndObj && !atHeader) || _cutReported)
        {
            return;
        }

        _cutReported = true;

        if (!KeepsReports)
        {
            Report(PdfDiagnosticCode.SyntaxTruncatedObject, "The object ended inside a construct it left open.", openedAt);
            return;
        }

        // A trailer, or a value read alone, is no object a header can end: the header came inside the construct left open.
        var data = atEndObj ? "An endobj ended the object"
            : atHeader ? (_inObject ? "An object header ended the object" : "An object header came")
            : End;
        var content = swallowed > 0
            ? string.Create(CultureInfo.InvariantCulture, $", which takes the {CountText.Bytes(swallowed)} from where it opens to that end")
            : valueMissing ? ", which was never closed, before the value of its last key" : ", which was never closed";
        var around = enclosing switch
        {
            0 => string.Empty,
            1 => "; the array or dictionary around it was never closed either",
            _ => string.Create(CultureInfo.InvariantCulture, $"; the {enclosing} arrays or dictionaries around it were never closed either"),
        };

        Report(PdfDiagnosticCode.SyntaxTruncatedObject, $"{data} inside {what}{content}{around}.", openedAt);
    }

    /// <summary>
    /// Determines whether <paramref name="token"/> reaches the edge of a window that is not the end of the data, which may
    /// have cut it, or comes after the parse met that edge — a look-ahead the edge cut reads the tokens before it again,
    /// for what they are not —: what it seems to be is no fault of the file's.
    /// </summary>
    private readonly bool AtWindowEdge(PdfToken token) => PastWindowEdge || (!_endsData && token.End >= _memory.Length);

    /// <summary>
    /// Gets a value indicating whether the parse met the edge of a window that is not the end of the data: what it reads
    /// from then on may be what a look-ahead the edge cut reads again. A <c>&gt;&gt;</c> or a <c>]</c> read before is whole
    /// wherever it lies, the lexer telling it from its own bytes, and what it says is the file's.
    /// </summary>
    private readonly bool PastWindowEdge => !_endsData && _truncated;

    /// <summary>
    /// Determines whether <paramref name="token"/>, which reaches the end of the buffer, ends there where that end is a
    /// guard's edge: a closed string, or a delimiter no byte past it extends — <c>]</c>, <c>&gt;&gt;</c>, <c>{</c>,
    /// <c>}</c>, <c>)</c> —, whole wherever it ends, or a name, a real or a keyword that the file — or the decoded data, for
    /// an object stream member — goes on past with no regular byte (#282). Any other token that edge reaches is parted, and
    /// dropped as none the file wrote (#279): a name, a number or a keyword cut short, a string the edge leaves open — a lone
    /// <c>&lt;</c> among them, which may open a dictionary —, and a lone <c>&gt;</c>, which may be the first byte of
    /// <c>&gt;&gt;</c>. A whole token is judged as under a larger window, its syntax reported (<see cref="MayBeCut"/>). An
    /// integer is not asked: whole, it is followed by the edge, which leaves undecided whether it starts a reference, and is
    /// dropped all the same (#262).
    /// </summary>
    private readonly bool EndsAtGuardEdge(PdfToken token) => _guardEdge && token.Kind switch
    {
        PdfTokenKind.LiteralString or PdfTokenKind.HexString => token.End - token.Start - token.Text.Length == 2,
        PdfTokenKind.Name or PdfTokenKind.Real or PdfTokenKind.Keyword => _fileEdge is { } edge && edge.TokenEndsAt(_baseOffset + token.End),
        PdfTokenKind.ArrayEnd or PdfTokenKind.DictionaryEnd or PdfTokenKind.BraceOpen or PdfTokenKind.BraceClose => true,
        PdfTokenKind.Unknown => _memory.Span[token.Start] != (byte)'>',
        _ => false,
    };

    /// <summary>
    /// Determines whether <paramref name="token"/> may be one a window's edge cut, or comes after the parse met that edge
    /// (<see cref="AtWindowEdge"/>), so that what it seems to be is no fault of the file's and its syntax is not reported:
    /// not where the edge is a guard's that the token ends at, which judges it whole (<see cref="EndsAtGuardEdge"/>).
    /// </summary>
    private readonly bool MayBeCut(PdfToken token) => PastWindowEdge || (!_endsData && token.End >= _memory.Length && !EndsAtGuardEdge(token));

    /// <summary>
    /// Determines whether <paramref name="token"/> is <c>endobj</c>, and whole: one that reaches the end of a buffer that is
    /// a window's edge may be the start of a longer keyword, which the file says when it backs the parser, so that an object
    /// a window ends exactly with reads whole, as under a larger window, wherever its endobj comes — after its value, where a
    /// container it left open is, or as all it holds (#174); a parser no file backs asks for a larger buffer.
    /// </summary>
    private readonly bool IsEndObj(PdfToken token) => IsWholeKeyword(token, "endobj"u8);

    /// <summary>
    /// Determines whether <paramref name="token"/> is the keyword <paramref name="keyword"/>, and whole: one that reaches the
    /// end of a buffer that is a window's edge may be the start of a longer keyword — <c>endobjX</c>, <c>RG</c>,
    /// <c>streamX</c> —, which the file says when it backs the parser. A parser no file backs asks for a larger buffer where
    /// the token belongs to what it parses; a <c>stream</c> keyword that is not whole leaves the dictionary before it alone,
    /// as any token after a value is left, for what follows the value to decide (#294): an object stream member's window
    /// that reaches one is cut, unless the decoded data says it is whole.
    /// </summary>
    private readonly bool IsWholeKeyword(PdfToken token, ReadOnlySpan<byte> keyword) =>
        token.IsKeyword(keyword) &&
        (!AtWindowEdge(token) || (!PastWindowEdge && _fileEdge is { } file && file.TokenEndsAt(_baseOffset + token.End)));

    /// <summary>
    /// Determines whether <paramref name="number"/>, read where a key is expected, starts the next object's header
    /// (<see cref="IsHeader"/>): the two tokens after it are read, and the lexer left where it was.
    /// </summary>
    private bool StartsHeader(PdfToken number)
    {
        if (number.Kind != PdfTokenKind.Integer || _member is not null)
        {
            return false;
        }

        var saved = _lexer.Position;
        var generation = _lexer.Read();
        var keyword = generation.Kind == PdfTokenKind.Integer ? _lexer.Read() : generation;
        _lexer.Position = saved;

        // Tokens a window's edge leaves undecided may be a header a larger window shows: the parse met the edge, and what it
        // reads from here — the number and the generation, as keys — is no fault of the file's.
        if (HeaderUndecided(number, generation, keyword))
        {
            _truncated = true;
        }

        return IsHeader(number, generation, keyword);
    }

    /// <summary>
    /// Determines whether a window's edge leaves undecided whether a number and the two tokens after it are the next
    /// object's header: the edge comes before a generation, before a keyword, or inside one that <c>obj</c> starts with,
    /// and no whole token read rules a header out — a number that is no object number, a generation that is none
    /// (<see cref="MayBeginHeader"/>). An object stream's member is followed by no header.
    /// </summary>
    private readonly bool HeaderUndecided(PdfToken number, PdfToken generation, PdfToken keyword) =>
        !_endsData && _member is null && MayBeginHeader(number, generation, _memory.Length) &&
        MayBeHeaderBytes(number, generation) &&
        (generation.Kind == PdfTokenKind.EndOfInput ||
            (generation.Kind == PdfTokenKind.Integer &&
                (keyword.Kind == PdfTokenKind.EndOfInput ||
                    (keyword.Kind == PdfTokenKind.Keyword && keyword.End >= _memory.Length && "obj"u8.StartsWith(keyword.Text)))));

    /// <summary>
    /// Determines whether three tokens are an object header as the bytes hold one, the rule the search for a stream's
    /// <c>endstream</c> stops at (<see cref="HeaderText"/>): <c>N G obj</c>, digits alone for a number from 1 to
    /// 2,147,483,647 and a generation from 0 to 65,535 — no sign —, white space and comments between them, which the lexer
    /// reads past as a load does (#261), and <c>obj</c> a whole keyword, which one a window's edge reaches may not be. An
    /// object stream's member is never followed by a header: its members have none (#230).
    /// </summary>
    private readonly bool IsHeader(PdfToken number, PdfToken generation, PdfToken keyword)
    {
        if (_member is not null || number.Kind != PdfTokenKind.Integer || generation.Kind != PdfTokenKind.Integer ||
            !keyword.IsKeyword("obj"u8) || AtWindowEdge(keyword) ||
            number.Integer is < 1 or > PdfObjectId.MaxNumber || generation.Integer is < 0 or > PdfObjectId.MaxGeneration)
        {
            return false;
        }

        return MayBeHeaderBytes(number, generation);
    }

    /// <summary>
    /// Determines whether the tokens read of what may be a header, up to the window's edge, keep to the header's byte rule
    /// (<see cref="IsHeader"/>): digits alone — no sign —, whatever white space and comments lie between them.
    /// </summary>
    private readonly bool MayBeHeaderBytes(PdfToken number, PdfToken generation)
    {
        var span = _memory.Span;
        return !span[number.Start..number.End].ContainsAnyExceptInRange((byte)'0', (byte)'9') &&
            (generation.Kind != PdfTokenKind.Integer || !span[generation.Start..generation.End].ContainsAnyExceptInRange((byte)'0', (byte)'9'));
    }

    /// <summary>Gets what ended the buffer, as a report of what it cut short names it.</summary>
    private readonly string End => _member switch
    {
        null when _endsAtPlacedHeader => string.Create(
            CultureInfo.InvariantCulture,
            $"The place the index gives another object, the first of more than {PdfFileReader.MaxPlacedHeadersInValue} inside this one, came"),
        null => "The file ended",
        { EndsAtNextMember: true } => "The next member of the object stream started",
        _ => "The object stream's decoded data ended",
    };

    /// <summary>Gets a value indicating whether a report made now is kept, rather than counted and dropped.</summary>
    private readonly bool KeepsReports => _member is { } member ? !member.Diagnostics.IsFull : _diagnostics is { IsFull: false };

    /// <summary>
    /// Notes that <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>, or the stack before it, cut the container
    /// <paramref name="what"/> names, opened at <paramref name="openedAt"/> inside <paramref name="depth"/> others, which
    /// reads as null, and reports it unless the document throws on a guard. Nothing is thrown here: a parse a reader drops
    /// reaches no guard, and one it keeps throws there, where the document asks, the first cut's message
    /// (<see cref="NestingCutMessage"/>), and is not reported besides, as no guard that throws is. A report the diagnostics
    /// drop, being full, is counted with a message not formatted for it, but for the first cut's, which the reader may throw:
    /// a file can cut a container every few bytes.
    /// </summary>
    private void ReachNestingDepth(string what, int depth, int openedAt)
    {
        var stack = depth < _maxDepth;
        _nestingCut = true;
        _cutByStack |= stack;
        var diagnostics = _guard is { ThrowsOnLimit: true } ? null : _member?.Diagnostics ?? _diagnostics;
        var position = _member is { } placedIn ? placedIn.DataStart : _baseOffset + openedAt;

        if (_nestingCutMessage is not null && diagnostics is null or { IsFull: true })
        {
            diagnostics?.ReachLimit(PdfDiagnosticCode.LimitNestingDepth, what, position);
            return;
        }

        var cut = string.Create(CultureInfo.InvariantCulture, $"{what} nested inside {depth} others reads as null, and what it holds is not read.");
        var placed = _member is { } member ? member.Place(cut, openedAt) : cut;
        var message = stack ? PdfLimitGuard.DescribeStack(placed) : (_guard ?? PdfLimitGuard.Default).Describe(PdfLimit.NestingDepth, placed);

        if (_nestingCutMessage is null)
        {
            (_nestingCutMessage, _nestingCutAt) = (message, position);
        }

        diagnostics?.ReachLimit(PdfDiagnosticCode.LimitNestingDepth, message, position);
    }

    private readonly void Report(PdfDiagnosticCode code, string message, long position)
    {
        if (_member is { } member)
        {
            member.Report(code, message, position);
            return;
        }

        _diagnostics?.RecordWarning(code, message, _baseOffset + position);
    }

    /// <summary>What became of a key a dictionary gives again, as its report says.</summary>
    private enum RepeatOutcome
    {
        /// <summary>The value given last is the key's.</summary>
        LastKept,

        /// <summary>A null given last removed the key.</summary>
        LeftOut,

        /// <summary>The value given last runs past what was read, and the value given before is kept.</summary>
        EarlierKept,
    }

    /// <summary>
    /// The keys a dictionary gave null so far, which make no entry: one given again is a repeat all the same. The first is
    /// held alone, so that a dictionary's one null costs nothing, and a set is made for the others, which files seldom
    /// give: a set rather than a list, so that a dictionary of a million nulls costs as much again as it reads, not its
    /// square.
    /// </summary>
    private struct NullKeys
    {
        private PdfName? _first;
        private HashSet<PdfName>? _others;

        /// <summary>Remembers <paramref name="key"/>, and says whether it was given null before.</summary>
        public bool Add(PdfName key)
        {
            if (Contains(key))
            {
                return true;
            }

            if (_first is null)
            {
                _first = key;
            }
            else
            {
                (_others ??= []).Add(key);
            }

            return false;
        }

        /// <summary>Forgets <paramref name="key"/>, and says whether it was given null before.</summary>
        public bool Remove(PdfName key)
        {
            if (_first is not null && _first.Equals(key))
            {
                _first = null;
                return true;
            }

            return _others?.Remove(key) == true;
        }

        /// <summary>Determines whether <paramref name="key"/> was given null.</summary>
        public readonly bool Contains(PdfName key) => (_first is not null && _first.Equals(key)) || _others?.Contains(key) == true;
    }

    /// <summary>The object stream member a parser reads, and where what it meets is placed.</summary>
    /// <param name="StreamNumber">The object stream's number.</param>
    /// <param name="DataStart">Where the object stream's data starts in the file.</param>
    /// <param name="ObjectNumber">The member's number.</param>
    /// <param name="Diagnostics">Receives what the parser meets in the member.</param>
    /// <param name="EndsAtNextMember">Whether the buffer ends at the next member's start rather than at the end of the data.</param>
    private readonly record struct ObjectStreamMember(
        int StreamNumber, long DataStart, int ObjectNumber, PdfDiagnostics Diagnostics, bool EndsAtNextMember)
    {
        /// <summary>
        /// Reports, where the object stream's data starts, what was met at byte <paramref name="position"/> of its
        /// decoded data, the member and the byte added to <paramref name="message"/>. A report the diagnostics drop,
        /// being full, is counted with its message as it stands: hostile data can meet a fault at every token, and none
        /// of those is formatted for nothing.
        /// </summary>
        public void Report(PdfDiagnosticCode code, string message, long position) =>
            Diagnostics.RecordWarning(code, Diagnostics.IsFull ? message : Place(message, position), DataStart);

        /// <summary>
        /// Adds to <paramref name="message"/> the member and byte <paramref name="position"/> of the decoded data, whatever
        /// room the diagnostics have: a message the reader may throw is worded alike either way.
        /// </summary>
        public string Place(string message, long position) =>
            string.Create(
                CultureInfo.InvariantCulture,
                $"{message} It was met in object {ObjectNumber}, at byte {position} of object stream {StreamNumber}'s decoded data.");
    }

    /// <summary>A stream's <c>/Length</c>, as <see cref="ReadLength"/> read it.</summary>
    /// <param name="Form">How it was written, or what the object it names holds.</param>
    /// <param name="Value">The integer it gives, in range or not; null when it gives none.</param>
    /// <param name="Reference">The object it names, when it is a reference.</param>
    /// <param name="Kind">What kind of value it holds, when that is not an integer.</param>
    /// <param name="Written">The real number, name or boolean it holds, as the file wrote it; null for any other value.</param>
    private readonly record struct DeclaredLength(
        StreamLengthForm Form,
        long? Value = null,
        PdfObjectId? Reference = null,
        string? Kind = null,
        PdfObject? Written = null);
}
