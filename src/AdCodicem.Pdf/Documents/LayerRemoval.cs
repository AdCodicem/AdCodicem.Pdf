using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Takes out of the document's layers (<c>/OCProperties</c>) those that came with a page of another document, once the marks that drew it are
/// removed or replaced.
/// </summary>
/// <remarks>
/// A layer another mark brought stays, and so does one that a page uses, by its resources or its annotations: another program may have drawn with it since,
/// and what is hidden by a layer no catalog lists shows. Where a guard cuts the look for those, every layer stays.
/// </remarks>
internal static class LayerRemoval
{
    private static readonly PdfName OC = PdfName.Get("OC");
    private static readonly PdfName AP = PdfName.Get("AP");

    /// <summary>What going through an entry of a list or a dictionary weighs.</summary>
    private const int EntryCost = 16;

    /// <summary>Whether <paramref name="document"/> lists layers.</summary>
    public static bool HasLayers(PdfDocument document) => document.Catalog?.GetDictionary(OptionalContentMerge.OCProperties) is not null;

    /// <summary>Makes <paramref name="edit"/>, which leaves <paramref name="layers"/> to be taken out, and takes them out; neither where either fails.</summary>
    /// <param name="document">The document.</param>
    /// <param name="layers">The layers.</param>
    /// <param name="near">The first page the edit marks, from which the layers still used are looked for.</param>
    /// <param name="edited">The numbers of the objects of the pages the edit takes marks off.</param>
    /// <param name="edit">The edit.</param>
    /// <remarks>
    /// The change set is copied, to be put back where the edit fails, once no mark put on a page and no page but those edited uses a layer: a caller that marks
    /// each page by a call of its own would otherwise have it copied at each.
    /// </remarks>
    public static void WithAll(PdfDocument document, HashSet<PdfObjectId> layers, int near, HashSet<int> edited, Action edit)
    {
        if (layers.Count > 0)
        {
            using var marks = new MarksInFile(document);
            LeaveUsed(document, marks, layers, near, edited);
            document.Changes?.LeaveMarked(layers);
        }

        if (layers.Count == 0)
        {
            edit();
            return;
        }

        var before = document.MarkChanges();

        try
        {
            edit();
            Unlist(document, layers, near);
        }
        catch
        {
            document.RestoreChanges(before);
            throw;
        }
    }

    /// <summary>Takes <paramref name="layers"/> out of the layers of <paramref name="document"/>, but for those still used, looked for from the page <paramref name="near"/>.</summary>
    /// <exception cref="PdfLimitExceededException">A limit was reached, and the document asked to throw there.</exception>
    public static void Unlist(PdfDocument document, HashSet<PdfObjectId> layers, int near = 0)
    {
        if (layers.Count == 0 || !HasLayers(document))
        {
            return;
        }

        var count = layers.Count;
        using var marks = new MarksInFile(document);
        LeaveUsed(document, marks, layers, near);

        // Last, since it goes through every page marked: those of pages removed, and those that annotations are.
        document.Changes?.LeaveMarked(layers);

        if (layers.Count > 0)
        {
            Unlist(document, marks, layers, areAll: layers.Count == count);
        }
    }

    /// <summary>Takes <paramref name="layers"/> out of the layers of <paramref name="document"/>, whatever uses them.</summary>
    /// <param name="document">The document.</param>
    /// <param name="marks">What weighs what is gone through.</param>
    /// <param name="layers">The layers, one at least.</param>
    /// <param name="areAll">Whether they are all that came with pages, so that the document's own may be put back as they were.</param>
    public static void Unlist(PdfDocument document, MarksInFile marks, HashSet<PdfObjectId> layers, bool areAll = false)
    {
        if (document.Trailer.GetRaw(PdfName.Root) is not PdfReference { Id: var id } || document.Catalog is not { } catalog
            || catalog.GetRaw(OptionalContentMerge.OCProperties) is not { } listed)
        {
            return;
        }

        // As they were, where what the pages brought added is all that is to be taken out.
        var left = areAll && document.Changes?.TryGetLayersBefore(listed, out var before) == true ? before : listed;
        var written = catalog.Clone();

        if (left is not null && new LayerLists(document, layers, marks.Weigh).Without(left) is { } others)
        {
            written.Set(OptionalContentMerge.OCProperties, others);
        }
        else
        {
            _ = written.Remove(OptionalContentMerge.OCProperties);
        }

        document.SetObject(id, written);

        if (PdfObjectComparer.Compare(document.Reader.GetObject(id), written) == PdfObjectComparison.Identical)
        {
            document.Changes!.Forget(id.Number);
        }
    }

    /// <summary>
    /// Gives what <paramref name="reference"/> leads to, through references to references, and the last of them, which names it: what several lead to is known by that.
    /// </summary>
    internal static (PdfReference Last, PdfObject Value) Follow(PdfReference reference)
    {
        for (var link = 0; link < PdfReference.MaxChainLength; link++)
        {
            switch (reference.Source?.GetObject(reference.Id))
            {
                case PdfReference next:
                    reference = next;
                    break;
                case var value:
                    return (reference, value ?? PdfNull.Instance);
            }
        }

        return (reference, PdfNull.Instance);
    }

    /// <summary>Takes out of <paramref name="layers"/> those that a page uses, without the marks removed or replaced.</summary>
    /// <remarks>
    /// From the page <paramref name="near"/> out, the pages after it and those before in turn: where each page is marked by a call of its own, in either
    /// order, one beside it most often has the mark replaced still, and the look ends there rather than read every page at each call.
    /// </remarks>
    /// <param name="document">The document.</param>
    /// <param name="marks">What reads the marks of a page.</param>
    /// <param name="layers">The layers.</param>
    /// <param name="near">The page the look starts from.</param>
    /// <param name="apart">The numbers of the objects of the pages of which the marks put on them alone are looked at; null for none.</param>
    public static void LeaveUsed(PdfDocument document, MarksInFile marks, HashSet<PdfObjectId> layers, int near, HashSet<int>? apart = null)
    {
        var reader = document.Reader;
        var cuts = reader.WalkCuts;
        reader.BeginWalk("look for the layers used");

        try
        {
            var walk = new Walk(layers, marks.Weigh);
            PdfObject? inheritedAfter = null;
            PdfObject? inheritedBefore = null;

            // Apart from what the walk met: what a page shows may lead to another, which it does not go through.
            var pages = new HashSet<int>(SeededComparer.Instance);

            // The edit may have removed pages, from the callback of an image.
            near = Math.Min(near, document.Pages.Count);
            var (after, before) = (near, near - 1);

            while (layers.Count > 0 && (after < document.Pages.Count || before >= 0))
            {
                var isAfter = before < 0 || (after < document.Pages.Count && after - near < near - before);
                var page = document.Pages[(PdfPageIndex)(isAfter ? after++ : before--)];

                if (page.Id is { } id)
                {
                    if (!pages.Add(id.Number))
                    {
                        continue;
                    }

                    foreach (var placed in document.Changes?.PageEdits.GetValueOrDefault(id.Number)?.InOrder().OfType<PageEdit.PlacedMark>() ?? [])
                    {
                        layers.ExceptWith(placed.Forms.Groups);
                    }

                    if (apart?.Contains(id.Number) == true || layers.Count == 0)
                    {
                        continue;
                    }
                }

                var (resources, kept) = marks.Of(page);

                // A dictionary written in a node of the tree is one for the pages under it, which are met in turn with those of another.
                ref var inherited = ref isAfter ? ref inheritedAfter : ref inheritedBefore;

                if (resources is not null && !ReferenceEquals(resources, inherited))
                {
                    walk.Add(resources);
                }

                inherited = resources;

                foreach (var mark in kept)
                {
                    walk.Add(mark.Layers);
                    walk.Add(mark.Resources);
                }

                // No resources name them before the save.
                foreach (var drawn in page.Id is { } own ? document.Changes?.PageEdits.GetValueOrDefault(own.Number)?.Drawn ?? [] : [])
                {
                    walk.Add(drawn.Layer);
                    walk.Add(drawn.Form);
                }

                walk.AddAnnotations(page.Dictionary.GetRaw(PdfName.Annots));
                walk.Run();
            }
        }
        finally
        {
            reader.EndWalk();
        }

        if (reader.WalkCuts != cuts)
        {
            layers.Clear();
        }
    }

    /// <summary>Goes through what pages lead to, each object once, and takes the layers met out of those looked for.</summary>
    /// <param name="layers">The layers looked for.</param>
    /// <param name="weigh">Weighs what is gone through: what is written in an object that is loaded again, or read as another value, is gone through again.</param>
    private sealed class Walk(HashSet<PdfObjectId> layers, Action<long> weigh)
    {
        private readonly HashSet<int> _met = new(SeededComparer.Instance);
        private readonly Stack<PdfObject> _pending = new();

        /// <summary>Adds a value to go through.</summary>
        public void Add(PdfObject? value)
        {
            if (value is PdfReference or PdfDictionary or PdfArray)
            {
                _pending.Push(value);
            }
        }

        /// <summary>Adds what the annotations of a page show: their other entries lead to the pages.</summary>
        public void AddAnnotations(PdfObject? annotations)
        {
            if (Met(annotations) is not PdfArray list)
            {
                return;
            }

            weigh(list.Count * (long)EntryCost);

            foreach (var annotation in list)
            {
                if (Met(annotation) is PdfDictionary shown)
                {
                    Add(shown.GetRaw(OC));
                    Add(shown.GetRaw(AP));
                }
            }
        }

        /// <summary>Goes through what was added.</summary>
        public void Run()
        {
            while (_pending.TryPop(out var value))
            {
                switch (Met(value))
                {
                    case PdfStream stream:
                        _pending.Push(stream.Dictionary);
                        break;
                    case PdfDictionary dictionary when dictionary.GetName(PdfName.Type) is var type && type != PdfName.Page && type != PdfName.Pages:
                        weigh(dictionary.Count * (long)EntryCost);

                        foreach (var (key, entry) in dictionary)
                        {
                            // The marks' record names the layers of those removed.
                            if (key != PageMarks.Key)
                            {
                                Add(entry);
                            }
                        }

                        break;
                    case PdfArray array:
                        weigh(array.Count * (long)EntryCost);

                        foreach (var item in array)
                        {
                            Add(item);
                        }

                        break;
                }
            }
        }

        /// <summary>Gives what <paramref name="value"/> is, or null where it is an object met before.</summary>
        private PdfObject? Met(PdfObject? value)
        {
            if (value is not PdfReference reference)
            {
                return value;
            }

            _ = layers.Remove(reference.Id);

            if (!_met.Add(reference.Id.Number))
            {
                return null;
            }

            var (last, found) = Follow(reference);
            _ = layers.Remove(last.Id);
            return last.Id == reference.Id || _met.Add(last.Id.Number) ? found : null;
        }
    }
}
