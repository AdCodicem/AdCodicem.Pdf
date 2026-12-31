using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M11's annotations on the corpus, held to what pikepdf, pdf.js, PyMuPDF, MuPDF and veraPDF read, draw and say of them.</summary>
[Collection(PythonRefereeCollection.Name)]
public partial class CorpusAnnotationTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, VeraPdfContainer validator, RefereeOutput output)
    : IClassFixture<PdfJsRefereeContainer>, IClassFixture<VeraPdfContainer>
{
    /// <summary>How far apart two readers' numbers may be: pdf.js keeps some in single precision.</summary>
    private const double Near = 0.001;

    private const string Contract = "documents/contract/chromium-contract-fr.pdf";
    private const string Chapter = "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf";
    private const string Regulation = "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf";
    private const string Destination = "Kapitel03_Online_Entstehung_mtt-tmp204550.indd:.139822:1980";

    private static readonly PdfAnnotator Annotator = new();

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

    [Theory]
    [InlineData(Contract, "Droit applicable", 1, "page")]
    [InlineData(Chapter, "strategischen Umsetzung betraut sind und Publikationsprozesse planen und steuern", 2, "name")]
    [InlineData(Regulation, "COUNCIL REGULATION (EC) No 2866/98", 3, "uri")]
    public async Task Links_added_to_existing_pages_resolve_and_stay_tagged(string file, string phrase, int lines, string to)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var source = Corpus.PathOf(file);
        var asked = referee.Map(source);
        using var found = JsonDocument.Parse(await PyMuPdfReferee.AskAsync(referee, file, ["words", asked], ["phrase", asked, phrase]));
        var page = found.RootElement.GetProperty("page").GetInt32();
        PdfQuad[] quads = [.. found.RootElement.GetProperty("quads").EnumerateArray().Select(quad => Quad([.. quad.EnumerateArray().Select(corner => corner.GetDouble())]))];
        quads.Should().HaveCount(lines);
        PdfLinkTarget target = to switch
        {
            "page" => PdfLinkTarget.ToPage((PdfPageIndex)1),
            "name" => PdfLinkTarget.ToNamedDestination(Destination),
            _ => PdfLinkTarget.ToUri("https://eur-lex.europa.eu/eli/reg/1998/2866/oj"),
        };
        var path = output.PathOf($"annotation-link-{to}.pdf");
        int before;
        bool isTagged;

        using (var document = new PdfReader().Open(source, cancellationToken: TestContext.Current.CancellationToken))
        {
            before = document.Annotations.Count(annotation => annotation.Page.Value == page);
            Annotator.Add(document, (PdfPageIndex)page, PdfLink.Over(quads, target)).Should().BeOfType<PdfLinkAnnotation>().Which.Target.Should().BeOfType(target.GetType());
            var report = document.Save(path, cancellationToken: TestContext.Current.CancellationToken).Report;
            isTagged = report.Entries.Count(entry => entry.Code == PdfOperationCode.AnnotateTagAppended) == 1;
            report.Entries.Should().HaveCount(isTagged ? 1 : 0, "no claim is broken");
        }

        var annotations = (await new PikepdfReferee(referee).TaggedAnnotationsAsync(path))[0].Where(annotation => annotation.Page == page).ToList();
        annotations.Should().HaveCount(before + 1);
        annotations[^1].Should().Be(
            isTagged ? (page, "Link", to switch { "page" => "Page 2", "name" => Destination, _ => ((PdfUriTarget)target).Uri }, "Link", "S") : (page, "Link", null, null, annotations[^1].Tabs));

        if (validator.Unavailable is null && file == Chapter)
        {
            isTagged.Should().BeTrue();
            var rules = await new VeraPdfReferee(validator).FailedRulesAsync("ua1", [source, path], ofInput: true);
            rules[1].Keys.Should().BeSubsetOf(rules[0].Keys);
        }

        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var links = (await new PdfJsReferee(viewer).AnswerAsync("links", path))[0].GetProperty("pages")[page].EnumerateArray().Last();
        links.GetProperty("uri").GetString().Should().Be((target as PdfUriTarget)?.Uri);
        links.GetProperty("name").GetString().Should().Be((target as PdfNamedDestinationTarget)?.Name);

        if (to != "uri")
        {
            using var document = new PdfReader().Open(path, cancellationToken: TestContext.Current.CancellationToken);
            var opened = document.Annotations.OfType<PdfLinkAnnotation>().Last(link => link.Page.Value == page).Target switch
            {
                PdfPageTarget held => held.Destination.Page,
                PdfNamedDestinationTarget held => held.Destination!.Page,
                _ => throw new InvalidOperationException("The link leads elsewhere."),
            };
            links.GetProperty("page").GetInt32().Should().Be(opened.Value);
        }

        var corners = links.GetProperty("quads").EnumerateArray().Select(value => value.GetDouble()).ToList();
        double[] written = [.. quads.SelectMany(quad => (double[])[quad.Bounds.Left, quad.Bounds.Top, quad.Bounds.Right, quad.Bounds.Top, quad.Bounds.Left, quad.Bounds.Bottom, quad.Bounds.Right, quad.Bounds.Bottom])];
        corners.Should().HaveCount(written.Length).And.Equal(written, static (read, given) => Math.Abs(read - given) < 0.001);
    }

    /// <summary>Annotates PDF/UA-1 documents with each subtype the library writes, and pins a file, on every page.</summary>
    [Fact]
    public async Task Annotating_a_pdfua_document_keeps_it_valid()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] files = [Chapter, "vendor/pdf-association/indesign15-pdfua1-form.pdf", "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf"];
        var paths = new List<string>();

        foreach (var file in files)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

            for (var page = 0; page < document.Pages.Count; page++)
            {
                var area = new PdfRectangle(80, 300, 220, 314);
                Annotator.Add(document, (PdfPageIndex)page, PdfHighlight.Over(area));
                Annotator.Add(document, (PdfPageIndex)page, PdfHighlight.Over(area, highlight => highlight.By("Me Martin").Saying("À vérifier")));
                Annotator.Add(document, (PdfPageIndex)page, PdfLink.In(area, PdfLinkTarget.ToPage((PdfPageIndex)0)));

                if (!file.Contains("pdfa2a", StringComparison.Ordinal))
                {
                    document.Attachments.Add((PdfPageIndex)page, area, new PdfAttachmentSpec("figures.txt", static () => new MemoryStream("1"u8.ToArray())));
                }
            }

            paths.Add(output.PathOf($"annotation-ua-{paths.Count}.pdf"));
            document.Save(paths[^1], cancellationToken: TestContext.Current.CancellationToken).Report.Entries.Where(entry => entry.Code != PdfOperationCode.AnnotateTagAppended).Should().BeEmpty(file);
        }

        foreach (var annotations in await new PikepdfReferee(referee).TaggedAnnotationsAsync(paths))
        {
            annotations.Should().NotBeEmpty();

            foreach (var annotation in annotations.Where(static annotation => annotation.Subtype != "Widget"))
            {
                annotation.Element.Should().Be(annotation.Subtype == "Link" ? "Link" : "Annot");
                annotation.Tabs.Should().Be("S");
                annotation.Contents.Should().NotBeNullOrEmpty();
            }
        }

        Assert.SkipWhen(validator.Unavailable is not null, validator.Unavailable ?? string.Empty);
        var rules = await new VeraPdfReferee(validator).FailedRulesAsync("ua1", [.. files.Select(Corpus.PathOf), .. paths]);

        for (var i = 0; i < files.Length; i++)
        {
            rules[files.Length + i].Should().BeEquivalentTo(rules[i], files[i]);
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

    private static PdfQuad Quad(double[] corners) =>
        new(new PdfRectangle(corners[0], Math.Min(corners[1], corners[5]), corners[2], Math.Max(corners[1], corners[5])));
}
