using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>flatten</c> in-process (M11, slice 12): which annotations are drawn into the pages, the layers with them, the text, the JSON and the exit codes.</summary>
public class ToolFlattenTests
{
    /// <summary>One seen everywhere, one only on paper, one only on the screen, one in a layer, and a link.</summary>
    private const string Notes = """
        { "annotations": [
          { "page": 1, "type": "Square", "area": [10, 10, 90, 20], "by": "A", "saying": "everywhere" },
          { "page": 1, "type": "Circle", "area": [10, 40, 90, 60], "by": "B", "saying": "paper", "flags": ["Print", "NoView"] },
          { "page": 2, "type": "Square", "area": [10, 10, 90, 20], "by": "B", "saying": "screen", "flags": [] },
          { "page": 2, "type": "Circle", "area": [10, 40, 90, 60], "saying": "layer", "layer": "Remarks" },
          { "page": 2, "type": "Link", "area": [10, 70, 90, 80], "saying": "link", "target": { "page": 1 } } ] }
        """;

    [Theory]
    [InlineData(4, "link")]
    [InlineData(4, "link", "--as", "everything")]
    [InlineData(3, "screen link", "--as", "printed")]
    [InlineData(3, "paper link", "--as", "shown")]
    [InlineData(2, "paper layer link", "--type", "square")]
    [InlineData(1, "paper screen layer link", "--by", "A")]
    [InlineData(2, "screen layer link", "--pages", "1")]
    [InlineData(1, "everywhere paper layer link", "--by", "B", "--as", "shown")]
    public void The_annotations_asked_are_drawn_and_the_others_stay(int flattened, string left, params string[] options)
    {
        using var directory = new TempDirectory();
        var (noted, output) = Files(directory);

        var run = ToolRun.Of(["flatten", noted, "-o", output, "--json", .. options]);
        var text = ToolRun.Of(["flatten", noted, "-o", output, "--overwrite", .. options]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.Evaluate(CorpusToolTests.FlattenSchema.Value, json, left);
        json.RootElement.GetProperty("flattened").GetInt32().Should().Be(flattened);
        json.RootElement.TryGetProperty("layers", out _).Should().BeFalse();
        text.Output.Should().StartWith($"Flattened {(flattened == 1 ? "1 annotation" : $"{flattened} annotations")} into {output}: full rewrite, ");
        using var document = new PdfReader().Open(output);
        string.Join(' ', document.Annotations.Where(static annotation => annotation is not PdfPopupAnnotation).Select(static annotation => annotation.Contents)).Should().Be(left);
        document.Layers.Should().ContainSingle();
    }

    [Theory]
    [InlineData("everything", PdfFlattenMode.Everything, PdfLayerEvent.View)]
    [InlineData("shown", PdfFlattenMode.AsShown, PdfLayerEvent.View)]
    [InlineData("printed", PdfFlattenMode.AsPrinted, PdfLayerEvent.Print)]
    public void The_layers_go_with_the_annotations_as_they_are_seen(string mode, PdfFlattenMode seen, PdfLayerEvent openedFor)
    {
        using var directory = new TempDirectory();
        var (noted, output) = Files(directory);
        var layered = Path.Combine(directory.Path, "layered.pdf");
        ToolRun.Of("stamp", noted, "-o", layered, "--text", "PAPER", "--layer", "Paper", "--print-only").ExitCode.Should().Be(ToolExitCode.Success);

        var run = ToolRun.Of("flatten", layered, "--as", mode, "--layers", "-o", output, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.Evaluate(CorpusToolTests.FlattenSchema.Value, json, mode);
        json.RootElement.GetProperty("layers").GetProperty("before").GetInt32().Should().Be(2);
        json.RootElement.GetProperty("layers").GetProperty("after").GetInt32().Should().Be(0);
        using var expected = new PdfReader().Open(layered);
        _ = new PdfAnnotator().Flatten(expected, new PdfFlattenOptions { Mode = seen, KeepsLayers = false });
        expected.Layers.Flatten(openedFor);
        var written = new MemoryStream();
        expected.Save(written, cancellationToken: TestContext.Current.CancellationToken);
        File.ReadAllBytes(output).Should().Equal(written.ToArray());
        ToolRun.Of("flatten", layered, "--as", mode, "--layers", "-o", output, "--overwrite").Output.Should().Contain(" annotations and 2 layers into ");
    }

    [Fact]
    public void A_document_with_nothing_to_flatten_is_written_as_it_is()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ImposedDocument.Of([""]));
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("flatten", input, "--layers", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().StartWith($"Flattened no annotation and no layer into {output}: full rewrite, ");
    }

    [Fact]
    public void The_help_names_what_the_verb_does()
    {
        ToolRun.Of("--help").Output.Should().Contain("  flatten ").And.Contain("Draw annotations into the pages, and the layers with them");
        ToolRun.Of("flatten", "--help").Output.Should().StartWith("Usage: adpdf flatten FILE -o OUT [options]\n").And.Contain("--as MODE").And.Contain("--layers");
    }

    [Fact]
    public void The_layers_are_those_of_the_paper_or_of_the_screen()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [10 0 R] /D << /OFF [10 0 R] /AS [<< /Event /Print /Category [/Print] /OCGs [10 0 R] >>] >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 6 0 R /Resources << /Properties << /A 10 0 R >> >> >>")
            .WithObject(6, "<< /Length 32 >>\nstream\n/OC /A BDC 0 0 7 7 re f EMC 0 0 m\nendstream")
            .WithObject(10, "<< /Type /OCG /Name (Paper) /Usage << /Print << /PrintState /ON >> >> >>")
            .BuildClassic(1));

        Written("printed").Should().Equal(Expected(PdfLayerEvent.Print)).And.NotEqual(Written("shown"));
        Written("shown").Should().Equal(Expected(PdfLayerEvent.View)).And.Equal(Written("everything"));

        byte[] Written(string mode)
        {
            var output = Path.Combine(directory.Path, $"{mode}.pdf");
            ToolRun.Of("flatten", input, "--as", mode, "--layers", "-o", output, "--overwrite").ExitCode.Should().Be(ToolExitCode.Success);
            return File.ReadAllBytes(output);
        }

        byte[] Expected(PdfLayerEvent openedFor)
        {
            using var document = new PdfReader().Open(input);
            document.Layers.Flatten(openedFor);
            var written = new MemoryStream();
            document.Save(written);
            return written.ToArray();
        }
    }

    [Theory]
    [InlineData("flatten")]
    [InlineData("annotations", "remove")]
    public void A_document_without_a_page_and_names_without_end_are_said_briefly(string verb, params string[] action)
    {
        using var directory = new TempDirectory();
        var (noted, output) = Files(directory);
        var bare = ToolRun.WriteFile(directory, new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>").BuildClassic(1), "bare.pdf");
        var name = new string('A', 100_000);

        var run = ToolRun.Of([verb, bare, .. action, "-o", output]);
        var unmatched = ToolRun.Of([verb, noted, .. action, "--by", name, "-o", output]);
        var refused = ToolRun.Of([verb, noted, .. action, "--type", name, "-o", output]);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {bare}: the document has no page");
        unmatched.ExitCode.Should().Be(ToolExitCode.Success);
        unmatched.Error.Length.Should().BeLessThan(600);
        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Length.Should().BeLessThan(600);
    }

    [Fact]
    public void What_hidden_layers_take_along_and_what_matches_nothing_are_said()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [10 0 R] /D << /OFF [10 0 R] >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [4 0 R 5 0 R] >>")
            .WithObject(4, "<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /OC 10 0 R >>")
            .WithObject(5, "<< /Type /Annot /Subtype /Square /Rect [0 0 9 9] /OC 10 0 R /T (A) >>")
            .WithObject(10, "<< /Type /OCG /Name (Draft) >>")
            .BuildClassic(1));
        var output = Path.Combine(directory.Path, "out.pdf");

        var both = ToolRun.Of("flatten", input, "--layers", "--type", "Circle", "--type", "Square", "--by", "B", "-o", output);
        var one = ToolRun.Of("flatten", input, "--layers", "-o", output, "--overwrite");
        var json = ToolRun.Of("flatten", input, "--layers", "--type", "Circle", "-o", output, "--overwrite", "--json");

        both.Output.Should().Contain("  2 annotations not flattened went with the layers that hid them.");
        both.Error.ReplaceLineEndings("\n").Should().Be("No annotation of the document is of the kind Circle.\nNo annotation of the document is by B.\n");
        one.Output.Should().Contain("  1 annotation not flattened went with the layers that hid it.");
        one.Error.Should().BeEmpty();
        json.Error.Should().StartWith("No annotation of the document is of the kind Circle.");
        using var parsed = JsonDocument.Parse(json.Output);
        CorpusToolTests.Evaluate(CorpusToolTests.FlattenSchema.Value, parsed, "hidden");
        parsed.RootElement.GetProperty("layers").GetProperty("annotationsRemoved").GetInt32().Should().Be(2);
    }

    [Theory]
    [InlineData("10 0 R", "1 layer stayed: a page that draws in it could not be read.")]
    [InlineData("10 0 R 11 0 R", "2 layers stayed: a page that draws in them could not be read.")]
    public void A_layer_that_stays_is_said_and_the_exit_code_says_it_too(string layers, string said)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [{layers}] /D << /OFF [{layers}] >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 6 0 R /Resources << /Properties << /A 10 0 R /B 11 0 R >> >> >>")
            .WithObject(6, "<< /Length 6 /Filter /FlateDecode >>\nstream\nabcdef\nendstream")
            .WithObject(10, "<< /Type /OCG /Name (Draft) >>")
            .WithObject(11, "<< /Type /OCG /Name (Plan) >>")
            .BuildClassic(1));
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("flatten", input, "--layers", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Undecided, run.Error);
        run.Output.Should().StartWith($"Flattened no annotation and no layer into {output}: ").And.Contain("  " + said);
    }

    [Fact]
    public void A_file_is_flattened_in_place_and_in_an_update_where_that_is_asked()
    {
        using var directory = new TempDirectory();
        var (noted, _) = Files(directory);
        var before = File.ReadAllBytes(noted);

        ToolRun.Of("flatten", noted, "-o", noted, "--incremental").Output.Should().StartWith($"Flattened 4 annotations into {noted}: incremental update, ");

        File.ReadAllBytes(noted).AsSpan()[..before.Length].SequenceEqual(before).Should().BeTrue();
    }

    [Fact]
    public void A_drawing_that_breaks_a_claim_is_refused_unless_the_claim_may_go()
    {
        using var directory = new TempDirectory();
        var input = Path.Combine(directory.Path, "claiming.pdf");
        var output = Path.Combine(directory.Path, "out.pdf");

        using (var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("vendor/verapdf/pdfa1b-annotations-pass.pdf")))
        {
            var id = document.Pages[(PdfPageIndex)0].Id!.Value;
            var page = ((PdfDictionary)document.GetObject(id)).Clone();
            var highlight = new PdfDictionary(2);
            highlight.Set(PdfName.Subtype, PdfName.Get("Highlight"));
            highlight.Set(PdfName.Get("QuadPoints"), new PdfArray([.. ((int[])[100, 700, 200, 700, 100, 690, 200, 690]).Select(static number => PdfInteger.Create(number))]));
            page.Set(PdfName.Get("Annots"), new PdfArray([highlight]));
            document.SetObject(id, page);
            document.Save(input);
        }

        var refused = ToolRun.Of("flatten", input, "-o", output);

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().Contain("pass --remove-broken-claims").And.NotContain("RemoveBrokenClaims").And.StartWith($"adpdf: refused: {input}: ");
        File.Exists(output).Should().BeFalse();
        ToolRun.Of("flatten", input, "-o", output, "--remove-broken-claims").Output.Should().StartWith("Flattened 1 annotation into ").And.Contain("conformance-claim-removed");
    }

    [Theory]
    [InlineData("Missing argument: FILE.")]
    [InlineData("Missing option: -o OUT.", "a.pdf")]
    [InlineData("Unexpected argument 'b.pdf': one FILE is expected.", "a.pdf", "b.pdf")]
    [InlineData("Invalid value 'screen' of --as: everything, printed or shown.", "a.pdf", "-o", "b.pdf", "--as", "screen")]
    [InlineData("Invalid value 'Link' of --type: a link shows nothing to draw; annotations FILE remove takes it out.", "a.pdf", "-o", "b.pdf", "--type", "link")]
    [InlineData("Invalid value 'Widget' of --type: the face of a form field stays, or the field would have none.", "a.pdf", "-o", "b.pdf", "--type", "Widget")]
    public void A_command_line_that_makes_no_sense_is_refused(string because, params string[] arguments)
    {
        var run = ToolRun.Of(["flatten", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {because}");
    }

    private static (string Noted, string Output) Files(TempDirectory directory)
    {
        var input = ToolRun.WriteFile(directory, ImposedDocument.Of(["", ""]));
        var noted = Path.Combine(directory.Path, "noted.pdf");
        var notes = Path.Combine(directory.Path, "notes.json");
        File.WriteAllText(notes, Notes);
        ToolRun.Of("annotations", input, "add", notes, "-o", noted).ExitCode.Should().Be(ToolExitCode.Success);
        return (noted, Path.Combine(directory.Path, "out.pdf"));
    }
}
