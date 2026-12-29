using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Documents whose pages draw a page brought from another (<see cref="PageOverlay"/>), and what they hold once saved.</summary>
internal static class OverlaidDocument
{
    private static readonly PdfName Overlaid = PdfName.Get("Overlaid");

    /// <summary>Has page <paramref name="page"/> of <paramref name="document"/> draw <paramref name="form"/> after its content, alone in its resources.</summary>
    public static void Draw(PdfDocument document, int page, PageForm form)
    {
        var target = document.Pages[(PdfPageIndex)page];
        var id = document.Pages.Listed()[page].Id;
        var forms = new PdfDictionary(1);
        forms.Set(Overlaid, form.Target!.Reference);
        var resources = new PdfDictionary(1);
        resources.Set(PdfName.XObject, forms);
        var content = new PdfStream(new PdfDictionary(0), PdfStreamData.FromMemory(Encoding.Latin1.GetBytes("q /Overlaid Do Q")));
        var edited = target.Dictionary.Clone();
        edited.Set(PdfName.Contents, document.AddObject(content));
        edited.Set(PdfName.Resources, resources);
        document.SetObject(id, edited);
    }

    /// <summary>Saves <paramref name="document"/>, and opens what was written.</summary>
    public static (PdfDocument Written, PdfSaveResult Result) Save(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode });
        return ((PdfDocument)new PdfReader().Open(output.ToArray()), result);
    }

    /// <summary>Gives the form page <paramref name="page"/> draws.</summary>
    public static PdfStream Form(PdfDocument written, int page = 0) =>
        (PdfStream)written.Pages[(PdfPageIndex)page].Resources.GetDictionary(PdfName.XObject)!.Get(Overlaid)!;
}
