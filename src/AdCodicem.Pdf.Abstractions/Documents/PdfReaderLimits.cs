namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The reader's guards: bounds on what a file may make the reader hold or read, set against hostile input, which a
/// document valid under the specification can nonetheless exceed.
/// </summary>
/// <remarks>
/// <para>
/// Every guard is active by default, so an application that opens files it did not produce is protected
/// without configuring anything. One that reads a sound but exceptional document — a large-format scan, a
/// file saved incrementally a thousand times — raises the bound it reached, or chooses <see cref="Unbounded"/>.
/// </para>
/// <para>
/// Reaching a guard keeps what fits within it and reports a warning under one of the <c>limit.*</c> codes of
/// <see cref="Diagnostics.PdfDiagnosticCode"/>, whose message names the property that lifts it. With
/// <see cref="PdfReaderOptions.ThrowOnLimit"/> it throws <see cref="Diagnostics.PdfLimitExceededException"/>
/// instead.
/// </para>
/// <para>
/// A bound that only an invalid file can reach — how far references to references are followed — is not an option:
/// lifting it would let nothing more be read.
/// </para>
/// </remarks>
public sealed record PdfReaderLimits
{
    /// <summary><see cref="MaxNestingDepth"/>'s default, which the parser follows and the serializer writes where neither is given another.</summary>
    internal const int DefaultNestingDepth = 128;

    /// <summary>The guards in force when none are supplied.</summary>
    public static PdfReaderLimits Default { get; } = new();

    /// <summary>
    /// Every guard at the most the implementation can hold: <see cref="Array.MaxLength"/> for a length,
    /// <see cref="int.MaxValue"/> for a count, and for <see cref="MaxContentCheckLength"/>, <see cref="MaxProfileDecodeLength"/>, <see cref="MaxOutlineLength"/>,
    /// <see cref="MaxPortfolioLength"/> and <see cref="MaxResourceSearchMemory"/>,
    /// budgets across a document or a part of one rather than the length of one read; <see cref="MaxPageLabelLength"/>, the length of a text the reader makes, is the most
    /// characters a string holds. For documents the application trusts.
    /// </summary>
    public static PdfReaderLimits Unbounded { get; } = new()
    {
        MaxDecodedStreamLength = int.MaxValue,
        MaxStreamLength = int.MaxValue,
        MaxObjectLength = int.MaxValue,
        MaxXRefSectionLength = int.MaxValue,
        MaxXRefSectionCount = int.MaxValue,
        MaxTrailerLength = int.MaxValue,
        MaxIndexEntries = int.MaxValue,
        MaxFilterChainLength = int.MaxValue,
        MaxRebuildReadPasses = int.MaxValue,
        MaxObjectStreamDecodePasses = int.MaxValue,
        MaxNestingDepth = int.MaxValue,
        MaxNestedLoads = int.MaxValue,
        MaxContentCheckLength = int.MaxValue,
        MaxSignatureClassifications = int.MaxValue,
        MaxPageLabelLength = int.MaxValue,
        MaxProfileDecodeLength = int.MaxValue,
        MaxOutlineLength = int.MaxValue,
        MaxPortfolioLength = int.MaxValue,
        MaxImagePieces = int.MaxValue,
        MaxSplitCatalogEntries = int.MaxValue,
        MaxGeometryCopies = int.MaxValue,
        MaxResourceSearchMemory = int.MaxValue,
        MaxFontLength = int.MaxValue,
        MaxCharstringOperations = int.MaxValue,
    };

    /// <summary>
    /// Gets the most one stream may decode to, in bytes. Defaults to 256 MB: a compressed stream of a few
    /// kilobytes can claim gigabytes, and a scanned map can hold an image of 300 MB.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A decoded stream is held in one piece, so a value above <see cref="Array.MaxLength"/> is taken as that
    /// length. Reaching it reports <see cref="Diagnostics.PdfDiagnosticCode.LimitDecodedStream"/>.
    /// </para>
    /// <para>
    /// Of a stream whose data passes through several filters, the last filter's output is bounded alone, and the filters
    /// before it share the bound for what they pass along together: a stream of one or two filters decodes as each filter
    /// alone would, and a chain however long holds two bounds at most. A <c>/Crypt</c> filter, which passes its data along
    /// as it is, is neither charged nor the last. Under a bound of <see cref="Array.MaxLength"/>, the filters before the
    /// last share none.
    /// </para>
    /// <para>
    /// An image file made a page is refused, by a <see cref="Diagnostics.PdfLimitExceededException"/> always, where its samples
    /// must be encoded otherwise (<see cref="PdfImagePageOptions.AllowLosslessRewrites"/>) and take more, or the rows held of them
    /// do, past 1 MB; and where its compressed color profile decodes to more.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxDecodedStreamLength { get; init => field = Length(value); } = 256 * 1024 * 1024;

    /// <summary>
    /// Gets the most of one stream's encoded data the reader reads at once, in bytes. Defaults to 256 MB: a <c>/Length</c>
    /// of a few digits can claim gigabytes, and a scanned map can hold an uncompressed image of 300 MB.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The encoded data is read in one piece each time it is asked for — <see cref="Objects.PdfStream.GetRawBytes"/>, or
    /// decoding it —, so a value above <see cref="Array.MaxLength"/> is taken as that length, and a <c>/Length</c> past it
    /// is cut there. Data past the bound is cut at it: what lies within it is read, and decoded as data the reader cut,
    /// whose lost tail is no damage. Reaching it reports <see cref="Diagnostics.PdfDiagnosticCode.LimitStreamLength"/>,
    /// once for each stream in the document's diagnostics, and in diagnostics of your own each time you decode the stream
    /// (<c>PdfStreamDecodingExtensions.Decode</c>). <see cref="Objects.PdfStreamData.Length"/> stays the
    /// length the file holds.
    /// </para>
    /// <para>
    /// Data that decoding hands back as it is — no filter, an image filter, a filter the library does not know, one that
    /// could not decode it — is bounded by this guard, not by <see cref="MaxDecodedStreamLength"/>, which bounds what the
    /// filters produce: a large uncompressed image needs this bound raised alone (#170).
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxStreamLength { get; init => field = Length(value); } = 256 * 1024 * 1024;

    /// <summary>
    /// Gets the longest object the reader parses, in bytes, the data of a stream aside, whether the file writes it
    /// directly or an object stream holds it. Defaults to 16 MB, which a direct array of a million references would need.
    /// </summary>
    /// <remarks>
    /// A stream's data never counts toward it, however its end is found, nor the end-of-line after its <c>stream</c>
    /// keyword: a <c>/Length</c> that is wrong, missing or past the file has the data searched for its <c>endstream</c> past
    /// the bytes the object was parsed through, not read through a larger window (#174); what the reader reads of the data at once is
    /// <see cref="MaxStreamLength"/>'s. A value above <see cref="Array.MaxLength"/> is taken as that length. Reaching it reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitObject"/>, once for each object, and for each object an object
    /// stream holds, once for each definition of that stream.
    /// <para>
    /// An object is measured from its header. The white space and comments a cross-reference entry's offset falls short of
    /// the header by count toward no object: the bound holds them apart, so that the header's first token must start
    /// within the bound's length of the offset, the object then read up to the bound past it; a run the bound's length
    /// does not see the end of is the guard's, reported at the offset (#428).
    /// </para>
    /// <para>
    /// The object is kept as far as the bound, but for a token the bound parts: a name, a real or a keyword the byte past
    /// the bound says goes on — <c>/Flate</c> of <c>/FlateDecode</c>, <c>1.</c> of <c>1.5</c> — is dropped (#279). An
    /// integer is not asked of that byte: one the bound reaches is dropped, whole or not — <c>1</c> of <c>15</c> —, and so
    /// are the one or two integers before the bound that may start a reference past it — <c>4 0</c> of <c>4 0 R</c>
    /// (#262), a sign before the bound that may start the generation among them — <c>4 -</c> of <c>4 -0 R</c> (#422). A
    /// string the bound leaves open — <c>(ab</c> of <c>(abc)</c>, a lone <c>&lt;</c> — is dropped too, and so is a lone
    /// <c>&gt;</c>, which may be the first byte of <c>&gt;&gt;</c> (#420). An array leaves what is dropped out, a
    /// dictionary the key whose value it was, and a value alone reads as null. A closed string, a delimiter no byte
    /// extends — <c>]</c>, <c>&gt;&gt;</c>, <c>{</c>, <c>}</c>, <c>)</c> —, and a name, a real or a keyword the byte past
    /// the bound ends, are whole, read and reported as under a larger bound (#421): an object stream member that ends at
    /// the bound with one of them, a closed array or a whole reference reads as under a larger bound (#282), a keyword that
    /// only begins <c>stream</c> after a dictionary among them, while one that ends with an integer, or with a dictionary a
    /// <c>stream</c> keyword past the bound may follow, is cut. A <c>stream</c> a regular byte follows is no stream keyword,
    /// and leaves the dictionary before it alone (#294). A member read up to the end of data <see cref="MaxDecodedStreamLength"/> or
    /// <see cref="MaxStreamLength"/> cut is read alike, but no byte past that end says a name, a real or a keyword ends
    /// there, <c>stream</c> among them: each that reaches it is taken as parted.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxObjectLength { get; init => field = Length(value); } = 16 * 1024 * 1024;

    /// <summary>
    /// Gets the longest classic cross-reference section the reader reads, in bytes. Defaults to 64 MB, about
    /// 3.3 million entries.
    /// </summary>
    /// <remarks>
    /// A value above <see cref="Array.MaxLength"/> is taken as that length. Reaching it keeps the entries read, if any,
    /// and reports <see cref="Diagnostics.PdfDiagnosticCode.LimitXRefSectionLength"/>. A section is measured from its
    /// <c>xref</c> keyword: white space and comments an offset that names it falls short by count toward
    /// <see cref="MaxTrailerLength"/> instead, and are read once, however far the section's windows grow (#289, #295).
    /// Where the index was rebuilt without the chain, it bounds too each classic table the rebuild's scan found, read again
    /// for the objects a later update deleted: one it cuts frees nothing, nor do the older sections, and reaching it reports
    /// the same code (#815).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxXRefSectionLength { get; init => field = Length(value); } = 64 * 1024 * 1024;

    /// <summary>
    /// Gets the most cross-reference sections the reader follows through a chain of updates. Defaults to
    /// 1,024; each incremental save adds one.
    /// </summary>
    /// <remarks>
    /// It counts the links of the chain, the sections <c>startxref</c> and each <c>/Prev</c> name. In a hybrid file, the
    /// cross-reference stream a classic table's <c>/XRefStm</c> names is read beside that table and not counted: a chain of
    /// hybrid tables reads up to two sections a link, a table and its stream. Reaching it keeps the newest sections and
    /// reports <see cref="Diagnostics.PdfDiagnosticCode.LimitXRefSectionCount"/>. Where the index was rebuilt, it bounds
    /// too the cross-reference sections the rebuild's scan found — classic tables and streams together — that are read for
    /// the objects a later update deleted: the newest are read, and reaching it reports the same code — but in a hybrid file,
    /// whose scanned sections free nothing, and where a newer scanned section does not read whole, which ends the reading
    /// before the bound does (#815). The scan keeps the starts of the newest tables alone, and each is read up to the newer
    /// section at most, so that a file of keywords by the million keeps what the bound reads, and is read a few times. It
    /// bounds as well the
    /// revisions of such an index's history, reconstructed from the trailers and streams the scan found: the newest are kept,
    /// and reaching it reports the same code at the newest left out (<see cref="IPdfDocument.GetRevisions"/>).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxXRefSectionCount
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxXRefSectionCount));
            field = value;
        }
    } = 1024;

    /// <summary>
    /// Gets the longest trailer the reader parses, in bytes — a cross-reference stream's dictionary is its
    /// trailer. Defaults to 64 KB; real ones are a few hundred bytes.
    /// </summary>
    /// <remarks>
    /// A classic trailer the chain reads is bounded wherever it lies, within the window its cross-reference table was read
    /// through or past it (#379); a rebuild, though, still reads each classic trailer it merges through a fixed window of
    /// 64 KB, whatever this bound, and merges only the keys before that window's edge, unreported (#49). A cross-reference stream's data is not a trailer: one whose <c>/Length</c> the reader cannot read while it
    /// reads the chain is searched for its <c>endstream</c> in the file, up to the next object or the end of the file. A
    /// value above <see cref="Array.MaxLength"/> is taken as that length. Reaching it reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitTrailer"/>, and ends the cross-reference chain at the section cut: an
    /// older section, or a key, past the cut is unknown, and what only older sections index reads as null until the limit
    /// is raised — but for the trailer of a classic table an <c>/XRefStm</c> names, whose links the chain never follows
    /// (#263), the chain going on through the table that names it. A rebuild reads the dictionary of each cross-reference
    /// stream whose trailer keys it merges within it too, and reports a cut there once, at the stream's header: the keys past
    /// the cut are not merged, older trailers standing for them, and a <c>/Root</c> none gives is the guard's, no catalog
    /// looked for in its place (#355). It bounds, apart, the white space and comments an offset
    /// that names a cross-reference section falls short by: a cross-reference stream is read from its object's header, so
    /// that its dictionary is cut only where it alone runs past the bound, and a classic table from its <c>xref</c>
    /// keyword, so that its rows are bounded by <see cref="MaxXRefSectionLength"/> alone. White space and comments that run
    /// on past the bound reach it too, reported under the same code, and so does an object's header the bound cuts there —
    /// its number, its generation or its <c>obj</c> keyword running on past it, or white space or a comment between its
    /// tokens —, or an object the bound cuts past a whole header before its value says what it is — white space or a
    /// comment after <c>obj</c> running on past it, or a <c>&lt;</c> its last byte, which may open the dictionary: the
    /// section is the guard's, cut where it is named and not looked for near there, the chain ending at it as at any section
    /// the guard cuts; for the one <c>startxref</c> names, which leaves the chain no section, the index is rebuilt (#289). A
    /// value that starts before the bound with anything else — a number, <c>null</c>, a string — is no cross-reference
    /// stream however it goes on. What the bound cuts keeps no token it parts, as <see cref="MaxObjectLength"/> says: a
    /// cross-reference stream's dictionary whose <c>/Type</c> the bound parts has not said what it is, and where the chain
    /// names it is a section the guard cut (#279); so is any dictionary the bound cuts open there, whatever <c>/Type</c> it
    /// gave before the cut, since a <c>/W</c> past the cut would make it the section (#429). A place the search near an
    /// offset tries that the bound cuts before it says what it is — its header, its object before its value says, or a
    /// dictionary that gives no <c>/Type</c> that is a name — ends that search, the guard reached, the section the guard's
    /// where it was named (#429). Where the index was rebuilt without the chain, it bounds too the trailer of each classic
    /// table the rebuild's scan found, read again for the objects a later update deleted: a trailer it cuts leaves the table
    /// and the older sections freeing nothing, reported under the same code (#815).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxTrailerLength { get; init => field = Length(value); } = 64 * 1024;

    /// <summary>
    /// Gets the most object numbers the reader indexes, free ones and those whose row it refused included. Defaults to
    /// 8,388,607, the most ISO 32000-1 advises a document to hold (annex C): a cross-reference stream of a few hundred
    /// bytes can claim hundreds of millions of objects, and the index holds 40 bytes for each it is sized for, up to about
    /// 80 when a rebuild grows it and about 96 for numbers spread far apart.
    /// </summary>
    /// <remarks>
    /// The index takes object numbers in the order the reader meets them — the newest section of the chain first, a
    /// rebuild in the file's order —, and once it holds this many takes no more: an object it holds no entry for reads
    /// as null until the bound is raised, and the index is not rebuilt for it. Reaching it reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitIndexEntries"/>, once. The bound also sets what validating a
    /// document can cost, which follows its index: about 24 seconds and 3 GB near the default. While the cross-reference
    /// chain is read, the numbers whose rows it refused, which the bound counts with the index, are held apart as well, each
    /// with an int that tells which section refused it: about 60 bytes a number allocated in all as that set grows, let go
    /// once the chain is read. While a rebuild takes in what the object streams hold, by rounds, it holds apart, for each
    /// member it takes in, the entry the scan gave the member's number and what the round under way and the one before
    /// took in: about 120 bytes a member, up to twice that allocated as they grow, let go once the object streams are taken
    /// in; and, for the round under way, each number its loads and decodings resolve, about 16 bytes a number, and, for
    /// each number the decoding of a stream it takes in resolves, the places of the streams whose decoding did, about 100
    /// bytes a number, let go with the round; no round holds more numbers in the index than the bound. It bounds apart, as
    /// many again, the rows the chain reads and does not take — rows a newer
    /// section superseded, or that the chain refused, each counted once —, whose places are kept for the document's life to
    /// prove an <c>endstream</c> the stream's own where a guard cut or left out its <c>/Length</c>: 8 bytes a place once
    /// sorted, and up to about four times that allocated while they are gathered and sorted. Past it, none more is kept, the
    /// code is reported once, and an <c>endstream</c> only those places would prove leaves the data the guard's. The same
    /// bound applies to what the reader keeps of the scan of the file that the searches near an entry's offset and near an
    /// offset the chain names ask for, once a document: the object headers and keywords it takes, each definition of a
    /// number and each keyword counted, 16 bytes at most for a header or an <c>xref</c> keyword, under 9 for a
    /// <c>trailer</c> keyword and under 25 for a cross-reference stream's header —
    /// the lists that hold the last two keep up to a ninth more room than they use —, about 201 MB at most at the
    /// default, and from two to five times what it keeps allocated while it grows. What the scan takes past it is not
    /// kept; what it took from the data of a stream whose length's object it then awaited is kept, and counted toward
    /// it, but not answered for, since that object could show the data to end sooner. A search that has to go without
    /// the scan's word there — one near an entry's offset that finds a header of the object there, or one near an offset
    /// the chain names that tries a place there — takes what it finds as the bytes give it, and reports the code once
    /// more, apart from the index's report, where raising the bound would let it tell
    /// (<see cref="Diagnostics.PdfDiagnosticCode.LimitIndexEntries"/>). It also bounds the object numbers a file names far
    /// above those it defines that the first <see cref="IPdfDocument.AddObject"/>, or an incremental update, keeps one by one
    /// to skip them: 4 bytes a number, held for the document's life, about 32 MB at the default, and up to twice that
    /// allocated while they are gathered; past it, the numbers above the last kept are skipped whole
    /// (<see cref="Diagnostics.PdfDiagnosticCode.ObjectNumberPastIndex"/>).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxIndexEntries
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxIndexEntries));
            field = value;
        }
    } = 8_388_607;

    /// <summary>
    /// Gets the most filters a stream's data passes through. Defaults to 64: real streams name one to three, a
    /// <c>/Crypt</c> filter included, and ISO 32000 sets no bound, while each filter a <c>/Filter</c> array of millions
    /// names costs decoding a few microseconds, and some of them a table of tens of kilobytes, whatever data it is given.
    /// </summary>
    /// <remarks>
    /// The filters are counted as the <c>/Filter</c> array names them, from its first element. Reaching the bound ends
    /// decoding before the element past it, as a filter the library does not know does: the data comes back as the
    /// filters before it decoded it, and a filter past it is not read, an image filter included, so that
    /// <c>PdfStreamDecodingExtensions.HasImageFilter</c> does not see one. Reaching it reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitFilterChain"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxFilterChainLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxFilterChainLength));
            field = value;
        }
    } = 64;

    /// <summary>
    /// Gets how many times the length of the file a rebuild of the index may read past streams' direct lengths to confirm
    /// them, as it scans the file for object headers. Defaults to 4: a valid file's own streams take about twice the file
    /// at most, while hostile stream headers by the million, whose lengths all end in one long run of white space, would
    /// make the scan read that run once for each.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The scan confirms a stream's direct <c>/Length</c> where an <c>endstream</c> follows it, and reads on through the
    /// white space and comments past the length that a first read of 64 bytes cannot see past, and through the regular
    /// characters glued to such an <c>endstream</c>: those reads count toward the bound. A valid stream's <c>endstream</c>
    /// follows its length, the reads that find it cross the white space before it about twice as their reads double, and
    /// the streams of a valid file lie apart. The scan confirms an indirect <c>/Length</c> where it finds the object a
    /// writer puts near the stream, with reads of its own that do not count toward the bound. It cannot confirm the data
    /// of a stream whose length it does not find, and reads it as objects: the streams an attached file's bytes spell there
    /// count too, and a valid file can reach the bound with them — their lengths may all end in one run of white space,
    /// which each read past them crosses.
    /// </para>
    /// <para>
    /// Once the scan has read as much as the bound lets it, a stream whose direct length a first read cannot confirm is
    /// not confirmed, and the scan reads the data of every stream it cannot confirm from then on as an intact stream's, up
    /// to its first <c>endstream</c>, the object headers there not taken: the headers of an attached file whose data holds an
    /// <c>endstream</c> of its own before the stream's are then taken past that keyword, and a comment there may hide the
    /// objects after the stream. Where the data the bound left so holds an object header the scan would have taken, an
    /// object the rebuilt index lacks reads as null until the bound is raised, and whether the file holds it is unknown, as
    /// for the other guards that leave objects out of the index, whatever the file's own index says of it: the validator
    /// says the index was checked in part (<c>xref.checked-in-part</c>) from the first such stream, rather than judge a
    /// reference to it missing or its entry broken. Reaching it reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitRebuildReads"/>, once for each rebuild, where the data starts of the
    /// first stream the bound left so; with <see cref="PdfReaderOptions.ThrowOnLimit"/>, the rebuild finishes the index
    /// first and throws after, and, where that data holds such a header, a read of an object the index lacks throws again
    /// each time, at the same position, as where the index filled.
    /// The bound is taken against the file's length as the reader's source gives it, the product held at the most a
    /// position can name.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxRebuildReadPasses
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxRebuildReadPasses));
            field = value;
        }
    } = 4;

    /// <summary>
    /// Gets how many times what one of the library's walks of a document first decoded of its object streams it may decode
    /// again of those the reader let go, and how many times each round of a rebuild's taking in of the object streams may
    /// decode again each object stream its loads read from. Defaults to 4: a walk decodes each object stream once while
    /// those it reads from in turn fit the reader's budget for decoded object streams, while two streams that each decode
    /// past half that budget, whose objects the walk reads in turn, would have it decode a whole stream again for each
    /// object.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The reader keeps the object streams it decoded within a budget of 32 MB, and the one it decoded last whatever its
    /// size: a stream it let go is decoded again when one of its objects is read again. The library's own walks of a
    /// document weigh what they decode: the search for a catalog, which a <c>/Root</c> that leads to none sets off as the
    /// document opens or as a rebuild of its index finishes, a validation's rules
    /// (<see cref="Validation.IPdfValidator.Validate"/>), and a save (<see cref="IPdfDocument.Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// During one walk, a nested one counted with it, the object streams it
    /// decoded and the reader let go may be decoded again, together, up to this many times what their first decodings in
    /// that walk weighed — their decoded data, and their headers' tables. Past it, every object a stream the walk decoded
    /// and the reader let go holds reads as null until the walk ends, as an object a guard cut, and the walk goes on. A
    /// stream the walk has not decoded yet is decoded, and what a rebuild a walk sets off decodes is not weighed with the
    /// walk's. A search for a catalog that finds none among the objects it read reads those the guard cut again, stream by
    /// stream, each stream decoded once more at most, and takes the first of them, in the index's order, that reads as a
    /// catalog — read whole this time, or cut again, as the first search takes one —, before it would rebuild the index for
    /// want of one; where this reading finds none, the index is rebuilt as it would have been without it. It does not read
    /// them again within another walk, nor once a load rebuilt the index on the way, whose own search for a catalog takes
    /// over. What reads as null for the guard is not kept. An object whose load read through it is kept until the walk ends
    /// only, and an object stream whose decoding did is not kept at all, nor decoded again before the walk ends, so that
    /// your own reads, once the walk is done, read the objects whole; and the budget starts again with the next walk. A save
    /// does not go on past it: an object it would read as null is not what the file holds, and the save throws
    /// <see cref="Diagnostics.PdfLimitExceededException"/> at the first such read.
    /// </para>
    /// <para>
    /// A rebuild of the index takes in what the object streams hold by rounds, each of which loads every object the file
    /// writes directly, and decodes the object streams its loads read from — a stream's <c>/Length</c>, or an object
    /// stream's <c>/N</c>, that an object stream holds —, each once, and again up to this many times, counted as each
    /// decoding starts. Past it, the objects that stream holds read as null for the rest of the round, as objects a guard
    /// cut. An object stream whose <c>/Type</c>, <c>/N</c> or <c>/First</c> one of them gives, as the round tells it or
    /// takes it in, is one the guard keeps from serving its members — and, for now, one whose <c>/Filter</c>,
    /// <c>/DecodeParms</c> or own <c>/Length</c> one of them gives (#508): where the last round so left it, they stay out
    /// of the index, as the members of an object stream another guard hides. What else was read through them is let go
    /// once the object streams are taken in, so that your own reads read it whole. The budget starts again with each round.
    /// </para>
    /// <para>
    /// A valid file can reach it: a page tree whose pages lie in turn in two object streams that each decode past 16 MB.
    /// Validating such a file checks in part what lies past the cut, as for any guard; reading its pages yourself is not
    /// bounded by it, and decodes a stream again for each page. Which objects read as null depends on what the reader kept
    /// before the walk began: two validations of such a file may differ. A rebuild reads a file whose index the reader could
    /// not read, but what it decodes follows the objects the file holds, which may be sound — streams whose
    /// <c>/Length</c> lie in turn in two such object streams —: its rounds are bounded here as its scan is by
    /// <see cref="MaxRebuildReadPasses"/> and what it indexes by <see cref="MaxIndexEntries"/>. Reaching it reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitObjectStreamDecodes"/>, once a document for the walks and once for
    /// the rebuild, where the object stream it first left undecoded lies; with <see cref="PdfReaderOptions.ThrowOnLimit"/>,
    /// each read it leaves undecoded throws, the search for a catalog and the rebuild once they end, as for the other
    /// guards they meet, and the walk reads an object whose read threw so once, however many of its reads lead to it.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxObjectStreamDecodePasses
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxObjectStreamDecodePasses));
            field = value;
        }
    } = 4;

    /// <summary>
    /// Gets how deeply one object may nest its arrays and dictionaries. Defaults to 128: real documents rarely pass ten,
    /// while ISO 32000-1 (7.3.6) nests them to any depth — a chain of actions through <c>/Next</c> (12.6.2) written in one
    /// object is as deep as it is long.
    /// </summary>
    /// <remarks>
    /// The bound holds within one object, whether the file writes it directly or an object stream holds it; an object
    /// loaded while another is parsed starts again at zero, and is bounded by <see cref="MaxNestedLoads"/>. The container
    /// past it reads as null — an array's element, a dictionary's key dropped —, what lies inside it unread, and the object
    /// is one a guard cut. Each level costs the parser some 0.7 KB of the thread's stack for an array and 1.3 KB for a
    /// dictionary, which is asked before each one: on a thread that has no room left — a thread of 256 KB holds fewer
    /// dictionaries than the default bound —, the container reads as null too, reported under the same code with the
    /// stack as the reason, however high the bound, and nothing read through it is kept past the read in progress.
    /// Reaching either reports <see cref="Diagnostics.PdfDiagnosticCode.LimitNestingDepth"/>, once for each place.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxNestingDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxNestingDepth));
            field = value;
        }
    } = DefaultNestingDepth;

    /// <summary>
    /// Gets how many objects may be loaded while loading another, the first load counted. Defaults to 64: real documents
    /// stay within a handful — an object in an object stream whose <c>/Length</c> is indirect is three —, while
    /// ISO 32000-1 (7.5.7) lets an object stream take its <c>/Filter</c> or <c>/DecodeParms</c> from an object another
    /// object stream holds, to any depth.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A load nests another when an object's parse resolves an indirect <c>/Length</c>, when an object an object stream
    /// holds has the stream loaded and decoded, and when that decoding reads its <c>/Type</c>, <c>/N</c>, <c>/First</c>,
    /// <c>/Filter</c> and <c>/DecodeParms</c>. The load past the bound reads as null where it was asked from, and the
    /// object is read whole from a shallower place: how deep a read went is kept with what it gave — an object, an object
    /// stream's contents, or under <see cref="PdfReaderOptions.ThrowOnLimit"/> the exception it threw —, which serves a
    /// later read only where a read made then would go as deep without the bound, or, for what the bound cut, from as many
    /// loads in flight as it was made from. What an object reads as does not depend on what was read before it. Each load
    /// costs the reader a few kilobytes of the thread's stack, which is asked before each one: on a thread that has no room
    /// left, the load reads as null too, reported under the same code with the stack as the reason, however high the
    /// bound, and nothing read through it is kept past the read in progress.
    /// </para>
    /// <para>
    /// Within one read, what the bound cut is kept for each number of loads in flight it was read from, as many as
    /// <see cref="PdfReaderOptions.ObjectCacheCapacity"/>, and one for each object once the read ends: a read that the
    /// bound cuts loads each object once for each such number at most, but for one whose load met an object still being
    /// loaded, which no read keeps, as without the bound. Where the cache had to let go of one before the read
    /// asks for it again from the same place — a nest of object streams that reads each other's values from many depths,
    /// past what the cache holds —, that load reads as null too, reported under the same code, and which loads do then
    /// depends on what the cache held before the read; so that the read's cost stays in proportion to its objects and to
    /// the bound, rather than growing with the power of its depth.
    /// </para>
    /// <para>
    /// The validator's walk of what each object stream's decoding needs nests its loads as the reader does, under the same
    /// bound. Reaching it reports <see cref="Diagnostics.PdfDiagnosticCode.LimitNestedLoads"/>, once a document.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxNestedLoads
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxNestedLoads));
            field = value;
        }
    } = 64;

    /// <summary>
    /// Gets how many bytes a validation's content rules may read and decode across one document: the encoded data of each
    /// stream they check and what each of its filters decodes, counted together. Defaults to 1 GB: the heaviest real document of the
    /// corpus, a topographic map of 63 MB, reads and decodes 0.58 GB, while a file of a few megabytes whose streams each
    /// decode to <see cref="MaxDecodedStreamLength"/> — or that names the same data for thousands of streams — would make
    /// the rules decode for minutes. At <see cref="int.MaxValue"/> it bounds nothing.
    /// </summary>
    /// <remarks>
    /// The content rules (<see cref="Validation.ValidationProfile.ContentRuleIds"/>) decode each stream reachable from the
    /// trailer in turn, in the order of their numbers, and weigh what they read and decode against the bound before each:
    /// once it is spent, the streams left are not checked, which the validator says as information
    /// (<c>stream.checked-in-part</c>), naming the first of them. A stream begun within the bound is checked whole, under
    /// <see cref="MaxDecodedStreamLength"/>, so that what a validation decodes stays within this bound and a few times that one: the filters before the last share one, the last keeps its own, and data whose end a guard hides is decoded again to tell where it ends.
    /// The change rules spend what is left (#740): telling a stream a later revision rewrites under the same filters from a
    /// recompression decodes both definitions, weighed before and counted after, the verdict kept for the classifications that
    /// compare them again; one the bound stops is not judged, and <c>signature.checked-in-part</c> says how many.
    /// Reaching it reports <see cref="Diagnostics.PdfDiagnosticCode.LimitContentCheck"/>, once a validation, where the data
    /// of the first stream left unchecked starts, or, where the change rules reach it first, at the first signature whose
    /// classification it stops; with <see cref="PdfReaderOptions.ThrowOnLimit"/> the validation throws
    /// there (ADR 57).
    /// <para>
    /// A copy of pages weighs against it, for each part it copies — a split, for all of its parts together —, what it reads and decodes to find the resources the pages use
    /// (<see cref="PdfSaveOptions.PruneResources"/>), a fixed cost for each stream, and the resources it lists and
    /// writes again, so that it bounds the time a hostile file takes there: once it is spent, the pages left keep every resource they had,
    /// reported as <see cref="PdfOperationCode.ResourcesKept"/>, and the guard once a part, or once a split, at the content last read.
    /// The analysis of a split by size spends the bound on every measure it makes of a part, and the write leaves behind what
    /// the measures did, no more: once it is spent, the parts keep every resource they had, and are measured with them.
    /// The write has a bound of its own, twice this one. A document of tens of thousands of pages may need it raised.
    /// </para>
    /// <para>
    /// An imposition (<see cref="IPdfImposer"/>) weighs against it, besides, the content pages share, and the areas and the borders links share, each time they are read again, and what any content decodes to past 64 times its
    /// length: past it, the write throws
    /// <see cref="Diagnostics.PdfLimitExceededException"/>, whether limits throw or not, rather than leave a page out.
    /// </para>
    /// <para>
    /// A save that writes marks (<see cref="IPdfStamper"/>) or moves content (<see cref="IPdfPageGeometry"/>) weighs the content it reads again because several pages name it,
    /// what other content decodes to far past the data the file holds for it, and what it writes to answer what each leaves open;
    /// and, apart, the resources and the lists of content streams it writes in each page, which pages may share. What the reader
    /// has to load again for a page, past the objects it keeps, weighs with either. Past the first,
    /// the content left is not read, which is reported as <see cref="PdfOperationCode.ContentUnverified"/> and by the guard once a save; past the second, which no
    /// page can do without, the save throws a <see cref="Diagnostics.PdfLimitExceededException"/>. A document of thousands of pages
    /// that share a heavy background, or of a hundred thousand that share one large dictionary of resources, may need it raised.
    /// The marks and the saves of a document that claims PDF/A weigh, apart too and all together, the output intents that come before PDF/A's and what has to be loaded again to find it, each time they are read,
    /// and throw the same past it; so does a page a stamp draws, for its own document.
    /// </para>
    /// <para>
    /// An enumeration of the annotations of a document (<see cref="IPdfDocument.Annotations"/>) weighs against it what it reads: 64 for each,
    /// their texts by the character and their points; and their JSON, eight times as much, for each annotation that names it. Once it is spent, the annotations left are not
    /// listed, reported once by the guard. What is written weighs four for each byte at least, its indentation included. Apart, and whatever the annotations are read for, each
    /// rich text weighs alone the memory it takes to read it, 16 for each byte past 256 K and 512 for each element or attribute past 256: one that weighs more is read as none. Those an edit reads, which it keeps, weigh 512 and four for each byte together: past it, those left are
    /// read as none. In the JSON, the heaviest weighs besides, once.
    /// The JSON of a document with a few hundred thousand annotations, or whose drawings have millions of points, may need it raised.
    /// </para>
    /// <para>
    /// <c>adpdf fonts</c> weighs what it decodes of the embedded font programs against it: once it is spent, the programs left are not read.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxContentCheckLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxContentCheckLength));
            field = value;
        }
    } = 1024 * 1024 * 1024;

    /// <summary>
    /// Gets how many signed revisions a validation may classify the changes after. Defaults to 100: the corpus's
    /// most signed document, EU DSS's file of 25 signatures in 49 updates, classifies 25, while each classification opens the
    /// revision a signature closes and the newest, and compares their indexes, so that a file of a few hundred kilobytes
    /// with a signed revision every few hundred bytes would make a validation compare for minutes. At
    /// <see cref="int.MaxValue"/> it bounds nothing.
    /// </summary>
    /// <remarks>
    /// The change rules (<c>signature.forbidden-change</c> and <c>signature.unexplained-change</c>) classify the changes
    /// after each revision a signature closes, once a revision whatever the signatures that close it, the oldest first: the
    /// changes after it hold every later change, though not the locks a later signature sets, which are judged only for the
    /// revisions classified. Only a classification that compares two revisions is weighed — not one of
    /// the newest revision, of an encrypted document or of an unreliable history, nor one a call kept. The signatures closing
    /// the revisions past the bound are not judged: the rules say nothing of them, and <c>signature.checked-in-part</c> gives
    /// their count. Reaching it reports <see cref="Diagnostics.PdfDiagnosticCode.LimitSignatureClassification"/>,
    /// once a validation, at the first such signature in the field tree's order, or at the file's start where its position is unknown; with <see cref="PdfReaderOptions.ThrowOnLimit"/> the
    /// validation throws there. A call to <see cref="IPdfDocument.ClassifyChanges"/> is one classification, which the caller
    /// asks for: this bound does not weigh it.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxSignatureClassifications
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxSignatureClassifications));
            field = value;
        }
    } = 100;

    /// <summary>
    /// Gets the most characters a page label is given (<see cref="PdfPageLabels.GetLabel"/>). Defaults to 4,096: a real label
    /// is a prefix and a few digits, while a range numbering from a <c>/St</c> of a few digits in letters or Roman numerals
    /// asks for millions of characters — the label of page 2,000,000,000 is 76,923,077 letters, one <c>M</c> of a Roman numeral
    /// stands for a thousand — which ISO 32000-1 (12.4.2) puts no bound on. At 4,096, letters label up to page 106,496 and
    /// Roman numerals past four million in full.
    /// </summary>
    /// <remarks>
    /// The labels of a document (<see cref="IPdfPageCollection.Labels"/>) are checked when they are read: a range whose
    /// longest label, its prefix and its number together, passes the bound reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitPageLabel"/>, once for each reading, at the first such range, and each
    /// label past it is cut there. A label is held in one string, so a value above the most one holds, 1,073,741,791
    /// characters, is taken as that. Neither a merge nor an edit makes the text of a label: they carry ranges, which this
    /// bound does not weigh.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxPageLabelLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxPageLabelLength));
            field = Math.Min(value, PdfPageLabels.MaxStringLength);
        }
    } = 4096;

    /// <summary>
    /// Gets how many bytes the color profiles of one document may decode to while an operation compares them. Defaults to
    /// 256 MB: an ICC profile runs from a few kilobytes to about 1 MB — the largest of the corpus decodes to 557,168 bytes —
    /// and a device link to a few megabytes, while a file of a few kilobytes can name thousands of profiles that each claim
    /// gigabytes. At <see cref="int.MaxValue"/> it bounds nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An operation that copies pages — a merge (<see cref="IPdfAssembler"/>), an extraction — compares the color profiles it
    /// copies by their decoded bytes, so that one profile written under two encodings is copied once, and output intents
    /// that name it under either are equal. Each encoding decoded whole is decoded once an operation: one stored as it is,
    /// or compressed with Flate alone into zlib data whose checksum agrees, is hashed a piece at a time and never held
    /// whole; any other is decoded whole, then hashed. What every filter produces is weighed against this bound, what the
    /// document's profiles decoded before counted, each decoding also under <see cref="MaxDecodedStreamLength"/>.
    /// </para>
    /// <para>
    /// Once it is spent, each profile of the document left to compare whose encoding the operation has not decoded yet is
    /// compared as encoded, as one whose data is damaged is: two encodings of it no longer compare equal, so that the merge copies both, and output intents that name it under
    /// each may conflict (<see cref="PdfOperationCode.OutputIntentConflict"/>). Reaching it reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitProfileDecode"/>, once a document an operation reads, where the data of
    /// the first profile left lies; a profile that alone decodes past <see cref="MaxDecodedStreamLength"/> reports
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitDecodedStream"/> there instead. With
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> the operation throws there.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxProfileDecodeLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxProfileDecodeLength));
            field = value;
        }
    } = 256 * 1024 * 1024;

    /// <summary>
    /// Gets how many characters a document's outline may hold when it is read as a value (<see cref="IPdfDocument.Outline"/>).
    /// Defaults to 134,217,728, a few hundred megabytes of memory: the outline of a long book holds a few thousand titles of a
    /// few dozen characters, while a file of a few kilobytes can hold gigabytes of them in compressed object streams. At
    /// <see cref="int.MaxValue"/> it bounds nothing a file of less than gigabytes holds.
    /// </summary>
    /// <remarks>
    /// Every item, and every object it leads to, counts, once for each use made of it however many items share it: 16 characters for each
    /// value it holds, and the length of its strings and names. Each item counts for 128 more, and each text decoded — a title, a destination's name,
    /// a file's, a URI — for its length, at each item that has it. Where an item names a destination, what the document names its destinations in counts
    /// too, three characters for each byte of its keys. At the default, some 300,000 items of short titles fit. Past the
    /// bound the outline is read up to the item that passes it, that item and the rest left out, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitOutline"/> is reported, once for each reading. A merge and a
    /// validation walk the outline without reading it as a value, which this bound does not weigh. The links of the pages are bound by it too: what
    /// those of long targets, some two thousand characters or more, hold all together, and what names the destinations.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxOutlineLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxOutlineLength));
            field = value;
        }
    } = 128 * 1024 * 1024;

    /// <summary>
    /// Gets how many characters a portfolio's fields, folders and values may hold when they are read
    /// (<see cref="IPdfDocument.Portfolio"/>). Defaults to 134,217,728, as <see cref="MaxOutlineLength"/> does, and for the
    /// same reason: a portfolio of thousands of members holds a few megabytes of them, while a file of a few kilobytes can
    /// hold gigabytes in compressed object streams. At <see cref="int.MaxValue"/> it bounds nothing a file of less than
    /// gigabytes holds.
    /// </summary>
    /// <remarks>
    /// Each field, each folder and each value of a member counts for 128 characters, and for the length of its texts, once as
    /// they are read and once for each member that gives them, however many share them; each field looked up for a member, and each field members are sorted by,
    /// counts for 16 a member. Past the bound the fields, the folders
    /// or the values left are not read, <see cref="Diagnostics.PdfDiagnosticCode.LimitPortfolio"/> is reported, once for each
    /// reading, and every member is still listed.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxPortfolioLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxPortfolioLength));
            field = value;
        }
    } = 128 * 1024 * 1024;

    /// <summary>
    /// Gets how many pieces of one image file the pages made of it may be put together from. Defaults to 262,144. An image's data
    /// is read where it lies, and a piece is one stretch of the file it lies in, held in memory: a JPEG or JPEG 2000 file is one,
    /// and a few more once its metadata is stripped (<see cref="PdfImageMetadataPolicy.Strip"/>). A TIFF file has one for each
    /// strip or tile, two where the strips are PackBits or share JPEG tables, and eight for each frame; what its pages repeat of
    /// the file, a strip that two frames read otherwise or those tables, counts for
    /// its pieces and one more each 1,024 bytes. Samples the save compresses count for one each 1,024 bytes past sixteen times the
    /// file's length.
    /// </summary>
    /// <remarks>
    /// Reaching it refuses the image, whatever <see cref="PdfReaderOptions.ThrowOnLimit"/> says, since half an image is none:
    /// it throws <see cref="Diagnostics.PdfLimitExceededException"/> under
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitImagePieces"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxImagePieces
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxImagePieces));
            field = value;
        }
    } = 262_144;

    /// <summary>
    /// Gets the most entries of a document the parts of a split read, all parts together, as they are analyzed and again as they
    /// are written. Defaults to 100 million:
    /// each part goes over every field of the form and reads some of the catalog's lists whole, so that a document of 100,000
    /// pages and as many fields, split a page at a time, would be read for hours. At <see cref="int.MaxValue"/> it bounds nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The work is counted in entries: a bookmark, a named destination, a form field or a structure element takes one or two
    /// where it is read, once for all the parts, and a field a quarter each time a part goes over it;
    /// 256 bytes of objects parsed again take one, and so do 64 bytes of metadata, or of the page content a split at blank pages reads, and a kilobyte of data decoded, hashed or
    /// copied, or 64 bytes of compressed data each time they are inflated. A document of 10,000 pages split a page at a time is so allowed about 10,000 a part.
    /// </para>
    /// <para>
    /// Past it <see cref="IPdfSplitter.Analyze"/> or <see cref="IPdfSplitter.Write"/> throws a
    /// <see cref="Diagnostics.PdfLimitExceededException"/> under
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitSplitCatalog"/>, whatever <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// says; the parts written before stay, but for an archive, which is there only once whole. Larger parts, fewer of them,
    /// read the catalog fewer times.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxSplitCatalogEntries
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxSplitCatalogEntries));
            field = value;
        }
    } = 100_000_000;

    /// <summary>
    /// Gets the most values a change of the pages' geometry (<see cref="IPdfPageGeometry"/>) writes again of those the document holds once,
    /// for owners that do not move alike. Defaults to 10 million, about 300 MB, while no document of the corpus writes one. At
    /// <see cref="int.MaxValue"/> it bounds nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Points or resources that annotations or pages share are written once for all those that move alike. A file of a megabyte whose
    /// thousands of pages, each of another size, share one long list would otherwise make gigabytes of it. A value counts for one: a
    /// number of a list, an entry of a dictionary. An object, and a list or a dictionary written in another, counts for eight, besides
    /// what it holds. Each 256 bytes count for one more: those of a long text, or of a stream's data, which take room in the file written
    /// rather than in memory, 2.5 GB at most by default.
    /// </para>
    /// <para>
    /// Past it the change throws a <see cref="Diagnostics.PdfLimitExceededException"/> under
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitGeometryCopies"/>, whatever <see cref="PdfReaderOptions.ThrowOnLimit"/> says, and the
    /// document is as it was.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxGeometryCopies
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxGeometryCopies));
            field = value;
        }
    } = 10_000_000;

    /// <summary>
    /// Gets how many bytes of memory, about, a copy of pages may hold to find the resources they use
    /// (<see cref="PdfSaveOptions.PruneResources"/>), for each part it copies. Defaults to 128 MB, some five hundred times what
    /// the heaviest document of the corpus takes, 245 KB, while a file of a few megabytes can lead a page to forms without
    /// number. At <see cref="int.MaxValue"/> it bounds nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What is held is counted as it is added: for the page at hand, the forms, patterns and fonts it leads to and the resources
    /// they give, a kilobyte or so for each of the first and a few hundred bytes for each of the last, let go with the page, but for the
    /// lists of resources, which the next page may share; for the part, the
    /// numbers of the objects met, a bit each where they follow one another, and the names that content uses and its own
    /// resources do not hold. A valid file reaches it: a page that leads to some sixty thousand forms, each with resources of its own. The one stream being
    /// decoded is bounded by <see cref="MaxDecodedStreamLength"/>, and the time by <see cref="MaxContentCheckLength"/>.
    /// </para>
    /// <para>
    /// Past it, that page and the pages after it from the same part keep every resource they had, reported as
    /// <see cref="PdfOperationCode.ResourcesKept"/>, and <see cref="Diagnostics.PdfDiagnosticCode.LimitResourceSearch"/> is
    /// reported once a part, or once a split, at the content last read; with <see cref="PdfReaderOptions.ThrowOnLimit"/> the
    /// copy throws there. A split by size measures its parts within it as it is analyzed, reported once then too, and writes
    /// them within twice that, to leave behind what the measures did.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxResourceSearchMemory
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxResourceSearchMemory));
            field = value;
        }
    } = 128 * 1024 * 1024;

    /// <summary>
    /// Gets how much of one font program is read, in bytes, once it is decoded: one a document embeds, or a font file, all the faces of a collection
    /// together. Defaults to 64 MB, some three times the largest single face in common use, while a collection of East Asian faces can hold more.
    /// </summary>
    /// <remarks>
    /// Each table is read as far as the bound, one that starts past it as if it were empty, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitFontLength"/> is reported. A font registry leaves out a face whose directory, <c>head</c>,
    /// <c>hhea</c>, <c>maxp</c>, <c>hmtx</c>, <c>loca</c> or <c>OS/2</c> the bound cuts, or whose outlines all lie past it. A face whose first twelve bytes are not within it is refused with a
    /// <see cref="Diagnostics.PdfLimitExceededException"/>, and so is a web font, WOFF 1.0 or 2.0, that is longer than it or decodes to more.
    /// A value above <see cref="Array.MaxLength"/> is taken as that length. A subset of the font writes as much at most, and never more than 1 GB, of
    /// glyphs composed of others or repeated for other texts.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxFontLength { get; init => field = Length(value); } = 64 * 1024 * 1024;

    /// <summary>
    /// Gets how many operators the charstring of one glyph of a CFF font may execute, those of its subroutines and of the glyphs it is composed of
    /// counted. Defaults to 65,536, hundreds of times what a glyph in use takes: the format bounds how deep subroutines nest, not how often each
    /// is called.
    /// </summary>
    /// <remarks>
    /// Past it the glyph is taken as empty, with the width read so far, and <see cref="Diagnostics.PdfDiagnosticCode.LimitCharstringOperations"/>
    /// is reported. The glyphs of one subset run together a kilobyte at most for each such operator, besides the font's length: past it one composed
    /// of others is drawn empty, and reported as well.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxCharstringOperations
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxCharstringOperations));
            field = value;
        }
    } = 65_536;

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfReaderLimitsBuilder CreateBuilder() => new(new PdfReaderLimits());

    /// <summary>Gives a builder that starts from these limits, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfReaderLimitsBuilder ToBuilder() => new(this);

    private static int Length(int value, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, property);
        return Math.Min(value, Array.MaxLength);
    }
}
