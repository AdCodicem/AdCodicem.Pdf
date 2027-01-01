using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>Removes layers of a document, with what they show or without it: what <see cref="IPdfLayerCollection"/> changes.</summary>
internal static class LayerEdits
{
    private static readonly PdfName StructParent = PdfName.Get("StructParent");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");

    /// <summary>
    /// Has some layers shown or hidden for good: what they show is content as any other, what they hide is taken out, and the document no longer lists them. Nothing changes
    /// where it fails.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="reader">What reads its layers.</param>
    /// <param name="decided">Whether each of those layers is shown.</param>
    /// <param name="ignored">The layers that conditions are said without: those the document is opened without considering, where it is left as it shows.</param>
    public static void Decide(PdfDocument document, LayerReader reader, Dictionary<PdfObjectId, bool> decided, IReadOnlySet<PdfObjectId> ignored) => AsOne(document, marks =>
    {
        var file = document.Reader;
        var cuts = file.WalkCuts;
        var reduction = new LayerReduction(document, reader, decided, ignored);
        var contents = new LayerContents(document, reduction, marks);
        var hidden = WithPendingMarks(document, decided, marks);
        contents.Run();

        if (reduction.Reduced > 0)
        {
            document.Report(new PdfOperationEntry(
                PdfOperationCode.LayerExpressionSimplified,
                string.Create(CultureInfo.InvariantCulture, $"{reduction.Reduced} condition(s) no longer wait on the layers taken out, only on others.")));
        }

        if (document.Catalog.GetDictionary(PdfName.StructTreeRoot) is not null)
        {
            Prune(document, contents, marks);
        }

        document.TakeOffLayers(hidden, decided);
        document.LetGo(contents.Undrawn);
        Leave(document, reader, decided, contents, marks, isCut: file.WalkCuts != cuts);

        // Last: a mark taken out may have brought other layers.
        document.LetGoUndrawn();
    });

    /// <summary>Has the document no longer list the layers <paramref name="decided"/>, but for those something unread may still wait on.</summary>
    private static void Leave(PdfDocument document, LayerReader reader, Dictionary<PdfObjectId, bool> decided, LayerContents contents, MarksInFile marks, bool isCut)
    {
        var unlisted = new HashSet<PdfObjectId>(decided.Keys);

        if (isCut)
        {
            // Something was not read: the layers stay, for what may still wait on them.
            LayerStates.Fix(document, decided, marks.Weigh);
            document.Report(new PdfOperationEntry(PdfOperationCode.LayerContentUnreadable, "A limit cut what was read of the document: something may still be in the layers taken out, which stay."));
            return;
        }

        unlisted.ExceptWith(contents.Unread);

        if (contents.Unread.Count > 0)
        {
            LayerStates.Fix(document, new Dictionary<PdfObjectId, bool>(decided.Where(layer => contents.Unread.Contains(layer.Key))), marks.Weigh);
        }

        if (unlisted.Count == reader.Layers.Count)
        {
            new ObjectPlace(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Target(), []).Edit(document, static catalog => catalog.Remove(LayerKeys.OCProperties), keepsCopy: true);
        }
        else if (unlisted.Count > 0)
        {
            LayerRemoval.Unlist(document, marks, unlisted);
        }

        if (unlisted.Count > 0)
        {
            new LayerMentions(document, unlisted, marks.Weigh).Drop();
        }
    }

    /// <summary>
    /// Gives the pages that have a mark no save drew yet in a layer <paramref name="decided"/> hides, by number, with what each such mark is known by and whether the file has one of that
    /// name on the page, which comes back no more than the other.
    /// </summary>
    private static List<(int Page, PdfMarkId Mark, bool IsInFile)> WithPendingMarks(PdfDocument document, Dictionary<PdfObjectId, bool> decided, MarksInFile marks)
    {
        var hidden = new List<(int, PdfMarkId, bool)>();

        if (document.Changes?.PageEdits is not { Count: > 0 } edits)
        {
            return hidden;
        }

        foreach (var page in document.Pages)
        {
            if (page.Id is not { Number: var number } || !edits.TryGetValue(number, out var edit))
            {
                continue;
            }

            foreach (var mark in edit.InOrder().OfType<PageEdit.PlacedMark>().Where(placed => Array.Exists(placed.Forms.Groups, layer => decided.TryGetValue(layer, out var isShown) && !isShown)))
            {
                hidden.Add((number, mark.Mark.Id, marks.InContentOf(page).Any(held => held.Id == mark.Mark.Id)));
            }
        }

        return hidden;
    }

    /// <summary>Removes the layers no page uses, by its resources or its annotations, nor a mark a save has still to draw.</summary>
    public static void RemoveUnused(PdfDocument document, LayerReader reader) => AsOne(document, marks =>
    {
        var unused = new HashSet<PdfObjectId>(reader.Layers.Select(static layer => layer.Id));

        document.Changes?.LeaveMarked(unused);

        foreach (var mark in (document.Changes?.PageEdits.Values ?? []).SelectMany(static edit => edit.InOrder().OfType<PageEdit.PlacedMark>()).Concat(document.Changes?.MarksOfAnnotations ?? []))
        {
            unused.ExceptWith(mark.Forms.Carried.SelectMany(static carried => carried.Layers));
        }

        LayerRemoval.LeaveUsed(document, marks, unused, near: 0);

        if (unused.Count == 0)
        {
            return;
        }

        LayerRemoval.Unlist(document, marks, unused);
        new LayerMentions(document, unused, marks.Weigh).Drop();

        foreach (var layer in reader.Layers.Where(layer => unused.Contains(layer.Id)))
        {
            document.Report(new PdfOperationEntry(PdfOperationCode.LayerUnusedDropped, "A layer nothing is in was removed.", ObjectId: layer.Id));
        }
    });

    private static void AsOne(PdfDocument document, Action<MarksInFile> edit)
    {
        if (document.Trailer.GetRaw(PdfName.Root) is not PdfReference root || root.Resolve() is not PdfDictionary)
        {
            throw new InvalidOperationException("The document's trailer gives no catalog object an edit can reach: repair the document first.");
        }

        var before = document.MarkChanges();
        document.Reader.BeginWalk("removal of layers");

        try
        {
            using var marks = new MarksInFile(document);
            edit(marks);
        }
        catch
        {
            document.RestoreChanges(before);
            throw;
        }
        finally
        {
            document.Reader.EndWalk();
        }
    }

    /// <summary>Takes out of the logical structure what the document no longer shows.</summary>
    private static void Prune(PdfDocument document, LayerContents contents, MarksInFile marks)
    {
        var gone = contents.XObjects;

        if (gone.Count > 0)
        {
            AddWhatTheyDraw(document, gone, marks);

            // Some may still be drawn, by another name or another form.
            LayerRemoval.LeaveUsed(document, marks, gone, near: 0);
        }

        var keys = contents.Keys;

        foreach (var id in gone)
        {
            var dictionary = (document.GetObject(id) as PdfStream)?.Dictionary;

            foreach (var key in new[] { StructParent, StructParents })
            {
                if (dictionary.GetInteger(key) is { } known)
                {
                    _ = keys.Add(known);
                }
            }
        }

        var objects = contents.Annotations;
        objects.UnionWith(gone.Select(static id => id.Number));
        var pruning = new StructurePruning(document, contents.Emptied, objects, keys, marks.Weigh);
        pruning.Run();

        if (pruning.Items > 0)
        {
            document.Report(new PdfOperationEntry(
                PdfOperationCode.LayerStructureContentRemoved,
                string.Create(CultureInfo.InvariantCulture, $"{pruning.Items} content item(s) of the logical structure were in layers taken out, and {pruning.Elements} element(s) held nothing else.")));
        }
    }

    /// <summary>Adds to <paramref name="forms"/> the XObjects they draw, and those these draw.</summary>
    private static void AddWhatTheyDraw(PdfDocument document, HashSet<PdfObjectId> forms, MarksInFile marks)
    {
        var pending = new Stack<PdfObjectId>(forms);

        while (pending.TryPop(out var id))
        {
            var drawn = (document.GetObject(id) as PdfStream)?.Dictionary.GetDictionary(PdfName.Resources).GetDictionary(PdfName.XObject) ?? [];
            marks.Weigh(drawn.Count * 16L);

            foreach (var (_, value) in drawn)
            {
                if (value is PdfReference reference && reference.Target() is var target && forms.Add(target))
                {
                    pending.Push(target);
                }
            }
        }
    }
}
