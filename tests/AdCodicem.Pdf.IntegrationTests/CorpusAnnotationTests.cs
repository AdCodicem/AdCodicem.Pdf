using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M11's annotations on the corpus, held to what pikepdf, pdf.js, PyMuPDF and MuPDF read and draw of them.</summary>
[Collection(PythonRefereeCollection.Name)]
public partial class CorpusAnnotationTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, RefereeOutput output) : IClassFixture<PdfJsRefereeContainer>
{
    /// <summary>How far apart two readers' numbers may be: pdf.js keeps some in single precision.</summary>
    private const double Near = 0.001;

    /// <summary>The committed documents that list annotations, encrypted ones waiting for M16.</summary>
    private static string[] Annotated => [.. Corpus.PathsWhere(document => document.Origin != "remote" && document.Expect.Annotations is not null && !document.Expect.Encrypted)];

    [Fact]
    public async Task Every_annotation_is_listed_as_referees_list_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var files = Annotated;
        var ours = files.Select(Read).ToArray();
        var list = output.PathOf("annotations-listed.txt");
        await File.WriteAllLinesAsync(list, files.Select(referee.Map), TestContext.Current.CancellationToken);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pikepdf_referee.py", ["annotations", referee.Map(list)]);
        exitCode.Should().Be(0, stderr);
        using var answer = JsonDocument.Parse(stdout);
        var theirs = answer.RootElement.GetProperty("documents");
        theirs.GetArrayLength().Should().Be(files.Length);

        for (var at = 0; at < files.Length; at++)
        {
            Compare(files[at], ours[at], [.. theirs[at].GetProperty("annotations").EnumerateArray()], isPikepdf: true);
        }

        ours.Sum(annotations => annotations.Count).Should().BeGreaterThan(1_400);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var views = await new PdfJsReferee(viewer).AnswerAsync("annotations", files);
        using var scope = new AssertionScope();

        for (var at = 0; at < files.Length; at++)
        {
            // pdf.js puts some kinds first: the annotations are paired by page and object, those that are none in the page's order.
            Compare(
                files[at],
                [.. ours[at].OrderBy(annotation => (int)annotation.Page).ThenBy(annotation => annotation.Id?.Number ?? 0)],
                [.. views[at].GetProperty("annotations").EnumerateArray().OrderBy(annotation => annotation.GetProperty("page").GetInt32()).ThenBy(annotation => Number(annotation, "object") ?? 0)],
                isPikepdf: false);
        }
    }

    private static List<PdfAnnotation> Read(string file)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        return [.. document.Annotations];
    }

    private static void Compare(string file, List<PdfAnnotation> ours, List<JsonElement> theirs, bool isPikepdf)
    {
        var who = $"{file}, by {(isPikepdf ? "pikepdf" : "pdf.js")}";
        theirs.Should().HaveCount(ours.Count, who);
        using var scope = new AssertionScope();
        var popups = ours.OfType<PdfPopupAnnotation>().Where(popup => popup.Id is not null).ToDictionary(popup => popup.Id!.Value.Number);

        for (var i = 0; i < ours.Count; i++)
        {
            var (our, their) = (ours[i], theirs[i]);
            var why = $"{who}, annotation {i}";
            ((int)our.Page).Should().Be(their.GetProperty("page").GetInt32(), why);
            our.Id?.Number.Should().Be(Number(their, "object"), why);
            (our.Subtype?.Value ?? string.Empty).Should().Be(their.GetProperty("subtype").GetString(), why);
            ((int)our.Flags).Should().Be(their.GetProperty("flags").GetInt32(), why);

            if (their.GetProperty("area") is { ValueKind: JsonValueKind.Array } area)
            {
                var given = our.Area ?? default;
                double[] corners = [given.Left, given.Top, given.Right, given.Bottom];
                double[] drawn = [area[0].GetDouble(), area[3].GetDouble(), area[2].GetDouble(), area[1].GetDouble()];

                // pdf.js gives a note with no appearance the size of the icon it draws, from the upper-left corner.
                for (var corner = 0; corner < (!isPikepdf && our is PdfNoteAnnotation { HasAppearance: false } ? 2 : 4); corner++)
                {
                    corners[corner].Should().BeApproximately(drawn[corner], Near, why);
                }
            }

            // pdf.js gives a popup the text of what it is the window of.
            if (isPikepdf || our is not PdfPopupAnnotation)
            {
                Text(their, "contents").ReplaceLineEndings("\n").Should().Be((our.Contents ?? string.Empty).ReplaceLineEndings("\n"), why);
            }

            if (our is PdfMarkupAnnotation markup)
            {
                Text(their, "by").Should().Be(markup.Author ?? string.Empty, why);
                (markup.Parent?.Id.Number).Should().Be(Number(their, "answers"), why);

                if (markup.Parent is { } parent)
                {
                    (parent.Relation == PdfAnnotationRelation.Group ? "Group" : "R").Should().Be(their.GetProperty("relation").GetString(), why);
                }
            }

            if (Number(their, "popup") is { } popup)
            {
                popups.Should().ContainKey(popup, why).WhoseValue.Parent.Should().Be(our.Id, why);
            }

            if (isPikepdf)
            {
                our.Layer.Should().Be(their.GetProperty("layer").GetString(), why);
            }
        }
    }

    private static int? Number(JsonElement annotation, string name) => annotation.GetProperty(name) is { ValueKind: JsonValueKind.Number } number ? number.GetInt32() : null;

    private static string Text(JsonElement annotation, string name) => annotation.GetProperty(name).GetString() ?? string.Empty;
}
