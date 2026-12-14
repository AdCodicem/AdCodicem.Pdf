using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes a document's page labels back in its change set once an edit has moved its pages (M06, slice 5): the ranges a
/// <see cref="PageLabelBuilder"/> compressed, as the catalog's <c>/PageLabels</c>.
/// </summary>
/// <remarks>
/// Labels for no page — every page removed, or a tree with no key within the pages — remove the catalog's key. Otherwise the
/// tree's root is written in the catalog itself, so that an edit adds no object as long as the root holds every range;
/// past <see cref="NumberTree.LeafSize"/> ranges, its nodes take the numbers the nodes an earlier edit added held, then new
/// ones, and those an earlier edit added that no node needs any more are removed, so that edits made one after another
/// leave no object no tree reaches. The nodes the file held stay where they are: an incremental update keeps the bytes it
/// does not change, and a full rewrite writes only what the catalog reaches.
/// </remarks>
internal static class PageLabelEditor
{
    /// <summary>
    /// Determines whether the catalog of <paramref name="document"/> can take labels: a dictionary of its own, which the
    /// trailer's <c>/Root</c> leads to through references, as the document's catalog is read.
    /// </summary>
    public static bool CanWrite(PdfDocument document) => CatalogId(document) is not null;

    /// <summary>Writes the labels <paramref name="builder"/> was given as <paramref name="document"/>'s.</summary>
    /// <remarks>The caller checked <see cref="CanWrite"/> before changing anything.</remarks>
    public static void Write(PdfDocument document, PageLabelBuilder builder)
    {
        var catalogId = CatalogId(document)!.Value;
        var catalog = (PdfDictionary)document.GetObject(catalogId)!;
        var reusable = Added(document, catalog.GetRaw(PageLabelReader.PageLabels));
        var changed = catalog.Clone();

        if (builder.Count == 0)
        {
            _ = changed.Remove(PageLabelReader.PageLabels);
        }
        else
        {
            changed.Set(PageLabelReader.PageLabels, PageLabelBuilder.Tree(builder.ToLabels().Ranges, new Sink(document, reusable)));
        }

        while (reusable.TryDequeue(out var left))
        {
            document.RemoveObject(left);
        }

        document.SetObject(catalogId, changed);
    }

    private static PdfObjectId? CatalogId(PdfDocument document) =>
        document.Trailer.GetRaw(PdfName.Root) is PdfReference root && root.Target() is var id && document.GetObject(id) is PdfDictionary
            ? id
            : null;

    /// <summary>
    /// Gives the nodes below a tree's root, written directly, that the change set holds as objects it added: only what an
    /// earlier edit wrote is followed — kids arrays written directly in the root and in the nodes it added —, so that the
    /// work follows that tree, never what the file holds.
    /// </summary>
    private static Queue<PdfObjectId> Added(PdfDocument document, PdfObject? root)
    {
        var added = new Queue<PdfObjectId>();

        if (root is not PdfDictionary top || document.Changes is not { } changes)
        {
            return added;
        }

        var visited = new HashSet<int>(IO.SeededComparer.Instance);
        var pending = new Stack<PdfDictionary>();
        pending.Push(top);

        while (pending.TryPop(out var node))
        {
            if (node.GetRaw(PdfName.Kids) is not PdfArray kids)
            {
                continue;
            }

            foreach (var kid in kids)
            {
                // Only a node an edit added, which nothing but the tree it wrote refers to.
                if (kid is PdfReference reference && visited.Add(reference.Id.Number) &&
                    changes.TryGet(reference.Id.Number, out var change) && change.Kind == PdfChangeKind.Added &&
                    change.Id == reference.Id && document.GetObject(reference.Id) is PdfDictionary child)
                {
                    added.Enqueue(reference.Id);
                    pending.Push(child);
                }
            }
        }

        return added;
    }

    /// <summary>Places each node in a number an earlier edit's tree held, then in a new one.</summary>
    private sealed class Sink(PdfDocument document, Queue<PdfObjectId> reusable) : NumberTree.ISink
    {
        public PdfReference Add(PdfDictionary node)
        {
            if (reusable.TryDequeue(out var id))
            {
                document.SetObject(id, node);
                return document.ReferenceTo(id);
            }

            return document.AddObject(node);
        }
    }
}
