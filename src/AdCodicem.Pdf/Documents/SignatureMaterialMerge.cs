using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The rows of the milestone's catalog table that belong to signed and portfolio parts (M06, slice 10): <c>/DSS</c> and
/// <c>/Legal</c> dropped, since they belong to signatures the output does not carry, and a portfolio's <c>/Collection</c>
/// dropped, the portfolio contributing its cover pages only — its members left for M07 to unpack.
/// </summary>
/// <remarks>
/// A portfolio's members are the files of its <c>/Names /EmbeddedFiles</c> tree, counted for the report: the tree is the
/// file's, walked with a stack of its own, each indirect node once, so that a cycle ends; its direct kids — which ISO 32000
/// wants indirect — are walked too, their depth what the parser read under the reader's nesting guard.
/// </remarks>
internal sealed class SignatureMaterialMerge : CatalogMerge
{
    private static readonly PdfName Dss = PdfName.Get("DSS");
    private static readonly PdfName Legal = PdfName.Get("Legal");
    private static readonly PdfName Collection = PdfName.Get("Collection");

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == Dss || key == Legal || key == Collection;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;
        var catalog = source.Catalog;

        if (source.InPlace)
        {
            // The document pages are inserted into keeps its signatures, and what they rest on, where they are.
            output.Keep(catalog, Dss);
            output.Keep(catalog, Legal);
            output.Keep(catalog, Collection);
            return;
        }

        foreach (var key in (ReadOnlySpan<PdfName>)[Dss, Legal])
        {
            if (catalog.ContainsKey(key))
            {
                output.Report(
                    PdfOperationCode.SignatureMaterialDropped,
                    $"The catalog's {key} belongs to signatures the document written does not carry: it was left out.",
                    source.Reported);
            }
        }

        // An unpacking makes parts and files of its members, and reports what it made of each.
        if (catalog.ContainsKey(Collection) && output.Settings.Unpacking is null)
        {
            var members = Members(source.Document, catalog);
            output.Report(
                PdfOperationCode.PortfolioCoverOnly,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The part is a portfolio: its pages, the cover a viewer shows in its place, are carried; its {members} {(members == 1 ? "member is" : "members are")} not unpacked, and its /Collection was left out."),
                source.Reported);
        }
    }

    /// <summary>
    /// Counts the keys of <paramref name="catalog"/>'s <c>/Names /EmbeddedFiles</c> tree: the portfolio's members, each key
    /// once, read as the attachments read it (<see cref="PdfAttachmentCollection.Tree"/>): each node and each array that is an
    /// object of its own entered once, however many nodes share it, and what the walk left out reported once for the document.
    /// </summary>
    private static long Members(PdfDocument document, PdfDictionary catalog) => document.Attachments.Tree(catalog).Count;
}
