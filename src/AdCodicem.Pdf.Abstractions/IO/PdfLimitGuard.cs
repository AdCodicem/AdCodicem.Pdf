using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// The guards one document is read under, and what reaching one does: a warning that names the property
/// to raise, or, when the document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>, an exception.
/// </summary>
/// <remarks>
/// Streams read from the document carry it, so that one decoded long after opening keeps its document's
/// settings; a stream built in memory decodes under <see cref="Default"/>.
/// </remarks>
/// <param name="limits">The bounds.</param>
/// <param name="throwOnLimit">Whether reaching one throws rather than warns.</param>
/// <param name="documentDiagnostics">
/// Where an operation reports when it was given nowhere to report: a stream read from the document and decoded
/// without diagnostics reports there what decoding met — a guard reached, damaged data.
/// </param>
/// <param name="decoded">What counts the document's decodings, for the guards made of another document's; null to start a count.</param>
internal sealed class PdfLimitGuard(PdfReaderLimits limits, bool throwOnLimit, PdfDiagnostics? documentDiagnostics = null, PdfLimitGuard.DecodingCount? decoded = null)
{
    private readonly DecodingCount? _decoded = decoded ?? (documentDiagnostics is null ? null : new DecodingCount());

    /// <summary>The guards in force when a document supplies none: the default bounds, reported as warnings.</summary>
    public static PdfLimitGuard Default { get; } = new(PdfReaderLimits.Default, throwOnLimit: false);

    /// <summary>
    /// Gets where what an operation meets is reported when it was given nowhere to report: the diagnostics of
    /// the document the guard belongs to, or null for a stream built in memory.
    /// </summary>
    public PdfDiagnostics? DocumentDiagnostics => documentDiagnostics;

    /// <summary>Gets a value indicating whether reaching a guard throws rather than warns.</summary>
    public bool ThrowsOnLimit => throwOnLimit;

    /// <summary>
    /// Gets what the decodings of the document's streams since it was opened took, in bytes read and produced by every filter, each
    /// reading of deflate data counted: what a split weighs (<see cref="PdfReaderLimits.MaxSplitCatalogEntries"/>). Zero for a stream built in memory.
    /// </summary>
    public long Decoded => _decoded?.Bytes ?? 0;

    /// <summary>Gets what counts the work of the document's decodings into <see cref="Decoded"/>; null for a stream built in memory.</summary>
    public DecodingCount? Decodings => _decoded;

    /// <summary>
    /// Gives the guards at the same bounds, which neither throw nor report anywhere but where an operation is told to: for a
    /// decoding made apart to learn whether it reaches one.
    /// </summary>
    /// <param name="count">What counts the decoding, for a stream built in memory, which has none; the document's own by default.</param>
    public PdfLimitGuard Apart(DecodingCount? count = null) => new(limits, throwOnLimit: false, decoded: count ?? _decoded);

    /// <summary>
    /// Gives the guards <see cref="Apart"/> gives, a filter's output bounded by <paramref name="maxDecodedLength"/> where that
    /// is below <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>: for a decoding its caller budgets.
    /// </summary>
    public PdfLimitGuard Within(int maxDecodedLength) =>
        new(limits with { MaxDecodedStreamLength = Math.Min(limits.MaxDecodedStreamLength, maxDecodedLength) }, throwOnLimit: false, decoded: _decoded);

    /// <summary>Gets the bound <paramref name="limit"/> stands at.</summary>
    public int Bound(PdfLimit limit) => limit switch
    {
        PdfLimit.DecodedStream => limits.MaxDecodedStreamLength,
        PdfLimit.StreamLength => limits.MaxStreamLength,
        PdfLimit.Object => limits.MaxObjectLength,
        PdfLimit.XRefSectionLength => limits.MaxXRefSectionLength,
        PdfLimit.XRefSectionCount => limits.MaxXRefSectionCount,
        PdfLimit.IndexEntries => limits.MaxIndexEntries,
        PdfLimit.FilterChain => limits.MaxFilterChainLength,
        PdfLimit.RebuildReads => limits.MaxRebuildReadPasses,
        PdfLimit.ObjectStreamDecodes => limits.MaxObjectStreamDecodePasses,
        PdfLimit.NestingDepth => limits.MaxNestingDepth,
        PdfLimit.NestedLoads => limits.MaxNestedLoads,
        PdfLimit.ContentCheck => limits.MaxContentCheckLength,
        PdfLimit.SignatureClassifications => limits.MaxSignatureClassifications,
        PdfLimit.PageLabelLength => limits.MaxPageLabelLength,
        PdfLimit.OutlineLength => limits.MaxOutlineLength,
        PdfLimit.PortfolioLength => limits.MaxPortfolioLength,
        PdfLimit.ProfileDecode => limits.MaxProfileDecodeLength,
        PdfLimit.ImagePieces => limits.MaxImagePieces,
        PdfLimit.SplitCatalog => limits.MaxSplitCatalogEntries,
        PdfLimit.GeometryCopies => limits.MaxGeometryCopies,
        PdfLimit.ResourceSearch => limits.MaxResourceSearchMemory,
        PdfLimit.FontLength => limits.MaxFontLength,
        PdfLimit.CharstringOperations => limits.MaxCharstringOperations,
        _ => limits.MaxTrailerLength,
    };

    /// <summary>
    /// Reports that <paramref name="limit"/> was reached: a warning under its code, whose message is
    /// <paramref name="what"/> followed by the property that lifts it, or the exception the document asked for.
    /// The warning goes to <paramref name="diagnostics"/>, or to the document's when none are given.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>.</exception>
    public void Reach(PdfLimit limit, PdfDiagnostics? diagnostics, string what, long position)
    {
        var message = Describe(limit, what);
        ThrowIfAsked(limit, message, position);
        (diagnostics ?? documentDiagnostics)?.ReachLimit(Code(limit), message, position);
    }

    /// <summary>
    /// Reports that <paramref name="limit"/> was reached, as <see cref="Reach(PdfLimit, PdfDiagnostics?, string, long)"/> does,
    /// to the document's diagnostics.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>.</exception>
    public void Reach(PdfLimit limit, string what, long position) => Reach(limit, documentDiagnostics, what, position);

    /// <summary>
    /// Gives the message that <paramref name="limit"/>'s report makes: <paramref name="what"/> followed by the property that
    /// lifts it, or by its standing at the most the reader can hold.
    /// </summary>
    public string Describe(PdfLimit limit, string what)
    {
        var name = Name(limit);
        var ceiling = limit is PdfLimit.XRefSectionCount or PdfLimit.IndexEntries or PdfLimit.FilterChain or PdfLimit.RebuildReads
            or PdfLimit.ObjectStreamDecodes or PdfLimit.NestingDepth or PdfLimit.NestedLoads or PdfLimit.ContentCheck
            or PdfLimit.SignatureClassifications or PdfLimit.ProfileDecode or PdfLimit.OutlineLength or PdfLimit.PortfolioLength
            or PdfLimit.ImagePieces or PdfLimit.SplitCatalog or PdfLimit.ResourceSearch or PdfLimit.CharstringOperations
            or PdfLimit.GeometryCopies
            ? int.MaxValue
            : limit == PdfLimit.PageLabelLength ? PdfPageLabels.MaxStringLength : Array.MaxLength;
        return Bound(limit) >= ceiling
            ? $"{what} PdfReaderLimits.{name} is already at the most the reader can hold."
            : $"{what} Raise PdfReaderLimits.{name} to read past it.";
    }

    /// <summary>
    /// Gives the message that the report of the thread's stack, cutting what <paramref name="what"/> says before a nesting
    /// guard did, makes: the remedy is a thread with a larger stack.
    /// </summary>
    public static string DescribeStack(string what) =>
        $"{what} The thread's stack had no room for more; read the document from a thread with a larger stack.";

    /// <summary>
    /// Throws, where the document asked for it, the exception of <paramref name="limit"/> reached with
    /// <paramref name="message"/>, a message <see cref="Describe"/> or <see cref="DescribeStack"/> made; does nothing
    /// otherwise.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>.</exception>
    public void ThrowIfAsked(PdfLimit limit, string message, long position)
    {
        if (throwOnLimit)
        {
            throw new PdfLimitExceededException(Code(limit), Name(limit), Bound(limit), message, position);
        }
    }

    /// <summary>
    /// Gives the exception of <paramref name="limit"/> reached by an operation that cannot go on past it — a save, which would
    /// write what a read the guard cut gave in place of what the file holds —, whatever the document asked for: its message
    /// is <paramref name="what"/> followed by the property that lifts it.
    /// </summary>
    public PdfLimitExceededException Refusal(PdfLimit limit, string what) =>
        new(Code(limit), Name(limit), Bound(limit), Describe(limit, what));

    /// <summary>
    /// Reports that the thread's stack stopped a nesting <paramref name="limit"/> bounds before the bound did: a warning under
    /// the guard's code, whose message is <paramref name="what"/> followed by the remedy, a thread with a larger stack, or the
    /// exception the document asked for.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>.</exception>
    public void ReachStack(PdfLimit limit, PdfDiagnostics? diagnostics, string what, long position)
    {
        var message = DescribeStack(what);
        ThrowIfAsked(limit, message, position);
        (diagnostics ?? documentDiagnostics)?.ReachLimit(Code(limit), message, position);
    }

    /// <summary>
    /// Says what <see cref="PdfReaderLimits.MaxStreamLength"/> did to a stream's data it cut, as its report starts: the
    /// reader's report, once for the stream, and decoding's, in diagnostics a caller passes of its own.
    /// </summary>
    public string DescribeStreamLengthCut() =>
        $"A stream's data runs past {FormatLength(Bound(PdfLimit.StreamLength))}; only what lies within it was read.";

    /// <summary>
    /// Writes a length the way a message states a bound: a whole number of megabytes or kilobytes in that unit, any other
    /// length in bytes, its digits ungrouped as every count's are (<see cref="CountText"/>): <c>256 MB</c>, <c>64 KB</c>,
    /// <c>1000 bytes</c>, <c>1 byte</c>.
    /// </summary>
    public static string FormatLength(int length) => length switch
    {
        > 0 when length % (1024 * 1024) == 0 => string.Create(CultureInfo.InvariantCulture, $"{length / (1024 * 1024)} MB"),
        > 0 when length % 1024 == 0 => string.Create(CultureInfo.InvariantCulture, $"{length / 1024} KB"),
        _ => CountText.Bytes(length),
    };

    private static PdfDiagnosticCode Code(PdfLimit limit) => limit switch
    {
        PdfLimit.DecodedStream => PdfDiagnosticCode.LimitDecodedStream,
        PdfLimit.StreamLength => PdfDiagnosticCode.LimitStreamLength,
        PdfLimit.Object => PdfDiagnosticCode.LimitObject,
        PdfLimit.XRefSectionLength => PdfDiagnosticCode.LimitXRefSectionLength,
        PdfLimit.XRefSectionCount => PdfDiagnosticCode.LimitXRefSectionCount,
        PdfLimit.IndexEntries => PdfDiagnosticCode.LimitIndexEntries,
        PdfLimit.FilterChain => PdfDiagnosticCode.LimitFilterChain,
        PdfLimit.RebuildReads => PdfDiagnosticCode.LimitRebuildReads,
        PdfLimit.ObjectStreamDecodes => PdfDiagnosticCode.LimitObjectStreamDecodes,
        PdfLimit.NestingDepth => PdfDiagnosticCode.LimitNestingDepth,
        PdfLimit.NestedLoads => PdfDiagnosticCode.LimitNestedLoads,
        PdfLimit.ContentCheck => PdfDiagnosticCode.LimitContentCheck,
        PdfLimit.SignatureClassifications => PdfDiagnosticCode.LimitSignatureClassification,
        PdfLimit.PageLabelLength => PdfDiagnosticCode.LimitPageLabel,
        PdfLimit.OutlineLength => PdfDiagnosticCode.LimitOutline,
        PdfLimit.PortfolioLength => PdfDiagnosticCode.LimitPortfolio,
        PdfLimit.ProfileDecode => PdfDiagnosticCode.LimitProfileDecode,
        PdfLimit.ImagePieces => PdfDiagnosticCode.LimitImagePieces,
        PdfLimit.SplitCatalog => PdfDiagnosticCode.LimitSplitCatalog,
        PdfLimit.GeometryCopies => PdfDiagnosticCode.LimitGeometryCopies,
        PdfLimit.ResourceSearch => PdfDiagnosticCode.LimitResourceSearch,
        PdfLimit.FontLength => PdfDiagnosticCode.LimitFontLength,
        PdfLimit.CharstringOperations => PdfDiagnosticCode.LimitCharstringOperations,
        _ => PdfDiagnosticCode.LimitTrailer,
    };

    private static string Name(PdfLimit limit) => limit switch
    {
        PdfLimit.DecodedStream => nameof(PdfReaderLimits.MaxDecodedStreamLength),
        PdfLimit.StreamLength => nameof(PdfReaderLimits.MaxStreamLength),
        PdfLimit.Object => nameof(PdfReaderLimits.MaxObjectLength),
        PdfLimit.XRefSectionLength => nameof(PdfReaderLimits.MaxXRefSectionLength),
        PdfLimit.XRefSectionCount => nameof(PdfReaderLimits.MaxXRefSectionCount),
        PdfLimit.IndexEntries => nameof(PdfReaderLimits.MaxIndexEntries),
        PdfLimit.FilterChain => nameof(PdfReaderLimits.MaxFilterChainLength),
        PdfLimit.RebuildReads => nameof(PdfReaderLimits.MaxRebuildReadPasses),
        PdfLimit.ObjectStreamDecodes => nameof(PdfReaderLimits.MaxObjectStreamDecodePasses),
        PdfLimit.NestingDepth => nameof(PdfReaderLimits.MaxNestingDepth),
        PdfLimit.NestedLoads => nameof(PdfReaderLimits.MaxNestedLoads),
        PdfLimit.ContentCheck => nameof(PdfReaderLimits.MaxContentCheckLength),
        PdfLimit.SignatureClassifications => nameof(PdfReaderLimits.MaxSignatureClassifications),
        PdfLimit.PageLabelLength => nameof(PdfReaderLimits.MaxPageLabelLength),
        PdfLimit.OutlineLength => nameof(PdfReaderLimits.MaxOutlineLength),
        PdfLimit.PortfolioLength => nameof(PdfReaderLimits.MaxPortfolioLength),
        PdfLimit.ProfileDecode => nameof(PdfReaderLimits.MaxProfileDecodeLength),
        PdfLimit.ImagePieces => nameof(PdfReaderLimits.MaxImagePieces),
        PdfLimit.SplitCatalog => nameof(PdfReaderLimits.MaxSplitCatalogEntries),
        PdfLimit.GeometryCopies => nameof(PdfReaderLimits.MaxGeometryCopies),
        PdfLimit.ResourceSearch => nameof(PdfReaderLimits.MaxResourceSearchMemory),
        PdfLimit.FontLength => nameof(PdfReaderLimits.MaxFontLength),
        PdfLimit.CharstringOperations => nameof(PdfReaderLimits.MaxCharstringOperations),
        _ => nameof(PdfReaderLimits.MaxTrailerLength),
    };

    /// <summary>The count of a document's decodings, which the guards made of its own share.</summary>
    internal sealed class DecodingCount
    {
        /// <summary>
        /// What a byte the inflater reads weighs beside one it produces: a block of deflate data that produces nothing has its
        /// code tables built all the same, some fifty nanoseconds a byte read, as measured.
        /// </summary>
        internal const int InflatedWeight = 16;

        /// <summary>
        /// What a reading of deflate data weighs whatever its length, as so many bytes: an inflater set up, and the exception it
        /// throws at a fault, about as long as inflating a few kilobytes, as measured.
        /// </summary>
        internal const int InflaterWeight = 4096;

        /// <summary>Gets the bytes counted.</summary>
        public long Bytes { get; private set; }

        /// <summary>Gets the bytes every reading of deflate data took and gave, unweighed.</summary>
        public long Inflated { get; private set; }

        /// <summary>
        /// Gets what the readings of deflate data took and gave beyond the first of each: damaged data read again, and the search for an
        /// end-of-line edit that repairs it.
        /// </summary>
        public long Repeated { get; private set; }

        /// <summary>Counts <paramref name="length"/> bytes read or produced.</summary>
        public void Add(long length) => Bytes += length;

        /// <summary>Counts a reading of deflate data: the <paramref name="read"/> bytes it took, and the <paramref name="produced"/> it gave.</summary>
        public void AddInflated(long read, long produced)
        {
            Bytes += WeighInflated(read, produced);
            Inflated += read + produced;
        }

        /// <summary>Counts <paramref name="length"/> bytes as read or given again; less than none, where a reading stopped early, as none.</summary>
        public void AddRepeated(long length) => Repeated += Math.Max(0, length);

        /// <summary>Gives what a reading of deflate data weighs, in bytes.</summary>
        internal static long WeighInflated(long read, long produced) => InflaterWeight + (read * InflatedWeight) + produced;
    }
}
