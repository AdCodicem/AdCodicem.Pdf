using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Annotations flattened, drawn by MuPDF and by poppler or pdf.js before and after, and beside what qpdf flattens in the same mode, within the
/// threshold of <see cref="MuPdfRenderRefereeTests"/>.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusFlatteningTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, RefereeOutput output) : IClassFixture<PdfJsRefereeContainer>
{
    private const double MostDiffering = 0.01;
    private const int LargestRegion = 144;

    /// <summary>Three applications' ink, fifteen annotations on a page: at least one for each combination of three flags.</summary>
    private const string Inks = "vendor/pdfjs/acrobat23-ink-three-editors.pdf";

    /// <summary>A page turned, whose note says it stays upright: qpdf turns it, which no viewer does.</summary>
    private const string Turned = "documents/report/qpdf-turned-annotated-pages-fr.pdf";

    /// <summary>A highlight and a note of Adobe Reader, each with its popup.</summary>
    private const string Reviewed = "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf";

    /// <summary>The same with its offsets shifted, which poppler does not open.</summary>
    private const string Damaged = "documents/damaged/reader10-openoffice32-annotated-object-streams-shifted-offsets.pdf";

    /// <summary>An underline and its popup in a file a text-mode transfer broke, every stream of it: not redistributed, so fetched (ADR 32).</summary>
    private const string Broken = "remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf";

    /// <summary>How many of the annotations of <see cref="Reviewed"/> are drawn.</summary>
    private const int Marks = 2;

    /// <summary>A form with a layer shown on screen and not in print, which two of its links are in.</summary>
    private const string Form = "documents/form/qpdf-uscis-ar11-xfa-form-decrypted.pdf";

    /// <summary>The committed documents with annotations flattening draws, the encrypted ones waiting for M16.</summary>
    private static string[] Annotated =>
    [
        .. Corpus.PathsWhere(static document => document.Origin != "remote" && !document.Expect.Encrypted
            && document.Expect.Annotations?.Keys.Any(static subtype => subtype is not ("Link" or "Widget" or "Popup")) == true),
    ];

    /// <summary>What a drawing cannot keep of the documents that have it, by file.</summary>
    private static readonly Dictionary<string, PdfOperationCode[]> Lost = new()
    {
        ["documents/contract/pymupdf-contract-fr-annotated.pdf"] = [PdfOperationCode.FlattenContentsLost, PdfOperationCode.FlattenContentsLost, PdfOperationCode.AnnotateAttachmentRemoved],
        ["vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf"] = [PdfOperationCode.FlattenContentsLost],
        ["vendor/opf-format-corpus/pdfmaker10-word-file-attachment-annotation.pdf"] = [PdfOperationCode.FlattenContentsLost, PdfOperationCode.AnnotateAttachmentRemoved],
        ["vendor/opf-format-corpus/pdfmaker9-word-distiller-embedded-quicktime.pdf"] = [PdfOperationCode.FlattenActiveContentRemoved],
    };

    [Fact]
    public async Task Flattening_keeps_the_appearance_and_removes_the_annotations()
    {
        var files = Annotated;
        var written = new List<string>();
        var annotated = new List<(string Before, string After, PdfPageIndex Page)>();

        foreach (var file in files)
        {
            using var document = Open(file);
            var kept = document.Annotations.Count(static annotation => annotation is PdfLinkAnnotation or PdfWidgetAnnotation);

            PdfPageIndex[] pages = [.. document.Annotations.Where(static annotation => annotation is not (PdfLinkAnnotation or PdfWidgetAnnotation or PdfPopupAnnotation)).Select(static annotation => annotation.Page).Distinct()];

            // A viewer draws in its own way what has no appearance: those stay, so that the two drawings compare.
            _ = new PdfAnnotator().Flatten(document, static options => options.LeaveMissingAppearances());
            written.Add(output.PathOf($"flattened-{written.Count}.pdf"));
            annotated.AddRange(pages.Where(_ => file != Damaged).Select(page => (file, written[^1], page)));
            var report = Save(document, written[^1]);

            if (Lost.TryGetValue(file, out var lost))
            {
                report.Entries.Select(static entry => entry.Code).Should().Equal(lost, file);
                document.Annotations.Should().HaveCount(kept, file);
            }
        }

        written.Should().HaveCountGreaterThan(5);
        var answers = await AskAsync([.. files.Zip(written, static (before, after) => (before, after, "all"))]);

        var inPoppler = await ApartInPopplerAsync("flattened", annotated);

        foreach (var (file, answer) in files.Zip(answers))
        {
            // MuPDF shows a screen and leaves out what is printed alone, which everything draws. Poppler has no Helvetica in its container to write that one's word in.
            using var document = Open(file);
            var hidden = document.Annotations.Any(static annotation => annotation.Flags.HasFlag(PdfAnnotationFlags.NoView) && annotation.Flags.HasFlag(PdfAnnotationFlags.Print) && !annotation.Flags.HasFlag(PdfAnnotationFlags.Hidden));
            Differing(answer.Shown).Should().HaveCount(hidden ? 1 : 0, $"{file} is shown as before");
            Differing([.. annotated.Zip(inPoppler).Where(page => !hidden && page.First.Before == file).Select(static page => page.Second)]).Should().BeEmpty($"poppler shows {file} as before");
            Differing(answer.Qpdf).Should().HaveCount(file == Turned ? 1 : 0, $"{file} is shown as qpdf flattens it");

            if (Lost.ContainsKey(file))
            {
                answer.Left.Should().OnlyContain(static subtype => subtype == "/Link" || subtype == "/Widget", file);
            }
        }
    }

    /// <summary>Every annotation we create, then every shape, on pages turned, scaled by a unit of their own or not: MuPDF and poppler draw each page as before.</summary>
    [Fact]
    public async Task Flattening_keeps_the_appearance_of_every_annotation_we_create()
    {
        var flattened = new List<(string Before, string After, string Mode)>();

        foreach (var file in CorpusAnnotationTests.Pages)
        {
            foreach (var (name, put) in new (string, Action<PdfDocument>)[] { ("each", CorpusAnnotationTests.PutEach), ("shapes", CorpusAnnotationTests.PutShapes) })
            {
                var (before, after) = (output.PathOf($"put-{name}-{Path.GetFileName(file)}"), output.PathOf($"put-{name}-flattened-{Path.GetFileName(file)}"));

                using (var document = Open(file))
                {
                    document.Pages.Only(0);
                    put(document);
                    _ = Save(document, before);
                }

                using (var document = new PdfReader().Open(before, cancellationToken: TestContext.Current.CancellationToken))
                {
                    var marks = document.Annotations.Count(static annotation => annotation is PdfMarkupAnnotation);
                    marks.Should().BeGreaterThan(10, before);
                    new PdfAnnotator().Flatten(document).Should().Be(marks, before);
                    document.Annotations.Should().NotContain(static annotation => annotation is PdfMarkupAnnotation, before);
                    _ = Save(document, after);
                }

                flattened.Add((before, after, "all"));
            }
        }

        var answers = await AskAsync([.. flattened]);
        var inPoppler = await ApartInPopplerAsync("put", [.. flattened.Select(static one => (one.Before, one.After, (PdfPageIndex)0))]);
        using var scope = new AssertionScope();

        for (var at = 0; at < flattened.Count; at++)
        {
            var name = Path.GetFileName(flattened[at].Before);
            Differing(answers[at].Shown).Should().BeEmpty($"MuPDF shows {name} as before");
            Differing(answers[at].Qpdf).Should().BeEmpty($"{name} is shown as qpdf flattens it");
            Differing([inPoppler[at]]).Should().BeEmpty($"poppler shows {name} as before");
        }
    }

    [Fact]
    public async Task Flattening_a_broken_document_keeps_the_appearance_and_removes_the_annotations()
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(Broken)), $"{Broken} is remote and was not fetched for this run");
        var written = output.PathOf("flattened-broken.pdf");
        PdfPageIndex marked;

        using (var document = Open(Broken))
        {
            marked = document.Annotations.OfType<PdfUnderlineAnnotation>().Should().ContainSingle().Subject.Page;
            new PdfAnnotator().Flatten(document).Should().Be(1, "the underline, whose popup goes with it");
            document.Annotations.Should().NotBeEmpty().And.AllBeOfType<PdfLinkAnnotation>();
            _ = Save(document, written);
        }

        var answer = (await AskAsync([(Corpus.PathOf(Broken), written, "all")])).Should().ContainSingle().Subject;
        Differing(answer.Shown).Should().BeEmpty("the pages are shown as before");

        // qpdf draws after the page's content, which stops decoding on its way: a viewer that stops there never comes to it.
        Differing(answer.Qpdf).Should().NotContain(line => !line.StartsWith($"page {marked.Value}:", StringComparison.Ordinal), "the other pages are shown as qpdf flattens them");
        answer.Left.Should().NotBeEmpty().And.OnlyContain(static subtype => subtype == "/Link");
    }

    [Fact]
    public async Task Flattening_honors_flags_as_qpdf_does()
    {
        // Not Invisible: it hides only what is of no standard type (ISO 32000-1, 12.5.3, table 165), as we and pdf.js read it, and qpdf hides whatever has it. The
        // unit tests hold every combination, that one's among them.
        PdfAnnotationFlags[] flags = [PdfAnnotationFlags.Hidden, PdfAnnotationFlags.Print, PdfAnnotationFlags.NoView];
        var flagged = output.PathOf("flags.pdf");
        var pages = new List<(string Before, string After, string Mode)>();

        using (var document = Open(Inks))
        {
            foreach (var (at, annotation) in document.Annotations.Index().ToList())
            {
                var edited = ((PdfDictionary)document.GetObject(annotation.Id!.Value)).Clone();
                edited.Set(PdfName.Get("F"), PdfInteger.Create((int)flags.Where((_, bit) => (at & (1 << bit)) != 0).Aggregate(PdfAnnotationFlags.None, static (all, flag) => all | flag)));
                document.SetObject(annotation.Id.Value, edited);
            }

            _ = Save(document, flagged);
        }

        // Its "all" draws what neither shows, as nothing of ours does.
        foreach (var (mode, theirs) in new[] { (PdfFlattenMode.AsPrinted, "print"), (PdfFlattenMode.AsShown, "screen") })
        {
            using var document = new PdfReader().Open(flagged, cancellationToken: TestContext.Current.CancellationToken);
            new PdfAnnotator().Flatten(document, new PdfFlattenOptions { Mode = mode }).Should().BeGreaterThan(0);
            pages.Add((flagged, output.PathOf($"flags-{theirs}.pdf"), theirs));
            _ = Save(document, pages[^1].After);
        }

        var answers = await AskAsync([.. pages]);
        answers.Should().OnlyContain(static answer => Differing(answer.Qpdf).Count == 0, "each mode draws what qpdf's draws");
        Differing(answers[1].Shown).Should().BeEmpty("a screen shows the page as before");

        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var drawn = await ApartInPdfJsAsync(
            "flags", [(flagged, true), (pages[0].After, true), (flagged, false), (pages[1].After, false)], (0, 1), (2, 3), (0, 2));
        Differing(drawn[..2]).Should().BeEmpty("pdf.js prints what was flattened as printed, and shows what was as shown, as before");
        Differing(drawn[2..]).Should().ContainSingle("the flags have it print otherwise than it shows");
    }

    /// <summary>Two links on a layer shown on screen and not in print: they stay, and a mark put in that layer is drawn as it says.</summary>
    [Fact]
    public void Links_of_a_layer_stay_in_it_whatever_is_flattened()
    {
        foreach (var (mode, keeps, drawn) in new[] { (PdfFlattenMode.AsShown, false, 1), (PdfFlattenMode.AsPrinted, false, 0), (PdfFlattenMode.AsPrinted, true, 1) })
        {
            using var document = Open(Form);
            var links = document.Annotations.Where(static annotation => annotation is PdfLinkAnnotation { Layer: not null }).ToList();
            links.Should().HaveCount(2);
            _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(100, 100, 200, 112), mark => mark.InLayer(links[0].Layer!)));

            new PdfAnnotator().Flatten(document, new PdfFlattenOptions { Mode = mode, KeepsLayers = keeps }).Should().Be(drawn);

            document.Annotations.Where(static annotation => annotation is PdfLinkAnnotation { Layer: not null }).Should().BeEquivalentTo(links);
            document.Annotations.Should().NotContain(static annotation => annotation is PdfHighlightAnnotation);
        }
    }

    [Fact]
    public async Task Flattening_honors_the_layers_annotations_belong_to()
    {
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var pages = new List<AnnotatedPage>();

        AnnotatedPage Page(string name, bool isShown, Action<PdfDocument> edit)
        {
            using var document = Open(Reviewed);
            PutInLayer(document, isShown);
            edit(document);
            var path = output.PathOf($"layer-{name}.pdf");
            _ = Save(document, path);
            return new AnnotatedPage(path, (PdfPageIndex)0, []);
        }

        pages.Add(Page("none", isShown: true, static document => new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default)));

        foreach (var isShown in new[] { false, true })
        {
            foreach (var keeps in new[] { false, true })
            {
                pages.Add(Page($"{isShown}-{keeps}", isShown, document => new PdfAnnotator().Flatten(document, new PdfFlattenOptions { KeepsLayers = keeps }).Should().Be(isShown || keeps ? Marks : 0)));
            }
        }

        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        _ = await AnnotationRendering.CompareAsync(referee, viewer, output, "layer", pages);

        // pdf.js may round the text of the page otherwise beside other content, by one in 255.
        (await FarthestAsync(0, 1)).Should().Be(0, "what a hidden layer has is dropped where the layers are applied");
        (await FarthestAsync(0, 2)).Should().BeLessThan(4, "and stays hidden where they are kept");
        (await FarthestAsync(0, 3)).Should().BeGreaterThan(200, "what a shown one has is drawn");
        (await FarthestAsync(3, 4)).Should().BeLessThan(4, "in the layer or out of it");

        var printed = await ApartInPdfJsAsync("layer-printed", [.. pages.Select(static page => (page.Path, true))], (0, 1), (0, 2), (3, 4), (0, 3));
        Differing(printed[..3]).Should().BeEmpty("what holds on a screen holds on paper");
        Differing(printed[3..]).Should().ContainSingle("a shown layer is printed");

        async Task<int> FarthestAsync(int one, int other)
        {
            var (exitCode, stdout, stderr) = await referee.RunScriptAsync("annotation_rendering.py", "farthest", Image(one), Image(other));
            exitCode.Should().Be(0, stderr);
            return JsonSerializer.Deserialize<int>(stdout);
        }

        static string Image(int at) => $"{RefereeOutput.MountPoint}/layer-{at}-drawn.png";
    }

    /// <summary>A mark in a layer the form has on screen alone is drawn into its page as pdf.js showed it, there and on paper.</summary>
    [Fact]
    public async Task What_is_flattened_in_a_layer_seen_on_screen_alone_is_not_printed()
    {
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var (marked, flattened) = (output.PathOf("form-marked.pdf"), output.PathOf("form-flattened.pdf"));

        using (var document = Open(Form))
        {
            var layer = document.Annotations.OfType<PdfLinkAnnotation>().First(static link => link.Layer is not null).Layer!;
            _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(100, 100, 200, 112), mark => mark.InLayer(layer)));
            _ = Save(document, marked);
            new PdfAnnotator().Flatten(document, static options => options.KeepLayers()).Should().Be(1);
            _ = Save(document, flattened);
        }

        var drawn = await ApartInPdfJsAsync(
            "form", [(Form, false), (marked, false), (flattened, false), (Form, true), (marked, true), (flattened, true)], (1, 2), (4, 5), (3, 5), (0, 2));
        Differing(drawn[..3]).Should().BeEmpty("the mark is seen as before, and on paper as if there were none");
        Differing(drawn[3..]).Should().ContainSingle("a screen shows it");
    }

    /// <summary>Puts every annotation of a document that has no layer in one, shown by default or not.</summary>
    private static void PutInLayer(PdfDocument document, bool isShown)
    {
        var layer = new PdfDictionary(2);
        layer.Set(PdfName.Type, PdfName.Get("OCG"));
        layer.Set(PdfName.Get("Name"), PdfString.FromText("Remarks"));
        var group = document.AddObject(layer);
        var shown = new PdfDictionary(1);
        shown.Set(PdfName.Get(isShown ? "ON" : "OFF"), new PdfArray([group]));
        var properties = new PdfDictionary(2);
        properties.Set(PdfName.Get("OCGs"), new PdfArray([group]));
        properties.Set(PdfName.Get("D"), shown);
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("OCProperties"), properties);
        document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id, catalog);

        foreach (var annotation in document.Annotations.ToList())
        {
            var edited = ((PdfDictionary)document.GetObject(annotation.Id!.Value)).Clone();
            edited.Set(PdfName.Get("OC"), group);
            document.SetObject(annotation.Id.Value, edited);
        }
    }

    private static PdfDocument Open(string file) =>
        (PdfDocument)new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

    private static PdfOperationReport Save(PdfDocument document, string path) =>
        document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken).Report;

    private async Task<Answer[]> AskAsync((string Before, string After, string Mode)[] flattened)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var list = output.PathOf($"flattened-{flattened.Length}.txt");
        await File.WriteAllLinesAsync(list, flattened.Select(one => $"{referee.Map(one.Before)}\t{referee.Map(one.After)}\t{one.Mode}"), TestContext.Current.CancellationToken);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", ["flattened", referee.Map(list)]);
        exitCode.Should().Be(0, stderr);
        return JsonSerializer.Deserialize<Answer[]>(stdout, JsonSerializerOptions.Web)!;
    }

    /// <summary>Has pdf.js draw the first page of documents, each as on paper or as on a screen, and says how those of each pair differ.</summary>
    private async Task<Difference[]> ApartInPdfJsAsync(string name, (string Document, bool IsPrinted)[] drawn, params (int One, int Other)[] pairs)
    {
        string Image(int at) => output.PathOf(string.Create(CultureInfo.InvariantCulture, $"{name}-{at}-pdfjs.png"));
        await new PdfJsReferee(viewer).RenderAsync(output.PathOf($"{name}-render.txt"), [.. drawn.Select((one, at) => (one.Document, 0, Image(at), one.IsPrinted))]);
        return await ApartAsync(name, pairs.Select(pair => (Image(pair.One), Image(pair.Other))));
    }

    /// <summary>Has poppler draw a page of two documents, pair by pair, and says how they differ.</summary>
    private async Task<Difference[]> ApartInPopplerAsync(string name, IReadOnlyList<(string Before, string After, PdfPageIndex Page)> pairs)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string Image(int at, string of) => output.PathOf(string.Create(CultureInfo.InvariantCulture, $"{name}-{at}-{of}-poppler"));

        await Parallel.ForEachAsync(pairs.Index(), TestContext.Current.CancellationToken, async (pair, _) =>
        {
            var page = (pair.Item.Page.Value + 1).ToString(CultureInfo.InvariantCulture);

            foreach (var (document, image) in new[] { (pair.Item.Before, Image(pair.Index, "before")), (pair.Item.After, Image(pair.Index, "after")) })
            {
                var (exitCode, _, stderr) = await referee.RunAsync("pdftoppm", "-r", "150", "-png", "-singlefile", "-f", page, "-l", page, referee.Map(document), referee.Map(image));
                exitCode.Should().Be(0, stderr);
            }
        });

        return await ApartAsync(name, pairs.Index().Select(pair => ($"{Image(pair.Index, "before")}.png", $"{Image(pair.Index, "after")}.png")));
    }

    private async Task<Difference[]> ApartAsync(string name, IEnumerable<(string One, string Other)> images)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var list = output.PathOf($"{name}-images.txt");
        await File.WriteAllLinesAsync(list, images.Select(pair => $"{referee.Map(pair.One)}\t{referee.Map(pair.Other)}"), TestContext.Current.CancellationToken);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", ["images", referee.Map(list)]);
        exitCode.Should().Be(0, stderr);
        var answers = JsonSerializer.Deserialize<Difference?[]>(stdout, JsonSerializerOptions.Web)!;
        answers.Should().NotContainNulls("the two images are of one size");
        return answers!;
    }

    private static List<string> Differing(Difference[]? pages)
    {
        pages.Should().NotBeNull("the pages are as many, of the same size");
        return [.. pages!.Index().Where(static page => page.Item.Share > MostDiffering || page.Item.Region > LargestRegion).Select(static page => GeometryOutput.Line($"page {page.Index}: {page.Item.Share:P2}, {page.Item.Region} pixels together"))];
    }

    private sealed record Difference(double Share, int Region);

    private sealed record Answer(Difference[]? Shown, Difference[]? Qpdf, string[] Left);
}
