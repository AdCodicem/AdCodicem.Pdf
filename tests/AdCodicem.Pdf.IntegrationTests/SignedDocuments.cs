namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The signed committed documents M03's incremental update must leave covered, and what the referees say of
/// each signature before anything is written.</summary>
/// <remarks>
/// The seven signed documents the acceptance conditions name, the unsigned PDFKit placeholder, and a form whose usage
/// rights are a signature in <c>/Perms</c> rather than in a field. Each signature is written as pyHanko and
/// <c>pdfsig</c> report it: its field, its byte range, pyHanko's coverage, and <c>pdfsig</c>'s verdict and signed ranges —
/// a range given as its first byte and the byte after its last.
/// </remarks>
internal static class SignedDocuments
{
    public const string Valid = "Signature is Valid.";
    public const string NotVerified = "Signature has not yet been verified.";

    public const string Placeholder = "vendor/node-signpdf/pdfkit-node-signpdf-unsigned-placeholder.pdf";
    public const string UsageRights = "vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf";

    public static readonly Dictionary<string, Signature[]> Expected = new(StringComparer.Ordinal)
    {
        ["vendor/us-federal/itext-govinfo-us-code-certified.pdf"] =
        [
            new("USGPOSignature", [0, 100527, 125181, 16521], PyHankoCoverage.EntireFile, Valid, true),
        ],
        ["vendor/fr-licence-ouverte/fop-dictao-dila-signed-joafe-notice.pdf"] =
        [
            new("DILA", [0, 118702, 140184, 8618], PyHankoCoverage.EntireFile, Valid, true),
        ],
        ["vendor/pyhanko/acrobat-reader-signed-twice.pdf"] =
        [
            new("Signature2", [0, 59580, 78318, 4741], PyHankoCoverage.EntireRevision, Valid, false),
            new("Signature3", [0, 86638, 105376, 2605], PyHankoCoverage.EntireFile, Valid, true),
        ],
        ["vendor/node-signpdf/skia-chrome74-node-signpdf-reason-contains-trailer.pdf"] =
        [
            new("Signature1", [0, 72920, 89306, 982], PyHankoCoverage.EntireFile, Valid, true),
        ],
        // pdfsig cannot check a document timestamp, the second signature: it says so rather than call it valid.
        ["vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf"] =
        [
            new("Signature1", [0, 116403, 135349, 985], PyHankoCoverage.EntireRevision, Valid, false),
            new("Signature2", [0, 147589, 166535, 1018], PyHankoCoverage.EntireFile, NotVerified, true),
        ],
        ["vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf"] =
        [
            new("Signature1", [0, 252840, 271786, 731], PyHankoCoverage.EntireRevision, Valid, false),
            new("Signature2", [0, 286262, 305208, 739], PyHankoCoverage.EntireRevision, NotVerified, false),
            new("Signature3", [0, 306465, 325411, 747], PyHankoCoverage.EntireFile, NotVerified, true),
        ],
        ["vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf"] =
        [
            new("ENVELOPEID_5E4F270B11D14A558FB6141F027EE088", [0, 164072, 229608, 2019], PyHankoCoverage.EntireRevision, Valid, false),
        ],
    };

    public static TheoryData<string> Files()
    {
        var data = new TheoryData<string>();

        foreach (var file in Expected.Keys)
        {
            data.Add(file);
        }

        return data;
    }

    /// <summary>
    /// Every signed committed document pdfsig reads the signatures of: the ones above, and the fixtures crafted from a signed
    /// twin of our contract under <c>documents/signed/</c>.
    /// </summary>
    public static TheoryData<string> Committed()
    {
        var data = Files();

        foreach (var file in Corpus.PathsWhere(document => document.File.StartsWith("documents/signed/", StringComparison.Ordinal)))
        {
            data.Add(file);
        }

        return data;
    }

    /// <summary>
    /// The signed documents an update is put to the referees with, each held to what they said of its own original rather
    /// than to a pinned answer: the committed ones above and, on the nightly job, the remote ones — the United States Code,
    /// EU DSS's seals and its 25 signatures, the Word 2019 DIIA files — fetched for the run (<see cref="Corpus.RemoteSigned"/>).
    /// </summary>
    public static TheoryData<string> Updatable()
    {
        var data = Files();

        foreach (var file in Corpus.RemoteSigned)
        {
            data.Add(file);
        }

        return data;
    }

    /// <summary>One signature as the referees report it on the committed original.</summary>
    public sealed record Signature(string Field, long[] ByteRange, PyHankoCoverage Coverage, string Validation, bool CoversWholeDocument)
    {
        /// <summary>Gets the signed ranges as pdfsig prints them: each range's first byte and the byte after its last.</summary>
        public (long Start, long End)[] SignedRanges =>
            [(ByteRange[0], ByteRange[0] + ByteRange[1]), (ByteRange[2], ByteRange[2] + ByteRange[3])];
    }
}
