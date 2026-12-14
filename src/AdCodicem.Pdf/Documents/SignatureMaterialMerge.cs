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
    private static readonly PdfName EmbeddedFiles = PdfName.Get("EmbeddedFiles");

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == Dss || key == Legal || key == Collection;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;
        var catalog = source.Catalog;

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

        if (catalog.ContainsKey(Collection))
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

    /// <summary>Counts the keys of <paramref name="catalog"/>'s <c>/Names /EmbeddedFiles</c> tree: the portfolio's members.</summary>
    private static long Members(PdfDocument document, PdfDictionary catalog)
    {
        if (catalog.GetDictionary(PdfName.Names)?.GetRaw(EmbeddedFiles) is not { } root)
        {
            return 0;
        }

        var reader = document.Reader;
        var visited = new HashSet<int>(SeededComparer.Instance);
        var pending = new Stack<PdfObject>();
        pending.Push(root);
        var count = 0L;

        while (pending.TryPop(out var node))
        {
            reader.Monitor.Check();

            if (node is PdfReference reference && !visited.Add(reference.Id.Number))
            {
                continue;
            }

            if (node.Resolve() is not PdfDictionary dictionary)
            {
                continue;
            }

            if (dictionary.GetArray(PdfName.Names) is { } pairs)
            {
                count += pairs.Count / 2;
            }

            if (dictionary.GetArray(PdfName.Kids) is { } kids)
            {
                for (var i = 0; i < kids.Count; i++)
                {
                    pending.Push(kids[i]);
                }
            }
        }

        return count;
    }
}
