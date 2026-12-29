using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Documents generated for a test, and what is read of them.</summary>
internal static class GeneratedText
{
    /// <summary>Helvetica at 10 points: a character is as many hundredths of a point wide as its width in thousandths says.</summary>
    public static readonly PdfTextStyle Helvetica = PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Helvetica).OfSize(10).Build();

    /// <summary>Generates a document, uncompressed unless the options say otherwise, whose pages <paramref name="draw"/> draws.</summary>
    public static (byte[] File, PdfOperationReport Report) Generate(Action<IPdfDocumentWriter> draw, PdfGenerationOptions? options = null, IPdfFontRegistry? fonts = null)
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator(options ?? new PdfGenerationOptions { Compress = false }, fonts).Begin(output);
        draw(document);
        var report = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        return (output.ToArray(), report);
    }

    /// <summary>Gives the lines of the content of a page <paramref name="draw"/> draws on.</summary>
    public static string[] Content(Action<IPdfPageWriter> draw) => [.. Content(Generate(document => draw(document.AddPage(PdfPageSize.A4))).File)];

    /// <summary>Gives the lines of the content of a file's first page, stored uncompressed.</summary>
    public static string[] Content(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        var stream = document.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents).Should().BeOfType<PdfStream>().Subject;
        return Encoding.Latin1.GetString(stream.GetRawBytes().Span).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
