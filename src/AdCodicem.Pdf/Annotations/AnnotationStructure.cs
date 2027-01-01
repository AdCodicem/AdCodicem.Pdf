using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Takes annotations out of a document's logical structure, with the elements that held nothing else.</summary>
internal static class AnnotationStructure
{
    /// <summary>What an entry gone through again weighs.</summary>
    private const long EntryCost = 16;

    private const string Shared = "The annotations the document's pages share, and the forms they name, gone through again for each, are more than may be read.";

    /// <summary><c>/StructParent</c>, an annotation's key in the parent tree.</summary>
    private static readonly PdfName StructParent = PdfName.Get("StructParent");

    /// <summary><c>/StructParents</c>, a form's, whose content is in the structure.</summary>
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
    private static readonly PdfName Down = PdfName.Get("D");
    private static readonly PdfName Rollover = PdfName.Get("R");

    /// <summary>Reports the annotations of <paramref name="removed"/> the structure of <paramref name="document"/>, which is certified, still names: it stays as it is.</summary>
    public static void Keep(PdfDocument document, HashSet<PdfObjectId> removed)
    {
        var named = removed.Count(id => document.GetObject(id).AsDictionary()?.ContainsKey(StructParent) == true);

        if (named > 0)
        {
            document.Report(new PdfOperationEntry(
                PdfOperationCode.AnnotateTagKept,
                string.Create(CultureInfo.InvariantCulture, $"The document is tagged and certified: its structure, which the certification lets nothing change, still has the place of {named} annotation(s) taken out.")));
        }
    }

    /// <summary>Takes <paramref name="removed"/> out of the structure of <paramref name="document"/>, where it has one.</summary>
    /// <param name="document">The document.</param>
    /// <param name="removed">The annotations.</param>
    /// <param name="drawn">What the pages show in their place; null where they show nothing.</param>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The elements name the same lists again and again, for more than may be read.</exception>
    public static void Remove(PdfDocument document, HashSet<PdfObjectId> removed, DrawnInstead? drawn)
    {
        if (removed.Count == 0 || document.Catalog.GetDictionary(PdfName.StructTreeRoot) is null)
        {
            return;
        }

        var objects = new HashSet<int>(removed.Count, SeededComparer.Instance);
        var keys = new HashSet<long>(SeededComparer.Instance);

        foreach (var id in removed)
        {
            _ = objects.Add(id.Number);

            if (document.GetObject(id).AsDictionary().GetInteger(StructParent) is { } key)
            {
                _ = keys.Add(key);
            }
        }

        using var marks = new MarksInFile(document);

        objects.UnionWith(TaggedLooks(document, removed, drawn?.Forms ?? [], marks));

        new StructurePruning(document, new(SeededComparer.Instance), objects, keys, size => marks.Weigh(size, "The lists the elements of the document's structure share, gone through again for each, are more than may be read."))
        {
            KeepsOthers = true,
            Emptied = drawn?.Elements ?? new(SeededComparer.Instance),
        }.Run();
    }

    /// <summary>
    /// Gives the numbers of the forms annotations taken out looked like, whose content the structure may name, but those a page may draw, or an annotation that
    /// stays, itself or through another form.
    /// </summary>
    private static HashSet<int> TaggedLooks(PdfDocument document, HashSet<PdfObjectId> removed, HashSet<PdfObjectId> drawn, MarksInFile marks)
    {
        var forms = new HashSet<int>(SeededComparer.Instance);

        foreach (var id in removed)
        {
            foreach (var form in LooksOf(document.GetObject(id).AsDictionary(), marks))
            {
                if (form.Resolve() is PdfStream { Dictionary: var said } && said.ContainsKey(StructParents))
                {
                    _ = forms.Add(form.Target().Number);
                }
            }
        }

        // No producer known tags what an annotation looks like: the pages are gone through for none.
        if (forms.Count == 0)
        {
            return forms;
        }

        var met = new HashSet<PdfObjectId>();
        var pending = new Stack<PdfObjectId>();
        Draw(drawn);

        // What the session drew before is in no page until the save.
        Draw(document.Changes?.PageEdits.Values.SelectMany(static edit => edit.Drawn).Select(static placed => placed.Form.Target()) ?? []);

        foreach (var page in document.Pages)
        {
            var annotations = page.Dictionary.GetArray(AnnotationKeys.Annots) ?? [];
            marks.Weigh(annotations.Count * EntryCost, Shared);
            Draw(annotations.SelectMany(entry => LooksOf(entry.AsDictionary(), marks)).Select(static form => form.Target()));
            DrawNamed(page.Resources);
        }

        while (forms.Count > 0 && pending.TryPop(out var id))
        {
            _ = forms.Remove(id.Number);
            DrawNamed((document.GetObject(id) as PdfStream)?.Dictionary.GetDictionary(PdfName.Resources));
        }

        return forms;

        void DrawNamed(PdfDictionary? resources)
        {
            var named = resources.GetDictionary(PdfName.XObject);
            marks.Weigh((named?.Count ?? 0) * EntryCost, Shared);
            Draw((named ?? []).Select(static entry => entry.Value).OfType<PdfReference>().Select(static form => form.Target()));
        }

        void Draw(IEnumerable<PdfObjectId> those)
        {
            foreach (var id in those)
            {
                if (met.Add(id))
                {
                    pending.Push(id);
                }
            }
        }
    }

    /// <summary>Gives the forms an annotation looks like, in each of its states, which annotations may share.</summary>
    private static IEnumerable<PdfReference> LooksOf(PdfDictionary? annotation, MarksInFile marks)
    {
        var looks = annotation.GetDictionary(AnnotationKeys.AP);

        // The looks there are, and no other entry: annotations may share a dictionary of any length.
        foreach (var look in new[] { looks.GetRaw(AnnotationKeys.N), looks.GetRaw(Rollover), looks.GetRaw(Down) })
        {
            if (look is PdfReference form && form.Resolve() is PdfStream)
            {
                yield return form;
            }
            else if (look?.Resolve() is PdfDictionary states)
            {
                marks.Weigh(states.Count * EntryCost, Shared);

                foreach (var named in states.Select(static state => state.Value).OfType<PdfReference>())
                {
                    yield return named;
                }
            }
        }
    }
}
