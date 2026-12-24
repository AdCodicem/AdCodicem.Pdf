using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// A page the page tree lists again, held to qpdf and poppler (#1214): the parts of a split are sound and show, one after the
/// other, what the document shows; the volume of a portfolio shows each of its own pages once.
/// </summary>
[Collection(RefereeCollection.Name)]
public class RepeatedPageRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task The_parts_of_a_split_show_every_page_the_document_does_in_its_order()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var source = output.PathOf("repeated-page.pdf");
        await File.WriteAllBytesAsync(source, Listing(string.Empty), TestContext.Current.CancellationToken);
        using var document = new PdfReader().Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var splitter = new PdfSplitter(split => split.SplitByOutline());
        var plan = splitter.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var paths = plan.Parts.Select(part => output.PathOf(string.Create(CultureInfo.InvariantCulture, $"repeated-page-{part.Index}.pdf"))).ToList();
        _ = splitter.Write(plan, PdfSplitOutput.To(part => File.Create(paths[part.Index])), cancellationToken: TestContext.Current.CancellationToken);

        var shown = new List<string>();

        foreach (var path in paths)
        {
            shown.Add(await ShownAsync(path));
        }

        shown.Should().Equal("Alpha Beta", "Alpha Gamma");
        string.Join(' ', shown).Should().Be(await TextAsync(source));
    }

    [Fact]
    public async Task The_volume_of_a_portfolio_shows_each_of_its_own_pages_once()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        using var document = new PdfReader().Open(Listing("/Collection << >>"), cancellationToken: TestContext.Current.CancellationToken);
        var unpacker = new PdfUnpacker(options => options.KeepCoverPages());
        using var plan = unpacker.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var path = output.PathOf("repeated-page-volume.pdf");

        using (var file = File.Create(path))
        {
            _ = unpacker.Write(plan, file, cancellationToken: TestContext.Current.CancellationToken);
        }

        (await ShownAsync(path)).Should().Be("Alpha Beta Gamma");
    }

    /// <summary>A document whose pages say Alpha, Beta, Alpha and Gamma, the first and the third one object, under one bookmark.</summary>
    private static byte[] Listing(string catalog)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Outlines 30 0 R {catalog} >>")
            .WithObject(2, "<< /Type /Pages /Kids [10 0 R 11 0 R 10 0 R 12 0 R] /Count 4 /MediaBox [0 0 200 200] /Resources << /Font << /F 3 0 R >> >> >>")
            .WithObject(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .WithObject(30, "<< /Type /Outlines /First 31 0 R /Last 31 0 R /Count 1 >>")
            .WithObject(31, "<< /Title (All) /Parent 30 0 R /Dest [10 0 R /Fit] >>");
        string[] texts = ["Alpha", "Beta", "Gamma"];

        for (var i = 0; i < texts.Length; i++)
        {
            var content = $"BT /F 20 Tf 20 100 Td ({texts[i]}) Tj ET";
            builder
                .WithObject(10 + i, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent 2 0 R /Contents {20 + i} 0 R >>"))
                .WithObject(20 + i, string.Create(CultureInfo.InvariantCulture, $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream"));
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>Has qpdf check the file at <paramref name="path"/>, and gives the text poppler reads of its pages.</summary>
    private async Task<string> ShownAsync(string path)
    {
        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        exitCode.Should().Be(0, $"{stdout}{stderr}");
        return await TextAsync(path);
    }

    private async Task<string> TextAsync(string path)
    {
        var (exitCode, stdout, stderr) = await referee.RunAsync("pdftotext", referee.Map(path), "-");
        exitCode.Should().Be(0, stderr);
        return string.Join(' ', stdout.Split((char[])[' ', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries));
    }
}
