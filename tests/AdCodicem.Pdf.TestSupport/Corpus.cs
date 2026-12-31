using System.Text.Json;
using System.Text.Json.Serialization;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>What the manifest says about one corpus document.</summary>
/// <remarks>A misspelled expectation fails loading rather than being ignored, and so never passes by default.</remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusExpectation
{
    /// <summary>Page count, established by an independent tool, or null when nothing is recoverable.</summary>
    public int? Pages { get; init; }

    /// <summary>Whether the file is well formed: a clean document must produce no repair and no warning.</summary>
    public bool Clean { get; init; } = true;

    /// <summary>Whether the reader is expected to rebuild the cross-reference index.</summary>
    public bool IndexRebuilt { get; init; }

    /// <summary>
    /// Whether a document catalog can be recovered at all. False only when no object in the file is one and
    /// the independent tool finds none either: the reader must then open the file and hand back no catalog
    /// rather than invent one.
    /// </summary>
    public bool CatalogRecoverable { get; init; } = true;

    /// <summary>
    /// Whether the catalog's <c>/Pages</c> names no page tree the reader reads, the file holding pages outside it: a save
    /// writes no page and says so (<c>write.pages-lost</c>), and only a repair gathers them (#869).
    /// </summary>
    public bool PagesLost { get; init; }

    /// <summary>Diagnostic codes the reader must report for this document.</summary>
    public string[] RequiredDiagnostics { get; init; } = [];

    /// <summary>
    /// The validation rules that report on this document, by identifier, under the default profile (M02) —
    /// exactly these, no more and no fewer. Left out, none: a sound document earns no finding.
    /// </summary>
    /// <remarks>
    /// Established from the file, never from the validator: a search of its last bytes for
    /// <c>file.eof-missing</c>, the referee's report or the file's documented damage for the rules that follow.
    /// </remarks>
    public string[] Findings { get; init; } = [];

    /// <summary>
    /// Whether <c>qpdf --check</c> finds nothing wrong with the file.
    /// </summary>
    /// <remarks>
    /// Recorded per document by running that exact command when the corpus is built, never inferred.
    /// Damage and rejection are not the same thing: junk before the header shifts every offset, and qpdf
    /// adjusts to it without a word — while an encrypted document it has no password for is refused
    /// although nothing is wrong with it.
    /// </remarks>
    public bool? RefereeCheckSucceeds { get; init; }

    /// <summary>Whether the document is encrypted, and with which password.</summary>
    public bool Encrypted { get; init; }

    public string? Password { get; init; }

    /// <summary>Text that extraction must find, once extraction exists (M15).</summary>
    public string[]? TextContains { get; init; }

    /// <summary>Embedded files the document carries (M15).</summary>
    public string[]? Attachments { get; init; }

    /// <summary>Interactive form fields the document declares (M16).</summary>
    public string[]? FormFields { get; init; }

    /// <summary>How many annotations of each subtype the pages list, as pikepdf finds them (M11); null where they list none.</summary>
    public Dictionary<string, int>? Annotations { get; init; }

    /// <summary>
    /// The document's layers, in the order it declares them, as pikepdf lists them, each with whether the default configuration shows it (M11); null where it has
    /// none.
    /// </summary>
    public CorpusLayer[]? Layers { get; init; }

    /// <summary>
    /// The label of each page, in page order, as qpdf's <c>--json</c> gives it (M06); null where the document has no
    /// <c>/PageLabels</c> tree.
    /// </summary>
    public string[]? PageLabels { get; init; }

    /// <summary>False for image-only documents, which must report no text rather than noise (M15).</summary>
    public bool? HasExtractableText { get; init; }

    /// <summary>The conformance level the document claims, to be verified once the conformance profiles exist (M20).</summary>
    public string? ClaimsConformance { get; init; }

    /// <summary>Whether an independent validator (veraPDF) upholds the claimed conformance level (M20).</summary>
    public bool? ConformanceValid { get; init; }

    /// <summary>The number of revisions pyHanko counts (<c>XRefCache.total_revisions</c>), from M04.</summary>
    /// <remarks>Where the library counts otherwise, <see cref="RevisionsDisagreement"/> says what and why.</remarks>
    public int? Revisions { get; init; }

    /// <summary>Where the library's count of revisions differs from pyHanko's, and why.</summary>
    public CorpusRevisionsDisagreement? RevisionsDisagreement { get; init; }

    /// <summary>Why pyHanko counts no revision: the error it gives on the file.</summary>
    public string? RevisionsNotCounted { get; init; }

    /// <summary>
    /// Every signature pyHanko finds, in signing order, then the usage-rights signatures it does not enumerate; null
    /// when there is none, or when pyHanko cannot list them (<see cref="SignaturesNotListed"/>).
    /// </summary>
    public CorpusSignature[]? Signatures { get; init; }

    /// <summary>Why pyHanko cannot list the signatures: the error it gives reading the catalog, or the file.</summary>
    public string? SignaturesNotListed { get; init; }

    /// <summary>The number of revisions the library must report: pyHanko's, unless a disagreement says otherwise.</summary>
    [JsonIgnore]
    public int? ExpectedRevisions => RevisionsDisagreement?.Revisions ?? Revisions;

    /// <summary>What Pillow reads in an image file (M07); null for any other format.</summary>
    public CorpusImage? Image { get; init; }

    /// <summary>What an XML invoice is, and KoSIT's verdict on it (M14); null for any other format.</summary>
    public CorpusInvoice? Invoice { get; init; }

    /// <summary>The form data of an FDF or XFDF file (M16); null for any other format.</summary>
    public CorpusExchange? Exchange { get; init; }

    /// <summary>What a message holds (M18); null for any other format.</summary>
    public CorpusMessage? Message { get; init; }

    /// <summary>What a Word document holds (M31); null for any other format.</summary>
    public CorpusDocx? Docx { get; init; }

    /// <summary>
    /// Why the library cannot yet meet this document's expectations, and the milestone that will: the
    /// acceptance tests skip the document with this reason instead of failing.
    /// </summary>
    /// <remarks>
    /// A known gap is written down where the next session will read it — never deleted, never silent
    /// (docs/corpus.md). The expectations themselves stay as the independent tool established them; only
    /// the assertion waits for the milestone.
    /// </remarks>
    public string? Unsupported { get; init; }

    /// <summary>
    /// The acceptance tests <see cref="Unsupported"/> concerns, by method name; null when it concerns every one.
    /// </summary>
    /// <remarks>
    /// A reason that holds for one test holds the document out of that test alone: the others still assert
    /// every expectation, so that no document is skipped where nothing excuses it.
    /// </remarks>
    public string[]? UnsupportedTests { get; init; }

    /// <summary>Whether <paramref name="test"/>, an acceptance test's method name, skips the document.</summary>
    public bool IsUnsupportedIn(string test) =>
        Unsupported is not null && (UnsupportedTests is null || UnsupportedTests.Contains(test, StringComparer.Ordinal));
}

/// <summary>One layer of a document, as a referee lists it.</summary>
/// <param name="Name">Its name; empty where the file gives none.</param>
/// <param name="Shown">Whether the default configuration shows it when the document is opened.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusLayer(string Name, bool Shown);

/// <summary>
/// The reader's guards a corpus document is opened with, where it is valid and exceeds a default (ADR 34):
/// each property left out keeps the default of the property of <c>PdfReaderLimits</c> it is named after.
/// </summary>
/// <remarks>
/// Not an expectation: <see cref="CorpusDocument.Expect"/> holds what an independent tool established, and a
/// raised limit is a setting chosen for the document. A misspelled limit fails loading rather than being ignored.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorpusReaderLimits
{
    /// <summary>What one stream may decode to, in bytes.</summary>
    public int? MaxDecodedStreamLength { get; init; }

    /// <summary>The most of one stream's encoded data read at once, in bytes.</summary>
    public int? MaxStreamLength { get; init; }

    /// <summary>The longest object, the data of a stream aside, in bytes.</summary>
    public int? MaxObjectLength { get; init; }

    /// <summary>The longest classic cross-reference section, in bytes.</summary>
    public int? MaxXRefSectionLength { get; init; }

    /// <summary>The most cross-reference sections in a chain.</summary>
    public int? MaxXRefSectionCount { get; init; }

    /// <summary>The longest trailer, in bytes.</summary>
    public int? MaxTrailerLength { get; init; }

    /// <summary>The most object numbers the index holds.</summary>
    public int? MaxIndexEntries { get; init; }

    /// <summary>The most filters a stream's data passes through.</summary>
    public int? MaxFilterChainLength { get; init; }

    /// <summary>How many times the length of the file a rebuild may read to confirm streams' lengths.</summary>
    public int? MaxRebuildReadPasses { get; init; }

    /// <summary>
    /// How many times what one of the library's walks first decoded of the object streams it may decode again of those the
    /// reader let go.
    /// </summary>
    public int? MaxObjectStreamDecodePasses { get; init; }

    /// <summary>How deeply one object may nest its arrays and dictionaries.</summary>
    public int? MaxNestingDepth { get; init; }

    /// <summary>How many objects may be loaded while loading another.</summary>
    public int? MaxNestedLoads { get; init; }

    /// <summary>How many bytes a validation's content rules may read and decode across the document.</summary>
    public int? MaxContentCheckLength { get; init; }

    /// <summary>How many signed revisions a validation may classify the changes after.</summary>
    public int? MaxSignatureClassifications { get; init; }

    /// <summary>The most characters a page label is given.</summary>
    public int? MaxPageLabelLength { get; init; }

    /// <summary>How many bytes the document's color profiles may decode to while an operation compares them.</summary>
    public int? MaxProfileDecodeLength { get; init; }

    /// <summary>How many characters the document's outline may hold when it is read as a value.</summary>
    public int? MaxOutlineLength { get; init; }

    /// <summary>How many characters the portfolio's fields, folders and values may hold when they are read.</summary>
    public int? MaxPortfolioLength { get; init; }

    /// <summary>How many pieces of an image file one stream of the page made of it may be put together from.</summary>
    public int? MaxImagePieces { get; init; }

    /// <summary>How many entries of the document's catalog the parts of a split may read, all together.</summary>
    public int? MaxSplitCatalogEntries { get; init; }

    /// <summary>How many values a change of the pages' geometry may write again of what the document holds once.</summary>
    public int? MaxGeometryCopies { get; init; }

    /// <summary>How many bytes of memory a copy of pages may hold to find the resources they use.</summary>
    public int? MaxResourceSearchMemory { get; init; }

    /// <summary>How many bytes of a font program are read.</summary>
    public int? MaxFontLength { get; init; }

    /// <summary>How many operators the charstring of one glyph executes.</summary>
    public int? MaxCharstringOperations { get; init; }
}

/// <summary>One entry of the corpus manifest.</summary>
public sealed record CorpusDocument
{
    public required string File { get; init; }

    /// <summary>What the file is: a key of <see cref="Corpus.Extensions"/>, <c>pdf</c> when the entry names none.</summary>
    public string Format { get; init; } = Corpus.Pdf;

    public required string Title { get; init; }

    public string UseCase { get; init; } = "unknown";

    public string Producer { get; init; } = "unknown";

    public string Origin { get; init; } = "generated";

    public string License { get; init; } = "unknown";

    /// <summary>The document a derived variant comes from, and the transformation that makes it; null for any other.</summary>
    public CorpusDerivation? DerivedFrom { get; init; }

    public string[] Features { get; init; } = [];

    /// <summary>
    /// The limits the document is opened with, or null for the defaults: a valid document that exceeds a
    /// default is read under a raised one, rather than skipped (ADR 34).
    /// </summary>
    public CorpusReaderLimits? ReaderLimits { get; init; }

    public CorpusExpectation Expect { get; init; } = new();

    [JsonIgnore]
    public string Name => System.IO.Path.GetFileName(File);
}

/// <summary>
/// The corpus of real documents, as described by its manifest.
/// </summary>
/// <remarks>
/// Tests read the manifest rather than hard-coding file names, so adding a document to the corpus adds it
/// to every acceptance test at once — and a document nobody asserts anything about cannot hide in the tree.
/// The manifest describes files of other formats too (docs/corpus.md): <see cref="Documents"/>, and every list drawn from
/// it, holds the PDF files alone, so that a test that opens a document never meets one; <see cref="Files"/> holds them all.
/// </remarks>
public static class Corpus
{
    /// <summary>The format of an entry that names none.</summary>
    public const string Pdf = "pdf";

    /// <summary>The extensions a file of each format has, as the schema and <c>fetch_remote.py</c> hold them.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Extensions = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [Pdf] = [".pdf"],
        ["jpeg"] = [".jpg", ".jpeg"],
        ["png"] = [".png"],
        ["tiff"] = [".tif", ".tiff"],
        ["jp2"] = [".jp2", ".j2k", ".jpx"],
        ["xml"] = [".xml"],
        ["fdf"] = [".fdf"],
        ["xfdf"] = [".xfdf"],
        ["eml"] = [".eml"],
        ["msg"] = [".msg"],
        ["docx"] = [".docx"],
    };

    private static readonly Lazy<(string Root, IReadOnlyList<CorpusDocument> Files, IReadOnlyList<CorpusDocument> Documents)> Loaded = new(Load);

    private static readonly JsonSerializerOptions ManifestOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Gets the corpus directory.</summary>
    public static string Root => Loaded.Value.Root;

    /// <summary>Gets every file described by the manifest, whatever its format.</summary>
    public static IReadOnlyList<CorpusDocument> Files => Loaded.Value.Files;

    /// <summary>Gets every PDF document described by the manifest.</summary>
    public static IReadOnlyList<CorpusDocument> Documents => Loaded.Value.Documents;

    /// <summary>Gets the relative path of every PDF document, for use as test data.</summary>
    public static IReadOnlyList<string> Paths => [.. Documents.Select(document => document.File)];

    /// <summary>Gets the paths of the PDF documents matching a predicate.</summary>
    public static IReadOnlyList<string> PathsWhere(Func<CorpusDocument, bool> predicate) =>
        [.. Documents.Where(predicate).Select(document => document.File)];

    /// <summary>
    /// Gets the paths of the remote documents fetched for this run that hold a signature over a byte range — a feature
    /// <c>signed-*</c> — and not encrypted: what an incremental update must leave covered, on the nightly job alone (ADR 32).
    /// A document recorded as unsupported is among them; each test skips it only where its reason names that test.
    /// </summary>
    public static IReadOnlyList<string> RemoteSigned =>
        PathsWhere(document => document.Origin == "remote" && !document.Expect.Encrypted
            && document.Features.Any(feature => feature.StartsWith("signed-", StringComparison.Ordinal)));

    /// <summary>
    /// Gets the signatures pyHanko lists in <paramref name="document"/>: its own, or, for a damaged twin that appends to the
    /// original it is derived from after that original's signatures — the feature <c>damage-after-signature</c> —, the
    /// original's, which pyHanko lists in the bytes the twin starts with where it cannot read the twin itself. Null where
    /// the manifest records none.
    /// </summary>
    /// <remarks>
    /// What a test holds a signed document to rests on the manifest, never on the library's own discovery: a regression of
    /// that discovery would otherwise take the document out of every test that a signature changes the course of.
    /// </remarks>
    public static CorpusSignature[]? SignaturesOf(CorpusDocument document) =>
        document.Expect.Signatures
        ?? (document.Features.Contains("damage-after-signature") && document.DerivedFrom is { } derived ? Get(derived.File).Expect.Signatures : null);

    /// <summary>
    /// Whether the manifest records, among <paramref name="document"/>'s signatures (<see cref="SignaturesOf"/>), a
    /// certification's DocMDP permission or a field lock: what M04's write guard protects, so that a change it covers is
    /// written only where the caller insists.
    /// </summary>
    public static bool Locks(CorpusDocument document) =>
        SignaturesOf(document) is { } signatures && signatures.Any(signature => signature.DocMdp is not null || signature.FieldMdp is not null);

    /// <summary>Returns the manifest entry for a relative path, whatever its format.</summary>
    public static CorpusDocument Get(string file) =>
        Files.FirstOrDefault(document => document.File == file)
        ?? throw new InvalidOperationException($"'{file}' is not in the corpus manifest.");

    /// <summary>Returns the absolute path of a corpus document.</summary>
    /// <remarks>
    /// A manifest entry names a document relative to the corpus root. An entry that is rooted, or that
    /// climbs out of the corpus, is refused rather than followed: a private manifest is hand-written and
    /// the tests open whatever it names.
    /// </remarks>
    public static string PathOf(string file) => Resolve(Root, file);

    /// <summary>Reads a corpus document.</summary>
    public static byte[] Read(string file) => System.IO.File.ReadAllBytes(PathOf(file));

    /// <summary>Reads the entries of a manifest, as the corpus is loaded: every format, fetched or not.</summary>
    public static List<CorpusDocument> Parse(Stream manifest)
    {
        using var json = JsonDocument.Parse(manifest);
        return json.RootElement.GetProperty("documents").Deserialize<List<CorpusDocument>>(ManifestOptions)
            ?? throw new InvalidOperationException("The corpus manifest has no documents.");
    }

    /// <summary>Gets the PDF files among <paramref name="files"/>: what every test that opens a document reads.</summary>
    public static IReadOnlyList<CorpusDocument> PdfAmong(IEnumerable<CorpusDocument> files) =>
        [.. files.Where(file => file.Format == Pdf)];

    private static (string, IReadOnlyList<CorpusDocument>, IReadOnlyList<CorpusDocument>) Load()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = System.IO.Path.Combine(directory.FullName, "tests", "corpus", "manifest.json");
            if (System.IO.File.Exists(candidate))
            {
                var root = System.IO.Path.GetDirectoryName(candidate)!;
                var files = ReadManifest(candidate);

                // Documents we may use but not redistribute (origin "remote") are fetched on demand into
                // tests/corpus/remote/, which git ignores (ADR 32). Only those actually fetched join the
                // corpus, so a run without the network tests exactly what is committed.
                files.RemoveAll(document =>
                    document.Origin == "remote" && !System.IO.File.Exists(Resolve(root, document.File)));

                // An optional private manifest lets a team test against confidential documents without
                // committing them: tests/corpus/private/ and private.json are ignored by git, and
                // everything simply runs on the public corpus when they are absent.
                var privateManifest = System.IO.Path.Combine(root, "private.json");
                if (System.IO.File.Exists(privateManifest))
                {
                    files.AddRange(ReadManifest(privateManifest));
                }

                return (root, files, PdfAmong(files));
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "tests/corpus/manifest.json was not found. Build the corpus with tests/corpus/build/build_corpus.py.");
    }

    private static string Resolve(string root, string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);

        var resolved = System.IO.Path.GetFullPath(System.IO.Path.Join(root, file));

        if (System.IO.Path.IsPathRooted(file) ||
            !resolved.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"'{file}' is not a path inside the corpus.");
        }

        return resolved;
    }

    private static List<CorpusDocument> ReadManifest(string path)
    {
        using var stream = System.IO.File.OpenRead(path);
        return Parse(stream);
    }
}
