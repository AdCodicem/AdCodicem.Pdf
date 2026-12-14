using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes a document's page labels back in its change set once an edit has moved its pages (M06, slice 5): the ranges a
/// <see cref="PageLabelBuilder"/> compressed, as the catalog's <c>/PageLabels</c>.
/// </summary>
/// <remarks>
/// The tree's root is written in the catalog itself, so that an edit adds no object as long as the root holds every range;
/// past <see cref="NumberTree.LeafSize"/> ranges, its nodes take the numbers the nodes an earlier edit added held, then new
/// ones, and those an earlier edit added that no node needs any more are removed, so that edits made one after another
/// leave no object no tree reaches. The nodes the file held stay where they are: an incremental update keeps the bytes it
/// does not change, and a full rewrite writes only what the catalog reaches.
/// </remarks>
internal static class PageLabelEditor
{
    /// <summary>Writes the labels <paramref name="builder"/> was given as <paramref name="document"/>'s.</summary>
    /// <returns>Whether they were written: not where the trailer's <c>/Root</c> is no reference to a catalog.</returns>
    public static bool Write(PdfDocument document, PageLabelBuilder builder)
    {
        if (document.Trailer.GetRaw(PdfName.Root) is not PdfReference { Id: var catalogId } || document.GetObject(catalogId) is not PdfDictionary catalog)
        {
            return false;
        }

        var reusable = Added(document, catalog.GetRaw(PageLabelReader.PageLabels));
        var root = PageLabelBuilder.Tree(builder.ToLabels().Ranges, new Sink(document, reusable));

        while (reusable.TryDequeue(out var left))
        {
            document.RemoveObject(left);
        }

        var changed = catalog.Clone();
        changed.Set(PageLabelReader.PageLabels, root);
        document.SetObject(catalogId, changed);
        return true;
    }

    /// <summary>Gives the nodes below a tree's root, written directly, that the change set holds as objects it added.</summary>
    private static Queue<PdfObjectId> Added(PdfDocument document, PdfObject? root)
    {
        var added = new Queue<PdfObjectId>();

        if (root is not PdfDictionary || document.Changes is not { } changes)
        {
            return added;
        }

        var visited = new HashSet<int>(IO.SeededComparer.Instance);
        var pending = new Stack<PdfObject>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var raw = pending.Pop();

            if (raw is PdfReference reference)
            {
                // Only a node an edit added, which nothing but the tree it wrote refers to.
                if (!visited.Add(reference.Id.Number) || !changes.TryGet(reference.Id.Number, out var change) ||
                    change.Kind != PdfChangeKind.Added || change.Id != reference.Id)
                {
                    continue;
                }

                added.Enqueue(reference.Id);
            }

            if (raw.AsDictionary()?.GetRaw(PdfName.Kids).AsArray() is { } kids)
            {
                for (var at = kids.Count - 1; at >= 0; at--)
                {
                    pending.Push(kids[at]);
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
