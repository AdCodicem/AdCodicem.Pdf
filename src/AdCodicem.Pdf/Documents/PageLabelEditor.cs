using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes a document's page labels back in its change set once an edit has moved its pages (M06, slice 5): the ranges a
/// <see cref="PageLabelBuilder"/> compressed, as the catalog's <c>/PageLabels</c>.
/// </summary>
/// <remarks>
/// Labels for no page — every page removed, or a tree with no key within the pages — remove the catalog's key. Otherwise the
/// tree's root is written in the catalog itself, so that an edit adds no object as long as the root holds every range and
/// no long prefix is shared; the tree's other objects — nodes past <see cref="NumberTree.LeafSize"/> ranges, and the long
/// prefixes several ranges share — take the numbers the objects an earlier edit added held, then new ones, and those an
/// earlier edit added that the tree needs no more are removed, so that edits made one after another leave no object no tree
/// reaches. The objects the file held stay where they are: an incremental update keeps the bytes it does not change, and a
/// full rewrite writes only what the catalog reaches. The write is planned, and the new numbers it needs taken, before the
/// edit changes its first page, so that a refusal to number an object leaves the labels with the pages as they were (#935).
/// </remarks>
internal static class PageLabelEditor
{
    /// <summary>
    /// Determines whether the catalog of <paramref name="document"/> can take labels: a dictionary of its own, which the
    /// trailer's <c>/Root</c> leads to through references, as the document's catalog is read.
    /// </summary>
    public static bool CanWrite(PdfDocument document) => CatalogId(document) is not null;

    /// <summary>
    /// Plans the write of the labels <paramref name="builder"/> was given, before the edit changes anything: the objects of the
    /// tree an earlier edit wrote, which the write takes again, and how many numbers it needs beyond them, which the caller
    /// takes with <see cref="PdfDocument.NumberObjects"/> before its first change, so that no refusal to number an object
    /// comes once the pages moved (#935).
    /// </summary>
    /// <remarks>The caller checked <see cref="CanWrite"/>.</remarks>
    public static Plan Prepare(PdfDocument document, PageLabelBuilder builder)
    {
        var catalog = (PdfDictionary)document.GetObject(CatalogId(document)!.Value)!;
        var reusable = Added(document, catalog.GetRaw(PageLabelReader.PageLabels));
        var labels = builder.Count == 0 ? null : builder.ToLabels();
        var counted = new Counter(document);

        if (labels is not null)
        {
            // The tree built once to count the objects it places, built the same again by the write.
            _ = PageLabelBuilder.Tree(labels.Ranges, counted);
        }

        return new Plan(labels, reusable, Math.Max(counted.Count - reusable.Count, 0));
    }

    /// <summary>
    /// Writes the labels <paramref name="plan"/> holds as <paramref name="document"/>'s, its objects in the numbers of the
    /// tree an earlier edit wrote, then in <paramref name="numbered"/>, which the caller took for
    /// <see cref="Plan.NewObjects"/>: nothing is numbered here, nothing refused.
    /// </summary>
    /// <remarks>
    /// A catalog gone since the plan — a page tree that listed it as a page, the edit removing it — leaves nothing to label,
    /// and the numbers taken for it are let go.
    /// </remarks>
    public static void Write(PdfDocument document, Plan plan, ReadOnlySpan<PdfObjectId> numbered)
    {
        if (CatalogId(document) is not { } catalogId)
        {
            foreach (var id in numbered)
            {
                document.RemoveObject(id);
            }

            return;
        }

        var numbers = plan.Reusable;

        foreach (var id in numbered)
        {
            numbers.Enqueue(id);
        }

        var catalog = (PdfDictionary)document.GetObject(catalogId)!;
        var changed = catalog.Clone();

        if (plan.Labels is null)
        {
            _ = changed.Remove(PageLabelReader.PageLabels);
        }
        else
        {
            changed.Set(PageLabelReader.PageLabels, PageLabelBuilder.Tree(plan.Labels.Ranges, new Sink(document, numbers)));
        }

        while (numbers.TryDequeue(out var left))
        {
            document.RemoveObject(left);
        }

        document.SetObject(catalogId, changed);
    }

    /// <summary>Gives the object the catalog of <paramref name="document"/> is; null where the trailer leads to none.</summary>
    internal static PdfObjectId? CatalogId(PdfDocument document) =>
        document.Trailer.GetRaw(PdfName.Root) is PdfReference root && root.Target() is var id && document.GetObject(id) is PdfDictionary
            ? id
            : null;

    /// <summary>
    /// Gives the objects below a tree's root, written directly, that the change set holds as objects it added — nodes, and
    /// prefixes several ranges share: only what an earlier edit wrote is followed — the kids and entries written directly in
    /// the root and in the nodes it added —, so that the work follows that tree, never what the file holds.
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
            if (node.GetRaw(NumberTree.Nums) is PdfArray pairs)
            {
                for (var at = 1; at < pairs.Count; at += 2)
                {
                    if (pairs[at] is PdfDictionary label && IsAdded(label.GetRaw(PageLabelBuilder.P), out var prefix))
                    {
                        added.Enqueue(prefix);
                    }
                }
            }

            if (node.GetRaw(PdfName.Kids) is PdfArray kids)
            {
                foreach (var kid in kids)
                {
                    if (IsAdded(kid, out var id) && document.GetObject(id) is PdfDictionary child)
                    {
                        added.Enqueue(id);
                        pending.Push(child);
                    }
                }
            }
        }

        return added;

        // Only an object an edit added, which nothing but the tree it wrote refers to, and once.
        bool IsAdded(PdfObject? value, out PdfObjectId id)
        {
            id = value is PdfReference reference ? reference.Id : default;
            return value is PdfReference && visited.Add(id.Number) && changes.TryGet(id.Number, out var change) &&
                change.Kind == PdfChangeKind.Added && change.Id == id;
        }
    }

    /// <summary>
    /// The write of a document's labels, planned before the edit changes anything.
    /// </summary>
    /// <param name="Labels">The labels to write, or null for none, which removes the catalog's key.</param>
    /// <param name="Reusable">The objects of the tree an earlier edit wrote, in the order the write takes them again.</param>
    /// <param name="NewObjects">How many objects the tree needs beyond <paramref name="Reusable"/>.</param>
    internal sealed record Plan(PdfPageLabels? Labels, Queue<PdfObjectId> Reusable, int NewObjects);

    /// <summary>Places each node in the next of <paramref name="numbers"/>: the plan counted them.</summary>
    private sealed class Sink(PdfDocument document, Queue<PdfObjectId> numbers) : NumberTree.ISink
    {
        public PdfReference Add(PdfObject value)
        {
            var id = numbers.Dequeue();
            document.SetObject(id, value);
            return document.ReferenceTo(id);
        }
    }

    /// <summary>Counts the objects a tree places, placing none.</summary>
    private sealed class Counter(PdfDocument document) : NumberTree.ISink
    {
        private static readonly PdfObjectId Nowhere = new(1, 0);

        public int Count { get; private set; }

        public PdfReference Add(PdfObject value)
        {
            Count++;
            return document.ReferenceTo(Nowhere);
        }
    }
}
