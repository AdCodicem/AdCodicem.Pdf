using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Annotations flattened, drawn by MuPDF before and after, and beside what qpdf flattens in the same mode, within the threshold of
/// <see cref="MuPdfRenderRefereeTests"/>.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusFlatteningTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, RefereeOutput output) : IClassFixture<PdfJsRefereeContainer>
{
    private const double MostDiffering = 0.01;
    private const int LargestRegion = 144;

    /// <summary>Three applications' ink, fifteen annotations on a page: one for each combination of the flags but for none.</summary>
    private const string Inks = "vendor/pdfjs/acrobat23-ink-three-editors.pdf";

    /// <summary>A page turned, whose note says it stays upright: qpdf turns it, which no viewer does.</summary>
    private const string Turned = "documents/report/qpdf-turned-annotated-pages-fr.pdf";

    /// <summary>A highlight and a note of Adobe Reader, each with its popup.</summary>
    private const string Reviewed = "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf";

    /// <summary>An underline and its popup in a file a text-mode transfer broke, every stream of it: not redistributed, so fetched (ADR 32).</summary>
    private const string Broken = "remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf";

    /// <summary>How many of the annotations of <see cref="Reviewed"/> are drawn.</summary>
    private const int Marks = 2;

    /// <summary>The committed documents with annotations flattening draws, the encrypted ones waiting for M16.</summary>
    private static string[] Annotated =>
    [
        .. Corpus.PathsWhere(static document => document.Origin != "remote" && !document.Expect.Encrypted
            && document.Expect.Annotations?.Keys.Any(static subtype => subtype is not ("Link" or "Widget" or "Popup")) == true),
    ];

    /// <summary>What a drawing cannot keep of the documents that have it, by file.</summary>
    private static readonly Dictionary<string, PdfOperationCode[]> Lost = new()
    {
        ["vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf"] = [PdfOperationCode.FlattenContentsLost],
        ["vendor/opf-format-corpus/pdfmaker10-word-file-attachment-annotation.pdf"] = [PdfOperationCode.FlattenContentsLost, PdfOperationCode.AnnotateAttachmentRemoved],
        ["vendor/opf-format-corpus/pdfmaker9-word-distiller-embedded-quicktime.pdf"] = [PdfOperationCode.FlattenActiveContentRemoved],
    };

    [Fact]
    public async Task Flattening_keeps_the_appearance_and_removes_the_annotations()
    {
        var files = Annotated;
        var written = new List<string>();

        foreach (var file in files)
        {
            using var document = Open(file);
            var kept = document.Annotations.Count(static annotation => annotation is PdfLinkAnnotation or PdfWidgetAnnotation);

            // A viewer draws in its own way what has no appearance: those stay, so that the two drawings compare.
            _ = new PdfAnnotator().Flatten(document, static options => options.LeaveMissingAppearances());
            written.Add(output.PathOf($"flattened-{written.Count}.pdf"));
            var report = Save(document, written[^1]);

            if (Lost.TryGetValue(file, out var lost))
            {
                report.Entries.Select(static entry => entry.Code).Should().Equal(lost, file);
                document.Annotations.Should().HaveCount(kept, file);
            }
        }

        written.Should().HaveCountGreaterThan(5);
        var answers = await AskAsync([.. files.Zip(written, static (before, after) => (before, after, "all"))]);

        foreach (var (file, answer) in files.Zip(answers))
        {
            // MuPDF shows a screen and leaves out what is printed alone, which everything draws.
            using var document = Open(file);
            var hidden = document.Annotations.Any(static annotation => annotation.Flags.HasFlag(PdfAnnotationFlags.NoView) && annotation.Flags.HasFlag(PdfAnnotationFlags.Print) && !annotation.Flags.HasFlag(PdfAnnotationFlags.Hidden));
            Differing(answer.Shown).Should().HaveCount(hidden ? 1 : 0, $"{file} is shown as before");
            Differing(answer.Qpdf).Should().HaveCount(file == Turned ? 1 : 0, $"{file} is shown as qpdf flattens it");

            if (Lost.ContainsKey(file))
            {
                answer.Left.Should().OnlyContain(static subtype => subtype == "/Link" || subtype == "/Widget", file);
            }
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
        Assert.SkipUnless(Corpus.Paths.Contains(Inks), $"{Inks} is not in the corpus yet");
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
    }

    /// <summary>Two links on a layer shown on screen and not in print: they stay, and a mark put in that layer is drawn as it says.</summary>
    [Fact]
    public void Links_of_a_layer_stay_in_it_whatever_is_flattened()
    {
        const string Form = "documents/form/qpdf-uscis-ar11-xfa-form-decrypted.pdf";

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

        async Task<int> FarthestAsync(int one, int other)
        {
            var (exitCode, stdout, stderr) = await referee.RunScriptAsync("annotation_rendering.py", "farthest", Image(one), Image(other));
            exitCode.Should().Be(0, stderr);
            return JsonSerializer.Deserialize<int>(stdout);
        }

        static string Image(int at) => $"{RefereeOutput.MountPoint}/layer-{at}-drawn.png";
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

    private static List<string> Differing(Difference[]? pages)
    {
        pages.Should().NotBeNull("the pages are as many, of the same size");
        return [.. pages!.Index().Where(static page => page.Item.Share > MostDiffering || page.Item.Region > LargestRegion).Select(static page => GeometryOutput.Line($"page {page.Index}: {page.Item.Share:P2}, {page.Item.Region} pixels together"))];
    }

    private sealed record Difference(double Share, int Region);

    private sealed record Answer(Difference[]? Shown, Difference[]? Qpdf, string[] Left);
}
