using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M11's annotations on the corpus, held to what pikepdf, pdf.js, PyMuPDF and MuPDF read and draw of them.</summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusAnnotationTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, VeraPdfContainer validator, RefereeOutput output)
    : IClassFixture<PdfJsRefereeContainer>, IClassFixture<VeraPdfContainer>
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
        await File.WriteAllLinesAsync(list, files.Select(referee.Map), cancellationToken: TestContext.Current.CancellationToken);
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

    /// <summary>The pages the annotations we make are drawn on: upright, turned a quarter either way, and with a unit of their own.</summary>
    private static readonly string[] Pages =
    [
        "documents/invoice/chromium-invoice-fr.pdf",
        "documents/contract/chromium-contract-fr.pdf",
        "vendor/uk-ogl/word2019-ccs-contract-schedule.pdf",
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf",
        "vendor/pdf-association/handwritten-compacted-syntax.pdf",
    ];

    /// <summary>Every kind of annotation we write.</summary>
    private static readonly Func<IReadOnlyList<PdfQuad>, PdfAnnotationSpec>[] Kinds =
    [
        quads => PdfHighlight.Over(quads, highlight => highlight.By("Me Martin").Saying("À vérifier").KnownAs("h")),
        quads => PdfUnderline.Over(quads, underline => underline.Colored(new PdfRgbColor(0, 0.5, 0))),
        quads => PdfStrikeOut.Over(quads, strikeOut => strikeOut.About("Clause 4").At(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero))),
        quads => PdfSquiggly.Over(quads, squiggly => squiggly.Colored(new PdfRgbColor(0, 0, 1)).Faded(0.6)),
    ];

    [Fact]
    public async Task Every_annotation_we_create_displays_alike_in_pdfjs_and_mupdf()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var places = await PlacesAsync("alike");
        var drawings = new List<(string Document, int Page, string Target)>();

        foreach (var file in Pages)
        {
            for (var kind = 0; kind < Kinds.Length; kind++)
            {
                // On the page emptied of its content: two engines smooth the same glyph each its own way, farther than the threshold.
                var path = Annotate(file, $"alike-{kind}", places[file], isEmptied: true, Kinds[kind]);
                drawings.AddRange(places[file].Select(place => (int)place.Page).Distinct().Select(page => (path, page, $"{path}.{page}.png")));
            }
        }

        await new PdfJsReferee(viewer).RenderAsync(output.PathOf("annotations-alike-render.txt"), [.. drawings]);
        using var answer = await AskAsync("alike", drawings.Select(drawing => $"{referee.Map(drawing.Document)}\t{drawing.Page}\t{referee.Map(drawing.Target)}"));

        using var scope = new AssertionScope();

        for (var i = 0; i < drawings.Count; i++)
        {
            var annotations = answer.RootElement[i].EnumerateArray().Where(annotation => Written.Contains(annotation.GetProperty("subtype").GetString()!)).ToArray();
            annotations.Should().NotBeEmpty(drawings[i].Document);

            foreach (var annotation in annotations)
            {
                var what = $"{Path.GetFileName(drawings[i].Document)}, page {drawings[i].Page}: {annotation}";
                annotation.GetProperty("drawn").GetInt32().Should().BePositive(what);
                annotation.GetProperty("share").GetDouble().Should().BeLessThanOrEqualTo(0.01, what);
                annotation.GetProperty("region").GetInt32().Should().BeLessThanOrEqualTo(144, what);
            }
        }
    }

    [Fact]
    public async Task Highlights_cover_the_text_their_quads_name()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var places = await PlacesAsync("covered");
        var drawings = new List<(string Document, int Page, string Bare, string Marked)>();

        foreach (var file in Pages)
        {
            var path = Annotate(file, "covered", places[file], isEmptied: false, static quads => PdfHighlight.Over(quads));
            drawings.AddRange(places[file].Select(place => (int)place.Page).Distinct().Select(page => (path, page, $"{path}.{page}.bare.png", $"{path}.{page}.png")));
        }

        await new PdfJsReferee(viewer).RenderAsync(output.PathOf("annotations-covered-render.txt"), [
            .. drawings.Select(drawing => (drawing.Document, drawing.Page, drawing.Marked)),
            .. drawings.Select(drawing => (Pages[Array.FindIndex(Pages, file => drawing.Document.EndsWith(file.Replace('/', '_'), StringComparison.Ordinal))], drawing.Page, drawing.Bare))]);
        using var answer = await AskAsync("covered", drawings.Select(drawing =>
            $"{referee.Map(drawing.Document)}\t{drawing.Page}\t{referee.Map(drawing.Bare)}\t{referee.Map(drawing.Marked)}"));

        using var scope = new AssertionScope();

        for (var i = 0; i < drawings.Count; i++)
        {
            var said = answer.RootElement[i];
            var what = $"{Path.GetFileName(drawings[i].Document)}, page {drawings[i].Page}: {said}";
            said.GetProperty("words").GetInt32().Should().BePositive(what);
            said.GetProperty("least").GetDouble().Should().BeGreaterThanOrEqualTo(0.95, what);
            said.GetProperty("outside").GetInt32().Should().Be(0, what);
        }
    }

    [Fact]
    public async Task Every_annotation_we_create_survives_a_qpdf_round_trip()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var places = await PlacesAsync("round-trip");
        var pikepdf = new PikepdfReferee(referee);

        foreach (var file in Pages)
        {
            var path = Annotate(file, "round-trip", places[file], isEmptied: false, Kinds);
            var rewritten = output.PathOf($"annotations-rewritten-{file.Replace('/', '_')}");
            await pikepdf.RewriteAsync(path, rewritten);

            // Objects are numbered anew, and nothing else changes.
            var ours = Read(path).Where(IsWritten).Select(annotation => annotation with { Id = null, Source = null }).ToList();
            ours.Should().HaveCount(Kinds.Length * places[file].Count, file);
            Read(rewritten).Where(IsWritten).Select(annotation => annotation with { Id = null, Source = null }).Should().Equal(ours, file);
            (await pikepdf.NavigationAsync(path))[0].Problems.Should().BeLessThanOrEqualTo((await pikepdf.NavigationAsync(Corpus.PathOf(file)))[0].Problems, file);
        }
    }

    [Theory]
    [InlineData("vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf")]
    [InlineData("vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf")]
    [InlineData("vendor/verapdf/pdfa2b-content-pass.pdf")]
    [InlineData("vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf")]
    [InlineData("vendor/docentric/fop-factur-x-visualization.pdf")]
    [InlineData("vendor/verapdf/pdfa1b-annotations-pass.pdf")]
    [InlineData("vendor/eu-publications/antenna-house-oj-exchange-rates-2019.pdf")]
    public async Task Annotating_a_pdfa_document_keeps_its_claim_or_reports_the_loss(string file)
    {
        Assert.SkipWhen(validator.Unavailable is not null, validator.Unavailable ?? string.Empty);
        var claim = Corpus.Get(file).Expect.ClaimsConformance!;
        IReadOnlyList<PdfQuad> quads = [new(new PdfRectangle(80, 80, 180, 92))];
        var kept = new List<Func<IReadOnlyList<PdfQuad>, PdfAnnotationSpec>>();
        var broken = 0;

        foreach (var kind in Kinds)
        {
            using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

            try
            {
                _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, kind(quads));
                kept.Add(kind);
            }
            catch (PdfConformanceException)
            {
                broken++;
                _ = new PdfAnnotator(annotator => annotator.RemoveBrokenClaims()).Add(document, (PdfPageIndex)0, kind(quads));
                using var written = new MemoryStream();
                document.Save(written, cancellationToken: TestContext.Current.CancellationToken).Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.AnnotateConformanceClaimRemoved);
                using var saved = new PdfReader().Open(written.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
                saved.Claims.Read().Claims.PdfAPart.Should().Be(0);
            }
        }

        // PDF/A-1 has no transparency: neither the highlight, which is multiplied with the page, nor what is faded.
        broken.Should().Be(claim.StartsWith("PDF/A-1", StringComparison.Ordinal) ? 2 : 0);

        if (broken == 0)
        {
            kept.Add(static quads => PdfUnderline.Over(quads, underline => underline.InLayer("Review")));
        }

        var path = Annotate(file, "pdfa", [((PdfPageIndex)0, quads)], isEmptied: false, [.. kept]);
        (await new VeraPdfReferee(validator).VerdictAsync(path)).Should().Be(new VeraPdfVerdict(claim, true), file);
    }

    [Theory]
    [InlineData("vendor/us-federal/itext-govinfo-us-code-certified.pdf", true)]
    [InlineData("vendor/pyhanko/acrobat-reader-signed-twice.pdf", false)]
    [InlineData("vendor/fr-licence-ouverte/fop-dictao-dila-signed-joafe-notice.pdf", false)]
    public async Task Annotating_a_signed_document_stays_within_its_permissions(string file, bool isForbidden)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var pyHanko = new PyHankoReferee(referee);
        var path = output.PathOf($"annotations-signed-{file.Replace('/', '_')}");
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(80, 80, 180, 92)));
        var options = new PdfSaveOptions { Mode = PdfSaveMode.Incremental };

        if (isForbidden)
        {
            FluentActions.Invoking(() => document.Save(Stream.Null, options, cancellationToken: TestContext.Current.CancellationToken)).Should().Throw<PdfSignatureInvalidationException>();
            var result = document.Save(path, options with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
            result.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
        }
        else
        {
            document.Save(path, options, cancellationToken: TestContext.Current.CancellationToken).Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
        }

        (await pyHanko.IntegrityAsync(path)).Should().Equal(await pyHanko.IntegrityAsync(Corpus.PathOf(file)), "no byte the signatures cover changed");
        Read(path).OfType<PdfHighlightAnnotation>().Should().ContainSingle();
    }

    [Fact]
    public void Annotation_and_layer_edits_are_deterministic()
    {
        foreach (var file in Pages)
        {
            Saved().Should().Equal(Saved(), file);

            byte[] Saved()
            {
                using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

                foreach (var kind in Kinds)
                {
                    _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, kind([new PdfQuad(new PdfRectangle(80, 80, 180, 92))]) with { Layer = "Review" });
                }

                using var saved = new MemoryStream();
                document.Save(saved, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
                return saved.ToArray();
            }
        }
    }

    private static readonly string[] Written = ["Highlight", "Underline", "StrikeOut", "Squiggly"];

    private static bool IsWritten(PdfAnnotation annotation) => annotation is PdfTextMarkupAnnotation;

    /// <summary>Writes a document of the corpus with an annotation of each of <paramref name="kinds"/> at each of <paramref name="places"/>.</summary>
    private string Annotate(string file, string name, IReadOnlyList<(PdfPageIndex Page, IReadOnlyList<PdfQuad> Quads)> places, bool isEmptied, params Func<IReadOnlyList<PdfQuad>, PdfAnnotationSpec>[] kinds)
    {
        var path = output.PathOf($"annotations-{name}-{file.Replace('/', '_')}");
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

        foreach (var (page, quads) in places)
        {
            foreach (var kind in kinds)
            {
                var annotation = kind(quads);
                _ = new PdfAnnotator().Add(document, page, places.Count > 1 ? annotation with { Name = null } : annotation);
            }

            if (isEmptied)
            {
                var emptied = document.Pages[page].Dictionary.Clone();
                _ = emptied.Remove(PdfName.Contents);
                document.SetObject(document.Pages[page].Id!.Value, emptied);
            }
        }

        document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return path;
    }

    /// <summary>Has PyMuPDF find the texts the manifest says each document holds.</summary>
    private async Task<Dictionary<string, IReadOnlyList<(PdfPageIndex Page, IReadOnlyList<PdfQuad> Quads)>>> PlacesAsync(string name)
    {
        using var answer = await AskAsync("found", Pages.Select(file => string.Join('\t', [referee.Map(file), .. Corpus.Get(file).Expect.TextContains!])), name);
        var places = new Dictionary<string, IReadOnlyList<(PdfPageIndex Page, IReadOnlyList<PdfQuad> Quads)>>();

        for (var i = 0; i < Pages.Length; i++)
        {
            places.Add(Pages[i], [.. answer.RootElement[i].EnumerateArray().Select(place => (
                (PdfPageIndex)place.GetProperty("page").GetInt32(),
                (IReadOnlyList<PdfQuad>)[.. place.GetProperty("quads").EnumerateArray().Select(static quad => new PdfQuad(PointOf(quad[0]), PointOf(quad[1]), PointOf(quad[2]), PointOf(quad[3])))]))]);
        }

        return places;

        static PdfPoint PointOf(JsonElement corner) => new(corner[0].GetDouble(), corner[1].GetDouble());
    }

    private async Task<JsonDocument> AskAsync(string command, IEnumerable<string> lines, string name = "")
    {
        var list = output.PathOf($"annotations-{command}-{name}.txt");
        await File.WriteAllLinesAsync(list, lines, cancellationToken: TestContext.Current.CancellationToken);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", command, referee.Map(list));
        exitCode.Should().Be(0, stderr);
        return JsonDocument.Parse(stdout);
    }

    private static List<PdfAnnotation> Read(string file)
    {
        using var document = new PdfReader().Open(Path.IsPathRooted(file) ? file : Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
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
