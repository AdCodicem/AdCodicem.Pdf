using System.IO.Compression;
using System.Text.Json;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Tests.Text.Lines;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what the HTML engine draws to what Chromium prints of the same page with the same fonts, both drawn by MuPDF.</summary>
/// <remarks>
/// At 150 dpi, at most 0.02 % of the pixels differ, and no region of touching ones holds more than 72. That is between the two thresholds there are. A letter moved by a tenth of a point is past the
/// regression threshold, and Chromium rounds the width of each text up to a 64th of a pixel: half of the pages are the same to the pixel, and the others have up to 0.014 % and 60. The cross-engine
/// one of M09 lets the letters of a word change places: that is 0.023 % and 121.
/// </remarks>
[Collection(ChromiumRefereeCollection.Name)]
public class ChromiumRenderingRefereeTests(ChromiumRefereeContainer chromium, PythonRefereeContainer referee, RefereeOutput output) : IClassFixture<PythonRefereeContainer>
{
    private const double MostDiffering = 0.0002;
    private const int LargestRegion = 72;

    /// <summary>Each of the lines whose letters <c>BidiPlaceTests</c> has the places of, and letters with their points.</summary>
    [Fact]
    public async Task Lines_read_both_ways_are_drawn_as_chromium_does()
    {
        string[] bodies = [.. ChromiumLines.Read("chromium-bidi-lines.txt").Select(static one => one.Asked), "<div dir=rtl style=\"width: 200px\">אָב גֵּד abc</div>"];

        (await CompareAsync("bidi", bodies, bodies)).Index().Where(static page => page.Item.Share > MostDiffering || page.Item.Region > LargestRegion || page.Item.Blank)
            .Select(page => $"{bodies[page.Index]}: {page.Item}").Should().BeEmpty();
    }

    /// <summary>The comparison tells a line in the order it is written from the same in the order it is read.</summary>
    [Fact]
    public async Task A_line_in_another_order_is_told_from_the_line()
    {
        static string Line(string bidi) => $"<div style=\"width: 300px; unicode-bidi: {bidi}\">one אבג דהו two</div>";

        (await CompareAsync("bidi-order", [Line("bidi-override")], [Line("normal")])).Should().ContainSingle(static page => page.Region > LargestRegion);
    }

    private async Task<Difference[]> CompareAsync(string name, IReadOnlyList<string> ours, IReadOnlyList<string> theirs)
    {
        Assert.SkipWhen(chromium.Unavailable is not null, chromium.Unavailable ?? string.Empty);
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var (mine, other, list) = (output.PathOf($"{name}-ours.pdf"), output.PathOf($"{name}-chromium.pdf"), output.PathOf($"{name}-compare.txt"));

        // A page each, of 800 by 1000 CSS pixels, which is how ours are drawn.
        var html = $"<!doctype html><style>@page {{ size: 800px 1000px; margin: 0 }} {FontFace("Liberation Serif", Liberation())} {FontFace("Noto Sans Arabic", await File.ReadAllBytesAsync(TestFonts.PathOf(TestFonts.NotoSansArabic), token))} " +
            $"section + section {{ break-before: page }}</style>{BidiPages.Start}{string.Concat(theirs.Select(static body => $"<section>{BidiPages.Unescape(body)}</section>"))}";
        await File.WriteAllBytesAsync(other, (await new ChromiumReferee(chromium, output).PrintAsync([html])).Single(), token);
        await File.WriteAllBytesAsync(mine, BidiPages.Draw(ours), token);
        await File.WriteAllTextAsync(list, $"{referee.Map(mine)}\t{referee.Map(other)}\t1\t1\n", token);

        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", "compare", referee.Map(list));
        exitCode.Should().Be(0, stderr);
        var pages = JsonSerializer.Deserialize<Difference[]?[]>(stdout, JsonSerializerOptions.Web)!.Single();
        pages.Should().HaveSameCount(ours, "Chromium prints a page for each, of the same size");

        return pages!;
    }

    private static string FontFace(string family, byte[] file) => $"@font-face {{ font-family: '{family}'; src: url(data:font/ttf;base64,{Convert.ToBase64String(file)}) }}";

    private static byte[] Liberation()
    {
        using var compressed = typeof(PdfLiberationFontsExtensions).Assembly.GetManifestResourceStream("LiberationSerif-Regular.ttf.br")!;
        using var font = new BrotliStream(compressed, CompressionMode.Decompress);
        using var file = new MemoryStream();
        font.CopyTo(file);

        return file.ToArray();
    }

    private sealed record Difference(double Share, int Region, bool Blank);
}
