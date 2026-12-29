using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M09's changes of geometry held to pdf.js: every link lies, and every link and bookmark opens, at the same point of its page as shown.</summary>
/// <remarks>The documents are written first, then read in one run of the referee: starting Node costs more than reading one.</remarks>
[Collection(PdfJsRefereeCollection.Name)]
public class PageGeometryPdfJsRefereeTests(PdfJsRefereeContainer referee, RefereeOutput output)
{
    private readonly PdfJsReferee _pdfjs = new(referee);

    [Fact]
    public async Task Links_and_bookmarks_open_the_same_point_of_pages_fitted_or_written_as_shown()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var paths = new List<string>();

        foreach (var file in GeometryOutput.Fitted.Select(row => row.Data).Where(file => Corpus.Get(file).Origin != "remote"))
        {
            paths.AddRange(Corpus.PathOf(file), GeometryOutput.Write(output, file, "fit-pdfjs", pages => pages.FitTo(PdfPageSize.A4)));
        }

        foreach (var file in GeometryOutput.Turned.Select(row => row.Data).Where(file => Corpus.Get(file).Origin != "remote"))
        {
            paths.AddRange(Corpus.PathOf(file), GeometryOutput.Write(output, file, "flat-pdfjs", pages => pages.FlattenRotation()));
        }

        var answers = await _pdfjs.AnswerAsync("places", [.. paths]);
        var faults = new List<string>();
        var compared = new Dictionary<string, int>();

        for (var at = 0; at < paths.Count; at += 2)
        {
            var (before, after) = (Read(answers[at]), Read(answers[at + 1]));
            after.Places.Should().HaveSameCount(before.Places, paths[at]);

            foreach (var (from, to) in before.Places.Zip(after.Places))
            {
                var (size, now) = (before.Pages[from.Page], after.Pages[from.Page]);
                var (x, y) = GeometryOutput.Placement(size.Width, size.Height, now.Width, now.Height)(from.X ?? 0, from.Y ?? 0);
                compared[from.What] = compared.GetValueOrDefault(from.What) + (from.X is null && from.Y is null ? 0 : 1);

                if (to.What != from.What || to.Page != from.Page || Far(from.X, x, to.X) || Far(from.Y, y, to.Y))
                {
                    faults.Add(GeometryOutput.Line($"{Path.GetFileName(paths[at + 1])}: {from} is {to}, expected at {x}, {y}"));
                }
            }
        }

        faults.Should().BeEmpty();
        compared["link"].Should().BeGreaterThan(100);
        compared["link's target"].Should().BeGreaterThan(50);
        compared["bookmark's target"].Should().BeGreaterThan(10);

        static bool Far(double? from, double expected, double? to) => from is null != to is null || (to is { } value && Math.Abs(value - expected) > 0.5);
    }

    private static Shown Read(JsonElement answer) => answer.Deserialize<Shown>(JsonSerializerOptions.Web)!;

    private sealed record Shown(Size[] Pages, Place[] Places);

    private sealed record Size(double Width, double Height);

    private sealed record Place(string What, int Page, double? X, double? Y);
}
