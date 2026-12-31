using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>A square and its popup, placed in the structure of a tagged document as the library places those it writes.</summary>
public static class WindowedAnnotation
{
    /// <summary>Puts it on a page.</summary>
    public static (PdfObjectId Annotation, PdfObjectId Window) Put(PdfDocument document, PdfPageIndex index, PdfRectangle area)
    {
        var page = document.Pages[index].Id!.Value;
        var dictionary = ((PdfDictionary)document.GetObject(page)).Clone();
        var tag = AnnotationTag.For(document, page, dictionary)!;
        var annotation = Of("Square");
        annotation.Set(PdfName.Get("Contents"), PdfString.FromText("To check"));
        tag.Mark(annotation);
        var added = document.AddObject(annotation);
        var window = Of("Popup");
        window.Set(PdfName.Parent, added);
        tag.MarkWindow(window, annotation);
        var opened = document.AddObject(window);
        dictionary.Set(PdfName.Get("Annots"), new PdfArray([.. dictionary.GetArray(PdfName.Get("Annots")) ?? [], added, opened]));
        tag.Order(dictionary);
        document.SetObject(page, dictionary);
        tag.Put(index, added, isLink: false, opened);
        return (added.Target(), opened.Target());

        PdfDictionary Of(string subtype)
        {
            var made = new PdfDictionary(8);
            made.Set(PdfName.Type, PdfName.Get("Annot"));
            made.Set(PdfName.Subtype, PdfName.Get(subtype));
            made.Set(PdfName.Get("F"), PdfInteger.Create(4));
            made.Set(PdfName.Get("Rect"), new PdfArray([new PdfReal(area.Left), new PdfReal(area.Bottom), new PdfReal(area.Right), new PdfReal(area.Top)]));
            return made;
        }
    }
}
