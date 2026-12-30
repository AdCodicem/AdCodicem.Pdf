using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>A document whose pages each draw a mark of their own, imposed, and what its sheets hold read back.</summary>
internal static class ImposedDocument
{
    /// <summary>The object of a page, by its index: 10, 20, 30…; its content is the object after.</summary>
    public static int PageNumber(int page) => 10 * (page + 1);

    /// <summary>Gives a document of pages, each given its own entries beside its <c>/Contents</c>; a page with no <c>/MediaBox</c> is 200 by 300 points.</summary>
    public static byte[] Of(string[] pages, string catalog = "", Action<TestPdfBuilder>? more = null, string trailer = "")
    {
        var file = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>")
            .WithObject(2, $"<< /Type /Pages /Count {pages.Length} /MediaBox [0 0 200 300] /Kids [{string.Join(' ', pages.Select((_, i) => $"{PageNumber(i)} 0 R"))}] >>");

        for (var i = 0; i < pages.Length; i++)
        {
            _ = file.WithObject(PageNumber(i), $"<< /Type /Page /Parent 2 0 R /Contents {PageNumber(i) + 1} 0 R {pages[i]} >>")
                .Stream(PageNumber(i) + 1, "", $"% page {i}\nq 0 0 1 1 re f Q");
        }

        more?.Invoke(file);
        return file.BuildClassic(1, trailerEntries: trailer.Length == 0 ? null : trailer);
    }

    /// <summary>Gives a document of <paramref name="count"/> pages alike.</summary>
    public static byte[] Of(int count, string catalog = "") => Of([.. Enumerable.Repeat("", count)], catalog);

    /// <summary>
    /// Gives a document of two pages that has none once they are read: another number is where its entry says the first is, so that the index
    /// is rebuilt, and a scan does not find the page tree, whose header follows an <c>endobj</c> with nothing between.
    /// </summary>
    public static byte[] LostOnceRebuilt()
    {
        var file = Of(2);
        file[file.AsSpan().IndexOf("\n10 0 obj"u8) + 1] = (byte)'6';
        file[file.AsSpan().IndexOf("\n2 0 obj"u8)] = (byte)'4';
        return file;
    }

    /// <summary>
    /// Gives a document of two pages that has the second alone once the content of the first is read: the index is rebuilt as that of
    /// <see cref="LostOnceRebuilt"/>, and the scan finds another page tree, which the index does not list.
    /// </summary>
    public static byte[] FirstLostOnceRebuilt()
    {
        var file = Of(2);
        file[file.AsSpan().IndexOf("\n11 0 obj"u8) + 1] = (byte)'6';
        return [.. file, .. Encoding.Latin1.GetBytes($"\n2 0 obj\n<< /Type /Pages /Count 1 /MediaBox [0 0 200 300] /Kids [{PageNumber(1)} 0 R] >>\nendobj\n")];
    }

    /// <summary>Imposes <paramref name="file"/>.</summary>
    public static (byte[] Output, PdfOperationReport Report, IPdfImpositionPlan Plan) Impose(byte[] file, Action<PdfImpositionOptionsBuilder> configure, PdfReaderOptions? reading = null)
    {
        using var document = new PdfReader(reading ?? PdfReaderOptions.Default).Open(file);
        var imposer = new PdfImposer(configure);
        var plan = imposer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        var report = imposer.Write(plan, output, cancellationToken: TestContext.Current.CancellationToken);
        return (output.ToArray(), report, plan);
    }

    /// <summary>Gives the page each cell of each sheet of <paramref name="plan"/> holds, by its index; -1 for a blank one.</summary>
    public static int[][] Cells(IPdfImpositionPlan plan) =>
        [.. plan.Sheets.Select(sheet => sheet.Cells.Select(cell => cell is PdfImposedPage page ? page.Page.Value : -1).ToArray())];

    /// <summary>Gives the page each form a sheet of <paramref name="document"/> draws was, in the order its content draws them.</summary>
    public static int[] Drawn(PdfDocument document, int sheet)
    {
        var page = document.Pages[(PdfPageIndex)sheet];
        var forms = page.Resources.GetDictionary(PdfName.XObject);
        var drawn = new List<int>();

        foreach (var line in PageContent(page).Split('\n').Where(line => line.EndsWith(" Do Q", StringComparison.Ordinal)))
        {
            var name = line.Split(' ')[^3][1..];
            var form = (PdfStream)forms!.Get(PdfName.Get(name))!;
            var text = Encoding.Latin1.GetString(form.Decode().Span);
            drawn.Add(int.Parse(text.Split('\n')[0].AsSpan("% page ".Length), CultureInfo.InvariantCulture));
        }

        return [.. drawn];
    }

    /// <summary>Gives a page's content, decoded.</summary>
    public static string PageContent(PdfPage page) => page.Dictionary.Get(PdfName.Contents) is PdfStream content ? Encoding.Latin1.GetString(content.Decode().Span) : string.Empty;

    /// <summary>Gives an entry by its name, resolved.</summary>
    public static PdfObject? Entry(this PdfDictionary dictionary, string name) => dictionary.Get(PdfName.Get(name));

    /// <summary>Gives an array's numbers.</summary>
    public static double[] Numbers(PdfObject? array) => [.. ((PdfArray)array!.Resolve()).Select(item => item.AsNumber()!.Value)];
}
