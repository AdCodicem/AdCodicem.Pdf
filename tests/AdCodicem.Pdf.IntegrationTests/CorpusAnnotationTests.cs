using System.Text.Json;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Layers;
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

    /// <summary>
    /// The remote documents the manifest records no count for, compared where they are fetched, the Remote corpus job alone: the
    /// unit suite's class of this name compares every other with the count recorded (#1481).
    /// </summary>
    [Fact]
    public async Task Annotations_of_a_remote_document_with_no_count_recorded_are_those_pikepdf_counts()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var files = Corpus.PathsWhere(document => document.Origin == "remote" && document.Expect.Annotations is null && !document.Expect.Encrypted);
        Assert.SkipWhen(files.Count == 0, "No remote document is fetched here: the Remote corpus job compares them.");
        var list = output.PathOf("annotations-uncounted.txt");
        await File.WriteAllLinesAsync(list, files.Select(file => referee.Map(Corpus.PathOf(file))), TestContext.Current.CancellationToken);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pikepdf_referee.py", "annotation-counts", referee.Map(list));
        exitCode.Should().Be(0, stderr);
        using var answer = JsonDocument.Parse(stdout);
        var documents = answer.RootElement.GetProperty("documents");
        documents.GetArrayLength().Should().Be(files.Count);
        var compared = 0;
        using var scope = new AssertionScope();

        for (var at = 0; at < files.Count; at++)
        {
            if (documents[at].TryGetProperty("unread", out var reason))
            {
                // What the library recovers of a file pikepdf cannot open, no referee says: only a damaged one is excused.
                Corpus.Get(files[at]).Expect.RefereeCheckSucceeds.Should().BeFalse($"pikepdf does not read {files[at]}: {reason}");
                continue;
            }

            compared++;
            var theirs = documents[at].GetProperty("counts").Deserialize<Dictionary<string, int>>()!;

            // Whatever one document throws, the others are compared.
            FluentActions.Invoking(() => Counted(files[at]).Should().BeEquivalentTo(theirs, files[at])).Should().NotThrow(files[at]);
        }

        compared.Should().BePositive("a run that compares nothing says nothing");

        static Dictionary<string, int> Counted(string file)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            return document.Annotations.GroupBy(annotation => annotation.Subtype?.Value ?? string.Empty).ToDictionary(group => group.Key, group => group.Count());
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

            PutEveryOther(document);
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

    /// <summary>Pins a file described by an empty text, another in its place, and takes a pin of an earlier save out, on PDF/UA-1 documents.</summary>
    [Fact]
    public async Task Pinning_a_file_said_nothing_of_then_removing_it_keeps_a_pdfua_document_valid()
    {
        Assert.SkipWhen(validator.Unavailable is not null, validator.Unavailable ?? string.Empty);
        string[] files = [Chapter, "vendor/pdf-association/indesign15-pdfua1-form.pdf"];
        var paths = new List<string>();

        foreach (var file in files)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            var replaced = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(80, 300, 100, 320), Undescribed("figures.txt"));
            _ = document.Attachments.Replace(replaced, Undescribed("totals.txt"));
            _ = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(120, 300, 140, 320), Undescribed("figures.txt"));
            var pinned = Save(document, "pinned");

            using var reopened = new PdfReader().Open(pinned, cancellationToken: TestContext.Current.CancellationToken);
            var pins = reopened.Attachments.Where(static attachment => attachment.Level == PdfAttachmentLevel.Page).ToList();
            pins.Should().HaveCount(2);
            pins.ForEach(reopened.Attachments.Remove);
            _ = Save(reopened, "unpinned");
        }

        var rules = await new VeraPdfReferee(validator).FailedRulesAsync("ua1", [.. files.Select(Corpus.PathOf), .. paths]);

        for (var i = 0; i < paths.Count; i++)
        {
            rules[files.Length + i].Should().BeEquivalentTo(rules[i / 2], paths[i]);
        }

        static PdfAttachmentSpec Undescribed(string name) => new(name, static () => new MemoryStream("1"u8.ToArray())) { Description = "" };

        string Save(IPdfDocument document, string step)
        {
            paths.Add(output.PathOf($"annotation-{step}-{paths.Count}.pdf"));
            _ = document.Save(paths[^1], cancellationToken: TestContext.Current.CancellationToken);
            return paths[^1];
        }
    }

    /// <summary>Puts one of each kind the PDF/UA test does not put on every page, saying nothing where the kind lets it.</summary>
    private static void PutEveryOther(IPdfDocument document)
    {
        var first = (PdfPageIndex)0;
        var area = new PdfRectangle(80, 340, 220, 380);
        PdfPoint[] stroke = [new(80, 400), new(120, 420), new(160, 400)];

        var answer = Annotator.Reply(document, Annotator.Add(document, first, PdfNote.At(240, 380)), static reply => reply.Saying("Vérifié"));
        Annotator.Review(document, answer, PdfReviewState.Accepted);
        Annotator.Add(document, first, PdfCaret.At(260, 380));
        Annotator.Add(document, first, PdfUnderline.Over(area));
        Annotator.Add(document, first, PdfSquare.In(area));
        Annotator.Add(document, first, PdfLine.Between(stroke[0], stroke[2], static line => line.Captioned("40 mm")));
        Annotator.Add(document, first, PdfInk.Along([stroke]));
        Annotator.Add(document, first, PdfFreeText.In(area, "À vérifier"));
        Annotator.Stamp(document, PdfStamp.CreateBuilder().Line("PAYÉ").OnPages(PdfPageSelection.Parse("1")).Build()).Should().ContainSingle();
    }

    /// <summary>The pages the annotations we make are drawn on: upright, turned a quarter either way, and with a unit of their own.</summary>
    internal static readonly string[] Pages =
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

            await SurvivesAsync("each", at =>
            {
                using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
                PutEach(document);
                _ = document.Save(at, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
            });
            await SurvivesAsync("answered", at => _ = Answer(file, at));

            async Task SurvivesAsync(string name, Action<string> write)
            {
                var (given, again) = (output.PathOf($"annotations-{name}-{file.Replace('/', '_')}"), output.PathOf($"annotations-{name}-rewritten-{file.Replace('/', '_')}"));
                write(given);
                await pikepdf.RewriteAsync(given, again);
                Read(given).Should().HaveCountGreaterThan(Read(file).Count + States.Length, file);
                Listed(again).Should().Be(Listed(given), $"{file}, {name}");
            }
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

        kept.Add(static quads => PdfLink.Over(quads, PdfLinkTarget.ToPage((PdfPageIndex)0)));
        var path = Annotate(file, "pdfa", [((PdfPageIndex)0, quads)], isEmptied: false, [.. kept]);
        (await new VeraPdfReferee(validator).VerdictAsync(path)).Should().Be(new VeraPdfVerdict(claim, true), file);
    }

    [Theory]
    [InlineData("vendor/us-federal/itext-govinfo-us-code-certified.pdf", true)]
    [InlineData("remote/eu-dss/pdfmaker11-nbu-sk-qualified-seal-docmdp-fieldmdp.pdf", true)]
    [InlineData("vendor/pyhanko/acrobat-reader-signed-twice.pdf", false)]
    [InlineData("vendor/fr-licence-ouverte/fop-dictao-dila-signed-joafe-notice.pdf", false)]
    public async Task Annotating_a_signed_document_stays_within_its_permissions(string file, bool isForbidden)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var pyHanko = new PyHankoReferee(referee);
        var path = output.PathOf($"annotations-signed-{file.Replace('/', '_')}");
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

        // Opaque: one of them claims PDF/A-1a, which forbids a highlight's transparency.
        _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfUnderline.Over(new PdfRectangle(80, 80, 180, 92)));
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
        Read(path).OfType<PdfUnderlineAnnotation>().Should().ContainSingle();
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
                    _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, kind([new PdfQuad(new PdfRectangle(80, 80, 180, 92))]) with { Layer = (PdfLayerName)"Review" });
                }

                using var saved = new MemoryStream();
                document.Save(saved, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
                return saved.ToArray();
            }
        }
    }

    /// <summary>Gives what a document lists of its annotations, the answers under what they answer, but the numbers of the objects.</summary>
    private static string Listed(string path)
    {
        using var document = new PdfReader().Open(path, cancellationToken: TestContext.Current.CancellationToken);
        return ObjectNumber().Replace(document.Annotations.ToJson(), "{}");
    }

    [GeneratedRegex(@"\{\s*""number"":\s*\d+,\s*""generation"":\s*\d+\s*\}")]
    private static partial Regex ObjectNumber();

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

                // pdf.js draws what has no appearance, and gives it the area of what it draws: a note's icon from the upper-left corner, a shape or a line
                // of text around its points.
                var compared = isPikepdf || our.HasAppearance ? 4 : our switch
                {
                    PdfNoteAnnotation => 2,
                    PdfTextMarkupAnnotation or PdfShapeAnnotation => 0,
                    _ => 4,
                };

                for (var corner = 0; corner < compared; corner++)
                {
                    corners[corner].Should().BeApproximately(drawn[corner], Near, why);
                }
            }

            // pdf.js gives what is grouped with another the author, the text and the window of that one (ISO 32000-2, 12.5.6.2).
            var said = !isPikepdf && our is PdfMarkupAnnotation { Parent: { Relation: PdfAnnotationRelation.Group } head } ? ours.Find(annotation => annotation.Id == head.Id) ?? our : our;

            // pdf.js gives a popup the text of what it is the window of.
            if (isPikepdf || our is not PdfPopupAnnotation)
            {
                Text(their, "contents").ReplaceLineEndings("\n").Should().Be((said.Contents ?? string.Empty).ReplaceLineEndings("\n"), why);
            }

            if (our is PdfMarkupAnnotation markup)
            {
                // pdf.js does not know what marks a text to be redacted, and says nothing of who marked it.
                Text(their, "by").Should().Be(isPikepdf || our is not PdfRedactAnnotation ? (said as PdfMarkupAnnotation)?.Author ?? string.Empty : string.Empty, why);
                (markup.Parent?.Id.Number).Should().Be(Number(their, "answers"), why);

                if (markup.Parent is { } parent)
                {
                    (parent.Relation == PdfAnnotationRelation.Group ? "Group" : "R").Should().Be(their.GetProperty("relation").GetString(), why);
                }
            }

            if (Number(their, "popup") is { } popup)
            {
                popups.Should().ContainKey(popup, why).WhoseValue.Parent.Should().Be(said.Id, why);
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
