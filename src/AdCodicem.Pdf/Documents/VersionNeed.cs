using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The version a part of a document made of parts needs (ADR 40), found while the part is open, under either answer to whether
/// the output's cross-reference plan needs PDF 1.5, which the first part decides: what it declares, its developer extensions,
/// and the catalog's <c>/Dests</c>, carried as a name tree.
/// </summary>
/// <param name="Plain">The version needed, with a classic cross-reference table.</param>
/// <param name="PlainCause">What needs it.</param>
/// <param name="WithStreams">The version needed, with cross-reference or object streams.</param>
/// <param name="WithStreamsCause">What needs it.</param>
internal readonly record struct VersionNeed(int Plain, string PlainCause, int WithStreams, string WithStreamsCause)
{
    /// <summary>Finds what <paramref name="document"/>, open, needs.</summary>
    public static VersionNeed Of(PdfDocument document)
    {
        var (plain, plainCause) = Needs(document, false);
        var (streams, streamsCause) = Needs(document, true);
        return new VersionNeed(plain, plainCause, streams, streamsCause);
    }

    /// <summary>Gives what the part needs under a plan that needs PDF 1.5 or not.</summary>
    public (int Version, string Cause) Under(bool needsPdf15) => needsPdf15 ? (WithStreams, WithStreamsCause) : (Plain, PlainCause);

    private static (int, string) Needs(PdfDocument document, bool needsPdf15)
    {
        var needs = PdfVersionRequirements.Resolve(document, null, needsPdf15, new PdfDiagnostics(), out _, out var why);

        // The catalog's /Dests is carried as a name tree, which PDF 1.2 brought (ISO 32000-1, 12.3.2.3).
        if (needs < 12 && document.Catalog?.GetRaw(PdfName.Dests) is not null)
        {
            (needs, why) = (12, "the catalog's /Dests, written as a name tree,");
        }

        return (needs, why);
    }
}
