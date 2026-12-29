using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M09's changes of geometry held to qpdf: the boxes it reads on every page fitted to A4, and what <c>qpdf --check</c> says of the file.</summary>
[Collection(RefereeCollection.Name)]
public class PageGeometryQpdfRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private static readonly string[] Boxes = ["/MediaBox", "/CropBox", "/BleedBox", "/TrimBox", "/ArtBox"];

    public static TheoryData<string> Fitted => GeometryOutput.Fitted;

    [Theory]
    [MemberData(nameof(Fitted))]
    public async Task Every_page_fitted_has_a4_boxes_and_no_user_unit(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = GeometryOutput.Write(output, file, "fit-qpdf", pages => pages.FitTo(PdfPageSize.A4));

        (await CheckAsync(path)).Should().BeLessThanOrEqualTo(await CheckAsync(file), $"{file} has no fault it had not");

        // 3 is qpdf's exit code for warnings.
        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--json", "--json-key=pages", "--json-key=qpdf", referee.Map(path));
        exitCode.Should().BeOneOf([0, 3], stderr);
        using var answer = JsonDocument.Parse(stdout);
        var objects = answer.RootElement.GetProperty("qpdf")[1];
        var faults = new List<string>();

        foreach (var listed in answer.RootElement.GetProperty("pages").EnumerateArray())
        {
            var number = listed.GetProperty("object").GetString()!;
            var page = objects.GetProperty($"obj:{number}").GetProperty("value");
            var media = Box(page.GetProperty("/MediaBox"));

            if (media[0] != 0 || media[1] != 0 || !GeometryOutput.IsA4(media[2], media[3]) || page.TryGetProperty("/UserUnit", out _))
            {
                faults.Add($"page {number}: {page}");
            }

            // The visible page fills the sheet; a box within it keeps to it.
            foreach (var name in Boxes)
            {
                if (page.TryGetProperty(name, out var value) && Box(value) is var box &&
                    (name == "/CropBox" ? !box.SequenceEqual(media) : box[0] < 0 || box[1] < 0 || box[2] > media[2] || box[3] > media[3]))
                {
                    faults.Add($"page {number}: {name} {value}");
                }
            }
        }

        faults.Should().BeEmpty(file);

        static double[] Box(JsonElement value) => [.. value.EnumerateArray().Select(number => number.GetDouble())];
    }

    /// <summary>Gives what <c>qpdf --check</c> concludes, from no fault to errors.</summary>
    private async Task<int> CheckAsync(string path) => RewriteRefereeTests.Rank((await referee.RunAsync("qpdf", "--check", referee.Map(path))).ExitCode);
}
