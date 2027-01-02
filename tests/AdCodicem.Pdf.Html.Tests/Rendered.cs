using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>A document rendered, and what its pages show.</summary>
/// <param name="Bytes">The PDF.</param>
/// <param name="Result">What the render says of it.</param>
internal sealed partial record Rendered(byte[] Bytes, PdfRenderResult Result)
{
    /// <summary>Renders a text.</summary>
    public static Task<Rendered> Of(string html, Action<PdfRenderOptionsBuilder>? configure = null) => Of(HtmlSource.FromText(html), configure);

    /// <summary>Renders a source.</summary>
    public static Task<Rendered> Of(HtmlSource source, Action<PdfRenderOptionsBuilder>? configure = null) => Of(source, new PdfRenderer(configure ?? (static _ => { })));

    /// <summary>Renders a source with a renderer of its own.</summary>
    public static async Task<Rendered> Of(HtmlSource source, PdfRenderer renderer)
    {
        using var output = new AsyncOnlyWriteStream();
        var result = await renderer.RenderAsync(source, output, cancellationToken: TestContext.Current.CancellationToken);
        return new Rendered(output.Written, result);
    }

    /// <summary>What a page draws, a text object for each text of one look.</summary>
    public List<ShownText> Shown(int page = 0) => ShownText.Of(Bytes, page);

    /// <summary>The lines of a page, from its top.</summary>
    public List<string> Lines(int page = 0) => [.. Shown(page).GroupBy(text => text.Y).OrderByDescending(line => line.Key).Select(line => string.Concat(line.Select(text => text.Text)))];

    /// <summary>The lines of every page.</summary>
    public List<string> AllLines() => [.. Enumerable.Range(0, Result.PageCount).SelectMany(Lines)];

    /// <summary>The operators of a page.</summary>
    public string Content(int page = 0)
    {
        using var document = new PdfReader().Open(Bytes);
        return Encoding.Latin1.GetString(((PdfStream)document.Pages[(PdfPageIndex)page].Dictionary.Get(PdfName.Contents)!).Decode().Span);
    }

    /// <summary>The operators of a page, with those of each drawing the pages share where the page has it.</summary>
    public string WholeContent(int page = 0)
    {
        using var document = new PdfReader().Open(Bytes);
        var drawings = (PdfDictionary?)document.Pages[(PdfPageIndex)page].Resources.Get(PdfName.XObject);

        return DrawingName().Replace(Content(page), match => Encoding.Latin1.GetString(((PdfStream)drawings!.Get(PdfName.Get(match.Groups[1].Value))!).Decode().Span));
    }

    [GeneratedRegex("/([^ ]+) Do")]
    private static partial Regex DrawingName();

    /// <summary>The size of a page, as the document says it.</summary>
    public PdfRectangle MediaBox(int page = 0)
    {
        using var document = new PdfReader().Open(Bytes);
        return document.Pages[(PdfPageIndex)page].MediaBox;
    }
}
