using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes the sheets of an imposition through the copier of its document: each page drawn as a form XObject (<see cref="PageForms"/>), its
/// links carried to where it lies.
/// </summary>
/// <remarks>
/// A page is written, and let go, before the next is read: a sheet holds of its pages the numbers of their forms and of their links.
/// A link is written once, where the first page that has it lies: one two pages have, which ISO 32000 forbids, is dropped of the second.
/// </remarks>
/// <param name="copier">The copier of the document, its destinations mapped.</param>
/// <param name="guard">The document's guards.</param>
/// <param name="entries">Receives what the sheets do not hold.</param>
/// <param name="pages">The sheets.</param>
/// <param name="document">The document the pages are of.</param>
internal sealed class SheetWriter(PdfObjectCopier copier, PdfLimitGuard guard, List<PdfOperationEntry> entries, ImposedPages pages, PdfDocument document)
{
    /// <summary>What a coordinate of an array another link named too weighs: it is held and written for each, until the sheet is.</summary>
    private const int CoordinateCost = 512;

    /// <summary>How many numbers of a border that links share are not weighed: no more than the link holds itself. Those of real files are three, and a dash or two.</summary>
    private const int Few = 16;

    /// <summary>How wide the line around a page is, in points.</summary>
    private const string BorderWidth = "0.5";

    private static readonly PdfName Border = PdfName.Get("Border");
    private static readonly PdfName BorderStyle = PdfName.Get("BS");
    private static readonly PdfName CalGray = PdfName.Get("CalGray");
    private static readonly PdfName ColorSpace = PdfName.Get("ColorSpace");
    private static readonly PdfName CS = PdfName.Get("CS");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Form = PdfName.Get("Form");
    private static readonly PdfName Gray = PdfName.Get("Gray");
    private static readonly PdfName Group = PdfName.Get("Group");
    private static readonly PdfName Link = PdfName.Get("Link");
    private static readonly PdfName OC = PdfName.Get("OC");
    private static readonly PdfName Popup = PdfName.Get("Popup");
    private static readonly PdfName Properties = PdfName.Get("Properties");
    private static readonly PdfName QuadPoints = PdfName.Get("QuadPoints");
    private static readonly PdfName Rect = PdfName.Get("Rect");
    private static readonly PdfName TrimBox = PdfName.Get("TrimBox");
    private static readonly PdfName WhitePoint = PdfName.Get("WhitePoint");

    private readonly PageForms _forms = new(copier, guard, entries);

    /// <summary>The page each link carried was carried for.</summary>
    private readonly Dictionary<PdfObjectId, PdfPageIndex> _carried = [];

    /// <summary>Gives the object the reference to a border, or to areas, ends at: links may name one list each by its own chain.</summary>
    private readonly ChainEnds _ends = new();

    private readonly StringBuilder _content = new();
    private PdfDictionary _drawn = new();
    private PdfDictionary _layers = new();
    private PdfArray _links = [];

    /// <summary>The names on the sheet of the appearances drawn on it, by their object in the output: annotations may share one.</summary>
    private readonly Dictionary<PdfObjectId, string> _appearances = [];

    /// <summary>The appearances written with what they lacked to be drawn by a page, by their object in the document.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _made = [];

    /// <summary>The layers written in annotations, by annotation, as the objects of the output they are.</summary>
    private readonly Dictionary<PdfObjectId, PdfObject> _annotationLayers = [];

    /// <summary>The annotations met on the page being laid.</summary>
    private readonly HashSet<PdfObjectId> _seen = [];

    /// <summary>What the annotations drawn of a page had that no drawing shows.</summary>
    private Lost _lost;

    /// <summary>Tells the text someone wrote from the library's.</summary>
    private DefaultDescription? _descriptions;

    /// <summary>The files pinned by what was drawn, each reported once.</summary>
    private readonly HashSet<PdfObjectId> _files = [];
    private PdfObject? _group;

    /// <summary>Lays <paramref name="page"/> in <paramref name="cell"/> of the sheet being written.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="page">The page.</param>
    /// <param name="buffer">The copy buffer.</param>
    /// <exception cref="PdfLimitExceededException">The page's content passes a guard.</exception>
    public void Lay(PdfImposedPage cell, PdfPage page, byte[] buffer)
    {
        if (page.IsStandIn)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.BlankPageWritten,
                string.Create(CultureInfo.InvariantCulture, $"The page at index {page.Index.Value} is a kid the page tree names that the file lacks, or that is no page: its cell was left blank."),
                page.Index));
            return;
        }

        if (_forms.Write(page, buffer).Target is { } form)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"P{_drawn.Count + 1}");
            _drawn.Set(PdfName.Get(name), form.Reference);
            _ = _content.Append("q ");
            Write(ImposedPages.Drawing(cell).ToArray());
            _ = _content.Append("cm /").Append(name).Append(" Do Q\n");
        }

        // Over the page and under its border.
        Carry(page, buffer);

        if (pages.Borders)
        {
            var bounds = cell.Bounds;
            _ = _content.Append("q /Gray CS 0 SC ").Append(BorderWidth).Append(" w ");
            Write(new PdfArray([
                ContentMatrix.Number(bounds.Left, 4), ContentMatrix.Number(bounds.Bottom, 4), ContentMatrix.Number(bounds.Width, 4), ContentMatrix.Number(bounds.Height, 4)]));
            _ = _content.Append("re S Q\n");
        }

        // The sheet blends its pages in the color space of the first that names one: PDF/A asks it of a page with transparency.
        if (_group is null && page.Dictionary.Get(Group) is PdfDictionary group && PdfPage.Present(group.GetRaw(CS)) is not null)
        {
            _group = page.Dictionary.GetRaw(Group);
        }
    }

    /// <summary>Writes the sheet the pages were laid on as object <paramref name="target"/> under node <paramref name="parent"/>, and starts the next.</summary>
    public void Finish(PdfPageSize size, PdfObjectId target, PdfObjectId parent, byte[] buffer)
    {
        var resources = new PdfDictionary(3);

        if (_drawn.Count > 0)
        {
            resources.Set(PdfName.XObject, _drawn);
        }

        if (_layers.Count > 0)
        {
            resources.Set(Properties, _layers);
        }

        if (pages.Borders)
        {
            // A color of its own, which PDF/A takes whatever the document's output intent; its white is D50's, as ICC profiles' is.
            var white = new PdfDictionary(1);
            white.Set(WhitePoint, new PdfArray([new PdfReal(0.9642), PdfInteger.Create(1), new PdfReal(0.8249)]));
            var spaces = new PdfDictionary(1);
            spaces.Set(Gray, new PdfArray([CalGray, white]));
            resources.Set(ColorSpace, spaces);
        }

        var sheet = new PdfDictionary(8);
        sheet.Set(PdfName.Type, PdfName.Page);
        sheet.Set(PdfName.Parent, PdfObjectCopier.Own(parent));
        sheet.Set(PdfName.MediaBox, ContentMatrix.ToArray(new PdfRectangle(0, 0, size.Width, size.Height)));
        // The paper as it is cut: PDF/X, whose claim a document keeps, asks each page for it.
        sheet.Set(TrimBox, ContentMatrix.ToArray(new PdfRectangle(0, 0, size.Width, size.Height)));
        sheet.Set(PdfName.Resources, resources);

        if (_content.Length > 0)
        {
            sheet.Set(PdfName.Contents, copier.WriteOnce(Compressed(_content)));
        }

        if (_group is not null)
        {
            sheet.Set(Group, _group);
        }

        if (_links.Count > 0)
        {
            sheet.Set(PdfName.Annots, _links);
        }

        copier.WriteObject(target, sheet, buffer);
        _ = _content.Clear();
        _appearances.Clear();
        (_drawn, _layers, _links, _group) = (new PdfDictionary(), new PdfDictionary(), [], null);
    }

    private static PdfStream Compressed(StringBuilder content)
    {
        using var compressed = new MemoryStream();

        using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            foreach (var chunk in content.GetChunks())
            {
                deflate.Write(Encoding.ASCII.GetBytes(chunk.ToArray()));
            }
        }

        var dictionary = new PdfDictionary(2);
        dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
        return new PdfStream(dictionary, PdfStreamData.FromMemory(compressed.GetBuffer().AsMemory(0, (int)compressed.Length)));
    }

    /// <summary>Carries the links of <paramref name="page"/>, and reports its other annotations.</summary>
    private void Carry(PdfPage page, byte[] buffer)
    {
        if (page.Dictionary.GetRaw(PdfName.Annots) is not { } listed)
        {
            return;
        }

        var kept = copier.Destinations!.KeptOf(listed, page.Index.Value, out var given);
        var dropped = 0;

        if (given && !pages.Flattens)
        {
            Report(page.Index, "has its annotations in an array another page has too: the sheet holds them once, where that page lies.");
            return;
        }

        var placement = pages.Placements[page.Index.Value];
        var values = document.Annotations.ValuesToEdit();
        _lost = default;
        _seen.Clear();

        // The tree may list one page many times, as pages may one array: what is written in it is there once.
        var isFirst = !given && (page.Id is not { } id || _files.Add(id));

        if (given && listed.AsArray() is { } shared)
        {
            // Its links are on the sheet of the page that had it first: what is drawn is drawn on each.
            kept = shared;
            _ = _forms.Read(_ends.Of((PdfReference)listed), ((long)CoordinateCost * shared.Count) + PageResources.WeightOf(shared));
        }

        foreach (var element in kept ?? [])
        {
            copier.Check();
            dropped += (!given && Carry(element, page.Index, placement)) || (pages.Flattens && Draws(element, page, placement, values, isFirst, buffer)) ? 0 : 1;
        }

        foreach (var (code, message) in _lost.Entries())
        {
            entries.Add(new PdfOperationEntry(code, message, page.Index));
        }

        if (dropped > 0)
        {
            Report(page.Index, string.Create(
                CultureInfo.InvariantCulture, $"has {CountText.Of(dropped, "annotation", "annotations")} the sheet does not hold: only links on what the page shows are carried, each once{(pages.Flattens ? ", and what a printer shows is drawn" : "")}."));
        }
    }

    /// <summary>Carries annotation <paramref name="element"/> where it is a link, and says whether nothing of it is lost.</summary>
    private bool Carry(PdfObject element, PdfPageIndex page, in PagePlacement placement)
    {
        var id = (element as PdfReference)?.Id;
        var value = id is { } held ? copier.Read(held) : element;

        if (value is PdfNull || (id is { } met && _carried.TryGetValue(met, out var first) && first == page))
        {
            return true;
        }

        if (value is not PdfDictionary annotation || annotation.GetRaw(PdfName.Subtype) is not PdfName subtype || subtype != Link
            || (id is { } known && (copier.IsPage(known) || copier.WritesNothing(known) || copier.Copied(known))))
        {
            return false;
        }

        if (annotation.GetRaw(QuadPoints) is PdfReference shared && shared.Resolve() is PdfArray points)
        {
            _ = _forms.Read(_ends.Of(shared), (long)CoordinateCost * points.Count);
        }

        if (!placement.TryPlace(annotation, out var rectangle, out var quadPoints))
        {
            return false;
        }

        if (placement.ScalesBorders)
        {
            WeighBorders(annotation);
        }

        if (id is not { } source)
        {
            var link = annotation.Clone();
            link.Set(Rect, rectangle);
            _ = link.Remove(QuadPoints);

            if (quadPoints is not null)
            {
                link.Set(QuadPoints, quadPoints);
            }

            foreach (var (key, border) in placement.Borders(annotation))
            {
                link.Set(key, border);
            }

            _links.Add(copier.WriteOnce(link));
            return true;
        }

        copier.Replace(source, Rect, rectangle);

        if (quadPoints is null)
        {
            copier.LeaveOut(source, QuadPoints);
        }
        else
        {
            copier.Replace(source, QuadPoints, quadPoints);
        }

        foreach (var (key, border) in placement.Borders(annotation))
        {
            // A dictionary, or a list that holds one of dashes, is no value an entry is replaced by: it is an object of its own.
            copier.Replace(source, key, border is PdfArray lengths && lengths.All(length => length is not PdfArray) ? border : copier.WriteOnce(border));
        }

        // False for one a node of the page tree is too: it is written as nothing.
        if (!copier.TryMap(source, out var target))
        {
            return false;
        }

        _carried.Add(source, page);
        _links.Add(PdfObjectCopier.Own(target));
        return true;
    }

    /// <summary>Draws annotation <paramref name="element"/> where a printer shows it, and says whether nothing of what it shows is lost.</summary>
    private bool Draws(PdfObject element, PdfPage page, in PagePlacement placement, AnnotationValues values, bool isFirst, byte[] buffer)
    {
        if (element.AsDictionary() is not { } dictionary || dictionary.GetName(PdfName.Subtype) is not { } subtype)
        {
            return false;
        }

        // A window is the viewer's; and an annotation listed twice is drawn once.
        if (subtype == Popup || (element is PdfReference listed && !_seen.Add(listed.Target())))
        {
            return true;
        }

        if (element is PdfReference again)
        {
            _ = _forms.Read(again.Target(), PageResources.WeightOf(dictionary));
        }

        if (document.Annotations.Read(page.Index, page.Id, element, 0, values) is not { } annotation || annotation is PdfLinkAnnotation or PdfWidgetAnnotation
            || !AnnotationFlattener.IsSeen(annotation, PdfFlattenMode.AsPrinted) || AnnotationFlattener.FormOf(dictionary) is not { } form
            || !TryMapForm(form, buffer, out var target))
        {
            return false;
        }

        _lost = _lost.With(_descriptions ??= new DefaultDescription(document, (form, size) => _forms.Read(form, size)), annotation, dictionary);

        foreach (var file in (element is PdfReference shown ? _files.Add(shown.Target()) : isFirst) ? PdfAttachmentCollection.FilesOf(dictionary, _files) : [])
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.AnnotateAttachmentRemoved,
                $"The file {PdfAttachmentCollection.NameOf(file)} is not on the sheets: the annotation that held it is drawn.",
                page.Index,
                (element as PdfReference)?.Target()));
        }

        if (AnnotationFlattener.PlacementOf(annotation, dictionary, form, page.Rotate) is not { } drawing)
        {
            return true;
        }

        if (!_appearances.TryGetValue(target, out var name))
        {
            name = string.Create(CultureInfo.InvariantCulture, $"P{_drawn.Count + 1}");
            _drawn.Set(PdfName.Get(name), PdfObjectCopier.Own(target));
            _appearances.Add(target, name);
        }

        var bounds = placement.Bounds;
        var layer = dictionary.GetRaw(OC).AsDictionary() is null ? null : dictionary.GetRaw(OC);
        _ = _content.Append("q ");
        Write(new PdfArray([
            ContentMatrix.Number(bounds.Left, 4), ContentMatrix.Number(bounds.Bottom, 4), ContentMatrix.Number(bounds.Width, 4), ContentMatrix.Number(bounds.Height, 4)]));
        _ = _content.Append("re W n ");

        if (layer is not null)
        {
            var group = string.Create(CultureInfo.InvariantCulture, $"L{_layers.Count + 1}");
            _layers.Set(PdfName.Get(group), LayerOf(annotation.Id, layer));
            _ = _content.Append("/OC /").Append(group).Append(" BDC ");
        }

        Write(new ContentMatrix(drawing.A, drawing.B, drawing.C, drawing.D, drawing.E, drawing.F).Then(placement.Matrix).ToArray());
        _ = _content.Append("cm /").Append(name).Append(layer is null ? " Do Q\n" : " Do EMC Q\n");
        return true;
    }

    /// <summary>Gives the object the layer of a drawn annotation is named by: one written in the annotation is written once, however many pages list that.</summary>
    private PdfObject LayerOf(PdfObjectId? annotation, PdfObject layer)
    {
        if (layer is PdfReference || annotation is not { } id)
        {
            return layer is PdfReference ? layer : copier.WriteOnce(layer);
        }

        if (!_annotationLayers.TryGetValue(id, out var written))
        {
            _annotationLayers.Add(id, written = copier.WriteOnce(layer));
        }

        return written;
    }

    /// <summary>Gives the object of the output an appearance is written as; false where it is written as nothing.</summary>
    private bool TryMapForm(PdfReference form, byte[] buffer, out PdfObjectId target)
    {
        var id = form.Target();

        if (form.Resolve() is not PdfStream stream || AnnotationFlattener.IsForm(stream.Dictionary))
        {
            return copier.TryMap(id, out target);
        }

        if (!_made.TryGetValue(id, out target))
        {
            // An annotation's is a form whatever it says; what a page draws is not.
            var said = stream.Dictionary.Clone();
            said.Set(PdfName.Subtype, Form);
            target = copier.WriteForm(said, stream.Data, buffer);
            _made.Add(id, target);
        }

        return true;
    }

    /// <summary>Counts the long lists that say the border of a link, where another link may name them too: each has its own on the sheet.</summary>
    private void WeighBorders(PdfDictionary link)
    {
        var (border, style) = (link.GetRaw(Border), link.GetRaw(BorderStyle));
        Weigh(border);
        Weigh(border.AsArray() is { Count: > 3 } lengths ? lengths[3] : null, border as PdfReference);
        Weigh(style.AsDictionary().GetRaw(D), style as PdfReference);

        void Weigh(PdfObject? list, PdfReference? holder = null)
        {
            // One no reference leads to is written in the link itself, and read once with it.
            if (list.AsArray() is { Count: > Few } numbers && (list as PdfReference ?? holder) is { } shared)
            {
                _ = _forms.Read(_ends.Of(shared), (long)CoordinateCost * numbers.Count);
            }
        }
    }

    private void Write(PdfArray numbers)
    {
        foreach (var number in numbers)
        {
            _ = _content.Append(number).Append(' ');
        }
    }

    private void Report(PdfPageIndex page, string what) =>
        entries.Add(new(PdfOperationCode.ImposedAnnotationsDropped, string.Create(CultureInfo.InvariantCulture, $"The page at index {page.Value} {what}"), page));
}
