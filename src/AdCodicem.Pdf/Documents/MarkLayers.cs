using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>The layers marks are written in: the one a mark names (<see cref="PdfMark.Layer"/>), and the one that says where it is seen (<see cref="PdfMark.Visibility"/>).</summary>
/// <remarks>
/// A layer created for a mark says so (<see cref="LayerKeys.Mark"/>), in the file too: every mark put in it is said to have brought it, so that it leaves the document
/// with the last. One the document had is no mark's.
/// </remarks>
internal static class MarkLayers
{
    private static readonly PdfName Asked = PdfName.Get("Named");
    private static readonly PdfName Printed = PdfName.Get("Printed");
    private static readonly PdfName Shown = PdfName.Get("Shown");

    /// <summary>
    /// Settles the form <paramref name="mark"/> is written in, and holds it, with the layers it needs added, to what <paramref name="document"/> claims, before anything
    /// is changed.
    /// </summary>
    /// <remarks>
    /// One seen on paper or on the screen alone is an annotation where the document has no structure, or claims PDF/UA, which forbids the usages of layers
    /// (ISO 14289-1, 7.10; ISO 14289-2, 8.7) and has annotations tagged; it is in a layer in another tagged document, where an annotation would be read aloud, and in
    /// one that claims PDF/A-4, the one part that allows it. A certified document, which may allow annotations and no other change, takes one whatever its structure. An annotation is over the page: a mark asked under it is in a layer everywhere.
    /// </remarks>
    /// <exception cref="Diagnostics.PdfConformanceException">One breaks a claim, and the policy refuses it.</exception>
    /// <exception cref="InvalidOperationException">One is to be added, and the document has no catalog that could list it.</exception>
    public static MarkForm Judge(PdfDocument document, PdfMark mark, ClaimJudge judge)
    {
        if (mark.Layer is { Value: var name } && Find(document, name) is null)
        {
            _ = LayerEditor.CatalogOf(document);
            judge.Layer(PdfLayerOptions.Default);
        }

        if (mark.Visibility == PdfVisibility.EverywhereAlike)
        {
            return MarkForm.Content;
        }

        if (mark.Depth == PdfMarkDepth.Over && !judge.KeepsPdfA4 && (judge.KeepsPdfUA || !IsTagged(document) || AnnotationTag.IsCertified(document)))
        {
            judge.SeenByFlags(AnnotationTag.Places(document));
            return MarkForm.Annotation;
        }

        _ = LayerEditor.CatalogOf(document);
        judge.Layer(OptionsOf(mark.Visibility));
        return MarkForm.Layer;
    }

    /// <summary>Gives the first layer of <paramref name="document"/> named <paramref name="name"/>, one added, shown, where there is none: the document's, no mark's.</summary>
    public static PdfReference Named(PdfDocument document, string name) =>
        FindReporting(document, name) is { } found ? document.ReferenceTo(found) : LayerEditor.Add(document, name, PdfLayerOptions.Default);

    private static bool IsTagged(PdfDocument document) =>
        AnnotationTag.IsTagged(document) || document.Catalog.GetDictionary(PdfName.MarkInfo).GetBoolean(PdfName.Get("Marked"), false);

    /// <summary>
    /// Gives <paramref name="forms"/>, what the call that puts <paramref name="mark"/> brings, with what <paramref name="form"/> needs: the layers it is in, those that
    /// are not there added, and the version.
    /// </summary>
    public static PageEdit.BroughtForms Bring(PdfDocument document, PdfMark mark, MarkForm form, PageEdit.BroughtForms forms)
    {
        if (form == MarkForm.Annotation)
        {
            var annotated = new PageEdit.Carried([], (PdfVersionRequirements.WatermarkAnnotation, "a mark seen on paper or on the screen alone"), [], []);
            document.Carry(annotated);
            forms = new PageEdit.BroughtForms(forms.Forms, [.. forms.Carried, annotated], forms.Groups);
        }

        var groups = new List<PdfObjectId>(2);
        var brought = new List<PdfObjectId>(2);

        if (mark.Layer is { Value: var name })
        {
            Take(FindReporting(document, name), () => Add(document, name, PdfLayerOptions.Default, Asked));
        }

        if (form == MarkForm.Layer)
        {
            var isPrinted = mark.Visibility == PdfVisibility.OnlyWhenPrinted;
            var kind = isPrinted ? Printed : Shown;
            Take(FindSeen(document, kind, isPrinted), () => Add(document, isPrinted ? "Printed only" : "On screen only", OptionsOf(mark.Visibility), kind));
        }

        if (groups.Count == 0)
        {
            return forms;
        }

        var carried = new PageEdit.Carried([], (PdfVersionRequirements.OptionalContent, "a layer a mark is in"), [], [.. brought]);
        document.Carry(carried);
        return new PageEdit.BroughtForms(forms.Forms, [.. forms.Carried, carried], [.. groups]);

        void Take(PdfObjectId? found, Func<PdfObjectId> add)
        {
            var layer = found ?? add();
            groups.Add(layer);

            if (found is null || MarkOf(document, layer) is not null)
            {
                brought.Add(layer);
            }
        }
    }

    private static PdfLayerOptions OptionsOf(PdfVisibility visibility) => PdfLayerOptions.Default with { Visibility = visibility };

    /// <summary>Gives the first layer of <paramref name="document"/> named <paramref name="name"/>; null where there is none.</summary>
    private static PdfObjectId? Find(PdfDocument document, string name) => LayersNamed(document, name).FirstOrDefault()?.Id;

    /// <summary>Gives the first layer of <paramref name="document"/> named <paramref name="name"/>, in which something is put, and reports that others are; null where there is none.</summary>
    private static PdfObjectId? FindReporting(PdfDocument document, string name)
    {
        PdfObjectId[] found = [.. LayersNamed(document, name).Take(2).Select(static layer => layer.Id)];

        if (found.Length > 1)
        {
            document.ReportOnce(new PdfOperationEntry(
                PdfOperationCode.LayerNameAmbiguous, $"Several layers of the document are named \"{name}\": what was asked to go in it went in the first, object {found[0].Number}."));
        }

        return found.Length > 0 ? found[0] : null;
    }

    private static IEnumerable<PdfLayer> LayersNamed(PdfDocument document, string name) =>
        document.Layers.Reader.Layers.Where(layer => string.Equals(layer.Name, name, StringComparison.Ordinal));

    /// <summary>Gives the first layer created for the marks seen where <paramref name="kind"/> says that viewers still show there alone; null where there is none.</summary>
    private static PdfObjectId? FindSeen(PdfDocument document, PdfName kind, bool isPrinted)
    {
        PdfLayer[] made = [.. document.Layers.Reader.Layers.Where(layer => MarkOf(document, layer.Id) == kind)];

        if (made.Length == 0)
        {
            return null;
        }

        var (printed, viewed) = (document.Layers.VisibilityFor(PdfLayerEvent.Print), document.Layers.VisibilityFor(PdfLayerEvent.View));
        return made.FirstOrDefault(layer => printed.Shows(layer) == isPrinted && viewed.Shows(layer) != isPrinted)?.Id;
    }

    private static PdfName? MarkOf(PdfDocument document, PdfObjectId layer) => (document.GetObject(layer) as PdfDictionary).GetName(LayerKeys.Mark);

    private static PdfObjectId Add(PdfDocument document, string name, PdfLayerOptions options, PdfName kind)
    {
        var before = document.Catalog?.GetRaw(LayerKeys.OCProperties);
        var added = LayerEditor.Add(document, name, options, kind).Id;
        document.Changes!.Copied(added.Number);
        document.Changes.ListLayers(before, document.Catalog?.GetRaw(LayerKeys.OCProperties));
        return added;
    }
}
