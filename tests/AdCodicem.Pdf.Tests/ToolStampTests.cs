using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>stamp</c> in-process (M09, slice 14): the mark each option gives, its text, its JSON and its exit codes.</summary>
public class ToolStampTests
{
    [Fact]
    public void Text_is_stamped_where_and_as_the_options_say()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("stamp", input, "-o", output, "--text", "Page {page}", "--position", "bottom-right", "--pages", "2-z", "--under", "--opacity", "0.5", "--angle=-90", "--id", "number");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().StartWith($"Put 1 mark on 2 of 3 pages into {output}: full rewrite, {new FileInfo(output).Length} bytes.\n");
        Written(input, stamper => document => stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Page {page}").AtBottomRight().OnPages(PdfPageSelection.Parse("2-z")).Under().Faded(0.5).Turned(270).KnownAs("number").Build()))
            .Should().Equal(File.ReadAllBytes(output));
    }

    [Theory]
    [InlineData("top-left", PdfMarkAnchor.TopLeft)]
    [InlineData("top-center", PdfMarkAnchor.TopCenter)]
    [InlineData("top-right", PdfMarkAnchor.TopRight)]
    [InlineData("middle-left", PdfMarkAnchor.MiddleLeft)]
    [InlineData("center", PdfMarkAnchor.Center)]
    [InlineData("middle-right", PdfMarkAnchor.MiddleRight)]
    [InlineData("bottom-left", PdfMarkAnchor.BottomLeft)]
    [InlineData("bottom-center", PdfMarkAnchor.BottomCenter)]
    [InlineData("bottom-right", PdfMarkAnchor.BottomRight)]
    public void Each_place_is_the_builder_s_with_its_own_distances(string option, PdfMarkAnchor anchor)
    {
        var builder = PdfStamp.CreateBuilder().Line("x");
        builder = anchor switch
        {
            PdfMarkAnchor.TopLeft => builder.AtTopLeft(),
            PdfMarkAnchor.TopCenter => builder.AtTopCenter(),
            PdfMarkAnchor.TopRight => builder.AtTopRight(),
            PdfMarkAnchor.MiddleLeft => builder.AtMiddleLeft(),
            PdfMarkAnchor.MiddleRight => builder.AtMiddleRight(),
            PdfMarkAnchor.BottomLeft => builder.AtBottomLeft(),
            PdfMarkAnchor.BottomCenter => builder.AtBottomCenter(),
            PdfMarkAnchor.BottomRight => builder.AtBottomRight(),
            _ => builder.AtCenter(),
        };

        MarkPlaces.All.Single(place => place.Option == option).Value.Should().Be(builder.Build().Place);
    }

    [Fact]
    public void A_header_and_a_footer_are_one_mark()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("stamp", input, "-o", output, "--header", "left=A=B", "--footer", "center={page} / {pages}", "--header", "right=C", "--footer=left=D", "--incremental", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        json.RootElement.GetProperty("mode").GetString().Should().Be("incremental");
        ToolRun.Compact(json.RootElement.GetProperty("marks")).Should().Be("[{\"kind\":\"headerFooter\",\"id\":\"header-footer\",\"pages\":3}]");
        var mark = PdfHeaderFooter.CreateBuilder().Header(slots => slots.Left("A=B").Right("C")).Footer(slots => slots.Left("D").Center("{page} / {pages}")).Build();
        Written(input, stamper => document => stamper.Stamp(document, mark), PdfSaveMode.Incremental).Should().Equal(File.ReadAllBytes(output));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData(":2", 1)]
    [InlineData(":r1", 2)]
    public void A_page_of_another_document_is_its_first_or_the_one_named(string suffix, int index)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var letterhead = Path.Combine(directory.Path, "letterhead.pdf");
        File.WriteAllBytes(letterhead, ThreePages());

        ToolRun.Of("stamp", input, "-o", output, "--pdf", letterhead + suffix, "--under").ExitCode.Should().Be(ToolExitCode.Success);

        using var other = new PdfReader().Open(letterhead);
        Written(input, stamper => document => stamper.Stamp(document, PdfStamp.CreateBuilder().Page(other, (PdfPageIndex)index).Under().Build()))
            .Should().Equal(File.ReadAllBytes(output));
    }

    [Fact]
    public void An_image_is_stamped_at_its_true_size()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var image = Corpus.PathOf("vendor/pngsuite/ch1n3p04.png");

        ToolRun.Of("stamp", input, "-o", output, "--image", image, "--position", "top-left").ExitCode.Should().Be(ToolExitCode.Success);

        Written(input, stamper => document => stamper.Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromFile(image)).AtTopLeft().Build()))
            .Should().Equal(File.ReadAllBytes(output));
    }

    [Theory]
    [InlineData("No mark is given: --text, --image, --pdf, --barcode, --header, --footer, --piece or --plan; or --remove to take one out.")]
    [InlineData("Options '--text' and '--image' give a mark each: put several with --plan.", "--image", "a", "--text", "b")]
    [InlineData("Options '--text' and '--header' give a mark each: put several with --plan.", "--header", "left=a", "--text", "b", "--footer", "left=c")]
    [InlineData("Options '--footer' and '--plan' give a mark each: put several with --plan.", "--footer", "left=a", "--plan", "b")]
    [InlineData("Option '--under' does not go with --plan: the plan says it of each mark.", "--plan", "p.json", "--under")]
    [InlineData("Option '--id' does not go with --plan: the plan says it of each mark.", "--plan", "p.json", "--id", "a")]
    [InlineData("Option '--position' goes with a stamp, not with --header: --text, --image, --pdf or --barcode.", "--header", "left=a", "--position", "center")]
    [InlineData("Option '--angle' goes with a stamp, not with --footer: --text, --image, --pdf or --barcode.", "--footer", "left=a", "--angle", "1")]
    [InlineData("Option '--angle' goes with a stamp, not with --piece: --text, --image, --pdf or --barcode.", "--piece", "1", "--firm", "a", "--angle", "1")]
    [InlineData("Option '--by' goes with --as-annotation: a stamp drawn in the page has no author.", "--text", "a", "--by", "b")]
    [InlineData("Option '--as-annotation' goes with one stamp, not with --plan: --text, --image, --pdf or --barcode.", "--plan", "p.json", "--as-annotation")]
    [InlineData("Option '--as-annotation' goes with one stamp, not with --header: --text, --image, --pdf or --barcode.", "--header", "left=a", "--as-annotation")]
    [InlineData("Option '--as-annotation' goes with one stamp, not with --footer: --text, --image, --pdf or --barcode.", "--footer", "left=a", "--as-annotation")]
    [InlineData("Option '--as-annotation' goes with one stamp, not with --piece: --text, --image, --pdf or --barcode.", "--piece", "1", "--firm", "a", "--as-annotation")]
    [InlineData("Option '--under' does not go with --as-annotation: an annotation is always over the page.", "--text", "a", "--as-annotation", "--under")]
    [InlineData("Option '--id' does not go with --as-annotation: an annotation is no mark this tool finds by its ID.", "--text", "a", "--as-annotation", "--id", "b")]
    [InlineData("Option '--refuse-replacement' does not go with --as-annotation: an annotation takes the place of none.", "--text", "a", "--as-annotation", "--refuse-replacement")]
    [InlineData("Option '--as-annotation' does not go with --remove, which puts no mark.", "--remove", "a", "--as-annotation")]
    [InlineData("Option '--layer' does not go with --remove, which puts no mark.", "--remove", "a", "--layer", "b")]
    [InlineData("Option '--print-only' does not go with --plan: the plan says it of each mark.", "--plan", "p.json", "--print-only")]
    [InlineData("Options '--print-only' and '--screen-only' leave the mark nowhere: give one, or none for both.", "--text", "a", "--screen-only", "--print-only")]
    [InlineData("Option '--layer' is given empty: ", "--text", "a", "--layer", "")]
    [InlineData("Options '--piece' and '--firm' go together: give both.", "--piece", "1")]
    [InlineData("Options '--piece' and '--firm' go together: give both.", "--firm", "a")]
    [InlineData("Option '--firm' goes with --piece, not with --plan.", "--firm", "a", "--plan", "p.json")]
    [InlineData("Options '--text' and '--piece' give a mark each: put several with --plan.", "--piece", "1", "--firm", "a", "--text", "b")]
    [InlineData("Options '--text' and '--barcode' give a mark each: put several with --plan.", "--barcode", "qr?data=A", "--text", "b")]
    [InlineData("Invalid value 'qr?data=' of --barcode: The barcode specification is wrong at position 8: ", "--barcode", "qr?data=")]
    [InlineData("Invalid value 'one' of --piece: ", "--piece", "one", "--firm", "a")]
    [InlineData("Invalid value ' ' of --firm: ", "--piece", "1", "--firm", " ")]
    [InlineData("Invalid pages '4': ", "--piece", "1", "--firm", "a", "--pages", "4")]
    [InlineData("Option '--text' is given twice.", "--text", "a", "--text", "b")]
    [InlineData("Option '--header' gives its left text twice.", "--header", "left=a", "--header", "left=b")]
    [InlineData("Invalid value 'up=a' of --header: SLOT=TEXT, SLOT being left, center or right.", "--header", "up=a")]
    [InlineData("Invalid value 'left' of --footer: SLOT=TEXT, SLOT being left, center or right.", "--footer", "left")]
    [InlineData("Invalid text '' of --footer: ", "--footer", "left=")]
    [InlineData("Invalid text '{foo}' of --text: A mark's text is wrong at position 0: no such field", "--text", "{foo}")]
    [InlineData("Invalid text '{piece}' of --text: The field at position 0 of the text is a piece's", "--text", "{piece}")]
    [InlineData("Invalid text '{piece}' of --header: The field at position 0 of the text is a piece's", "--header", "left={piece}")]
    [InlineData("Invalid value 'top' of --position: top-left, top-center, ", "--text", "a", "--position", "top")]
    [InlineData("Invalid value '2' of --opacity: The value must be less than or equal to 1.", "--text", "a", "--opacity", "2")]
    [InlineData("Invalid value 'half' of --opacity: It is no number from 0 to 1.", "--text", "a", "--opacity", "half")]
    [InlineData("Invalid value 'left' of --angle: It is no number of degrees.", "--text", "a", "--angle", "left")]
    [InlineData("Invalid value ' ' of --id: The value must not be empty.", "--text", "a", "--id", " ")]
    [InlineData("Invalid pages '0'", "--text", "a", "--pages", "0")]
    [InlineData("Invalid pages '4': ", "--text", "a", "--pages", "4")]
    public void What_the_options_say_wrong_is_a_usage_error_and_nothing_is_written(string message, params string[] options)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of(["stamp", input, "-o", output, .. options]);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: {message}");
        File.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData(":4", (int)ToolExitCode.Usage, ": Invalid pages '4': ")]
    [InlineData(":1-2", (int)ToolExitCode.Usage, ": a stamp draws one page, and '1-2' names several.")]
    [InlineData(".none", (int)ToolExitCode.Unreadable, ".none: ")]
    public void A_page_to_stamp_that_is_not_there_names_its_file(string suffix, int exitCode, string message)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("stamp", input, "-o", output, "--pdf", input + suffix);

        ((int)run.ExitCode).Should().Be(exitCode);
        run.Error.Should().StartWith($"adpdf: {input}{message}");
    }

    [Fact]
    public void An_empty_document_has_no_page_to_draw()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var empty = Path.Combine(directory.Path, "empty.pdf");
        File.WriteAllBytes(empty, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 0 /Kids [] >>")
            .BuildClassic(1));

        var drawn = ToolRun.Of("stamp", input, "-o", output, "--pdf", empty);
        var marked = ToolRun.Of("stamp", empty, "-o", output, "--text", "a");

        drawn.ExitCode.Should().Be(ToolExitCode.Usage);
        drawn.Error.Should().StartWith($"adpdf: {empty}: has no page 1, of 0.");
        marked.ExitCode.Should().Be(ToolExitCode.Unreadable);
        marked.Error.Should().Be($"adpdf: {empty}: the document has no page.\n");
        File.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("stamp", "--text", "a")]
    [InlineData("normalize", "--fit", "a4")]
    [InlineData("bates", "--prefix", "a", "--digits", "3")]
    public void A_damaged_document_that_lost_its_pages_is_refused_and_left_as_it_is(string verb, params string[] options)
    {
        using var directory = new TempDirectory();
        var written = File.ReadAllBytes(Corpus.PathOf("documents/damaged/reportlab-subscription-form-truncated-tail.pdf"));
        var input = ToolRun.WriteFile(directory, written, "input.pdf");

        var run = ToolRun.Of([verb, input, "-o", verb == "bates" ? directory.Path : input, "--overwrite", .. options]);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {input}: the document has no page; adpdf info says what is wrong with it.\n");
        File.ReadAllBytes(input).Should().Equal(written);
    }

    [Fact]
    public void A_refused_replacement_names_the_page_from_1_and_the_mark_as_it_is()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        ToolRun.Of("stamp", input, "-o", input, "--overwrite", "--text", "a", "--id", "Page 5", "--pages", "2").ExitCode.Should().Be(ToolExitCode.Success);

        var run = ToolRun.Of("stamp", input, "-o", output, "--text", "a", "--id", "Page 5", "--refuse-replacement");

        run.ExitCode.Should().Be(ToolExitCode.Refused);
        run.Error.Should().Contain("Page 2 has a mark known as \"Page 5\" already");
    }

    [Fact]
    public void A_piece_is_stamped_with_its_number_and_its_pages_with_theirs()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("stamp", input, "-o", output, "--piece", "2.1", "--firm", "Cabinet {Martin}", "--pages", "2-3", "--position", "top-left", "--id", "ours", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        var exhibit = PdfExhibitStamp.French("Cabinet {Martin}").ToBuilder().AtTopLeft().KnownAs("ours").Build();
        File.ReadAllBytes(output).Should().Equal(Written(input, stamper => document => stamper.Stamp(document, exhibit, [new PdfPiece(PdfExhibitNumber.Create("2.1"), [1..3])])));
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.StampSchema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue();
        ToolRun.Compact(json.RootElement.GetProperty("marks")).Should().Be("""[{"kind":"exhibit","id":"ours","pages":2,"pieces":[{"number":"2.1","pages":"2-3"}]}]""");
    }

    [Fact]
    public void The_pieces_of_a_volume_are_stamped_with_their_separators_and_each_page_is_counted_once()
    {
        // The header is put before the separators move its pages, and the last mark after: the pages marked are the document's, whatever the order.
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var plan = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(plan, """
            { "marks": [
              { "kind": "headerFooter", "header": { "left": "a" }, "pages": "3" },
              { "kind": "exhibit", "lines": [{ "text": "Exhibit {piece}" }], "separators": "{piece}", "pieces": [{ "number": "1", "title": "Contract", "pages": "1-2" }, { "number": "2", "pages": "3" }] },
              { "kind": "stamp", "elements": [{ "kind": "text", "text": "b" }], "pages": "5" }
            ] }
            """);

        var run = ToolRun.Of("stamp", input, "-o", output, "--plan", plan, "--json");
        var text = ToolRun.Of("stamp", input, "-o", output, "--overwrite", "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.StampSchema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue();
        ToolRun.Compact(json.RootElement.GetProperty("marks")[1].GetProperty("pieces")).Should()
            .Be("""[{"number":"1","pages":"2-3","separator":1},{"number":"2","pages":"5","separator":4}]""");
        json.RootElement.GetProperty("marks")[1].GetProperty("pages").GetInt32().Should().Be(4);
        json.RootElement.GetProperty("marked").GetInt32().Should().Be(4);
        json.RootElement.GetProperty("pages").GetInt32().Should().Be(5);
        text.Output.Should().StartWith($"Put 3 marks on 4 of 5 pages into {output}: ");
    }

    [Theory]
    [InlineData("""{ "number": "1" }, { "number": "2", "pages": "2" }""", ".pieces: Pieces 1 and 2 share page 2: ")]
    [InlineData("""{ "number": "1", "pages": "1" }, { "number": "2", "pages": "4" }""", ".pieces[1].pages: Invalid pages '4'")]
    public void Pieces_that_share_a_page_or_name_none_are_refused_by_their_place(string pieces, string problem)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var plan = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(plan, $$"""{ "marks": [{ "kind": "exhibit", "french": { "firm": "a" }, "pieces": [{{pieces}}] }] }""");

        var run = ToolRun.Of("stamp", input, "-o", output, "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {plan}: marks[0]{problem}");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void Pieces_whose_pages_do_not_follow_each_other_are_told_where_they_are_and_can_be_stamped_again()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var again = Path.Combine(directory.Path, "again.pdf");
        var plan = Path.Combine(directory.Path, "plan.json");
        void Plan(string members, string first, string second) =>
            File.WriteAllText(plan, $$"""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "{piece}" }], {{members}} "pieces": [{ "number": "1", "pages": "{{first}}" }, { "number": "2", "pages": "{{second}}" }] }] }""");
        string Marks(params string[] arguments)
        {
            var run = ToolRun.Of(["stamp", .. arguments, "--plan", plan, "--json"]);
            run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
            using var json = JsonDocument.Parse(run.Output);
            CorpusToolTests.StampSchema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue();
            return $"{json.RootElement.GetProperty("marked").GetInt32()} {ToolRun.Compact(json.RootElement.GetProperty("marks"))}";
        }

        // Every page of a piece, no page number asking for it, and its separator.
        Plan("\"extent\": \"everyPage\", \"separators\": \"a\",", "1,3", "2");
        Marks(input, "-o", output).Should().Be("""5 [{"kind":"exhibit","id":"exhibit","pages":5,"pieces":[{"number":"1","pages":"2,5","separator":1},{"number":"2","pages":"4","separator":3}]}]""");

        // The separators stay and are not marked again.
        Plan(string.Empty, "2,5", "4");
        Marks(output, "-o", again).Should().Be("""2 [{"kind":"exhibit","id":"exhibit","pages":2,"pieces":[{"number":"1","pages":"2,5","separator":1},{"number":"2","pages":"4","separator":3}]}]""");
    }

    [Fact]
    public void A_page_the_tree_lists_twice_is_counted_twice()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 3 /Kids [3 0 R 3 0 R 4 0 R] /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(1));
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("stamp", input, "-o", output, "--text", "x");

        run.Output.Should().StartWith($"Put 1 mark on 3 of 3 pages into {output}: ");
    }

    [Fact]
    public void Letters_drawn_as_boxes_are_told()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        ToolRun.Of("stamp", input, "-o", output, "--text", "日本語").Output.Should().Contain("  text.code-point-not-covered: ");
    }

    [Fact]
    public void An_image_many_marks_draw_is_opened_once()
    {
        var opened = new StampSources(new DocumentOpener(), unbounded: false);

        var first = opened.Image("logo.png", PdfStampSize.TrueSize);
        var second = opened.Image("logo.png", PdfStampSize.Wide(10));

        ReferenceEquals(second.Source.Value, first.Source.Value).Should().BeTrue();
        opened.Paths.Should().Equal("logo.png");
    }

    [Fact]
    public void An_image_that_cannot_be_drawn_is_named()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var missing = Path.Combine(directory.Path, "missing.png");

        foreach (var image in (string[])[input, missing, directory.Path])
        {
            var run = ToolRun.Of("stamp", input, "-o", output, "--image", image);

            run.ExitCode.Should().Be(ToolExitCode.Unreadable, run.Error);
            run.Error.Should().StartWith($"adpdf: {image}: ");
        }

        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_file_a_plan_draws_from_is_never_replaced()
    {
        using var directory = new TempDirectory();
        var (input, _) = Files(directory);
        var source = ToolRun.WriteFile(directory, ThreePages(), "letterhead.pdf");
        var plan = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(plan, """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "page", "file": "letterhead.pdf" }] }] }""");

        var run = ToolRun.Of("stamp", input, "-o", source, "--plan", plan, "--overwrite");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {source}: is a file the marks are drawn from; name another file after -o.");
        File.ReadAllBytes(source).Should().Equal(ThreePages());
    }

    [Theory]
    [InlineData("--image")]
    [InlineData("--pdf")]
    [InlineData("--plan")]
    public void A_file_the_marks_are_drawn_from_is_never_replaced(string option)
    {
        using var directory = new TempDirectory();
        var (input, _) = Files(directory);
        var source = Path.Combine(directory.Path, "source");
        File.WriteAllBytes(source, option == "--plan" ? """{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" } }] }"""u8.ToArray() : ThreePages());
        var before = File.ReadAllBytes(source);

        var run = ToolRun.Of("stamp", input, "-o", source, option, source, "--overwrite");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {source}: is a file the marks are drawn from; name another file after -o.");
        File.ReadAllBytes(source).Should().Equal(before);
    }

    [Fact]
    public void A_mark_that_breaks_a_claim_is_refused_until_the_claim_may_go()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var plan = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(plan, """{ "marks": [{ "kind": "headerFooter", "footer": { "center": "a" }, "style": { "font": { "standard": "Helvetica" } } }] }""");
        var input = Corpus.PathOf("documents/archival/libreoffice-report-pdfa2b.pdf");

        var refused = ToolRun.Of("stamp", input, "-o", output, "--plan", plan);
        var written = File.Exists(output);
        var removed = ToolRun.Of("stamp", input, "-o", output, "--plan", plan, "--remove-broken-claims", "--json");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().StartWith("adpdf: refused: The document claims ").And.Contain("to put the mark all the same, pass --remove-broken-claims.").And.NotContain("RemoveBrokenClaims");
        written.Should().BeFalse();
        removed.ExitCode.Should().Be(ToolExitCode.Success, removed.Error);
        removed.Output.Should().Contain("stamp.conformance-claim-removed");
    }

    [Fact]
    public void A_page_that_cannot_be_marked_is_the_input_s_fault()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>] >>")
            .BuildClassic(1));

        var run = ToolRun.Of("stamp", input, "-o", output, "--text", "a");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {input}: ");
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_mark_is_taken_out_of_every_page_that_has_it(PdfSaveMode mode)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var incremental = mode == PdfSaveMode.Incremental ? (string[])["--incremental"] : [];
        ToolRun.Of("stamp", input, "-o", output, "--text", "a", "--pages", "2-3").ExitCode.Should().Be(ToolExitCode.Success);
        ToolRun.Of("stamp", output, "-o", output, "--footer", "left=b").ExitCode.Should().Be(ToolExitCode.Success);
        var expected = Written(output, stamper => document => stamper.Remove(document, (PdfMarkId)"stamp"), mode);

        var run = ToolRun.Of(["stamp", output, "-o", output, "--remove", "stamp", .. incremental]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().StartWith($"Took 'stamp' out of 2 of 3 pages into {output}: {(mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite")}, ");
        File.ReadAllBytes(output).Should().Equal(expected);
        using var document = new PdfReader().Open(output);
        new PdfStamper().Find(document).Select(static mark => mark.Id).Should().Equal(PdfMarkId.HeaderFooter);
    }

    [Fact]
    public void The_JSON_of_a_mark_taken_out_names_it()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        ToolRun.Of("stamp", input, "-o", output, "--text", "a").ExitCode.Should().Be(ToolExitCode.Success);

        var run = ToolRun.Of("stamp", output, "-o", output, "--remove", "stamp", "--json");

        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.StampSchema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue();
        ToolRun.Compact(json.RootElement.GetProperty("removed")).Should().Be("""{"id":"stamp","pages":3}""");
        json.RootElement.TryGetProperty("marks", out _).Should().BeFalse();
    }

    [Fact]
    public void A_mark_no_page_has_is_refused_with_those_there_are()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var marked = Path.Combine(directory.Path, "marked.pdf");
        ToolRun.Of("stamp", input, "-o", marked, "--text", "a").ExitCode.Should().Be(ToolExitCode.Success);
        ToolRun.Of("stamp", marked, "-o", marked, "--header", "left=b").ExitCode.Should().Be(ToolExitCode.Success);

        var bare = ToolRun.Of("stamp", input, "-o", output, "--remove", "stamp");
        var other = ToolRun.Of("stamp", marked, "-o", output, "--remove", "received");
        var invalid = ToolRun.Of("stamp", marked, "-o", output, "--remove", "\u0001");

        bare.ExitCode.Should().Be(ToolExitCode.Usage);
        bare.Error.Should().StartWith($"adpdf: {input}: no page has a mark this tool or this library put.\n");
        other.ExitCode.Should().Be(ToolExitCode.Usage);
        other.Error.Should().StartWith($"adpdf: {marked}: no page has a mark known as 'received'; the document has: ").And.Contain("header-footer").And.Contain("stamp");
        invalid.ExitCode.Should().Be(ToolExitCode.Usage);
        invalid.Error.Should().StartWith("adpdf: Invalid value '\\u0001' of --remove: ");
        File.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("--text", "a")]
    [InlineData("--plan", "a")]
    [InlineData("--pages", "1")]
    [InlineData("--id", "a")]
    [InlineData("--piece", "1")]
    [InlineData("--firm", "a")]
    [InlineData("--under")]
    [InlineData("--remove-broken-claims")]
    [InlineData("--refuse-replacement")]
    public void An_option_of_a_mark_put_does_not_go_with_a_removal(params string[] option)
    {
        var run = ToolRun.Of(["stamp", "in.pdf", "-o", "out.pdf", "--remove", "stamp", .. option]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: Option '{option[0]}' does not go with --remove, which puts no mark.");
    }

    [Fact]
    public void A_mark_of_the_same_name_is_replaced_unless_that_is_refused()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        ToolRun.Of("stamp", input, "-o", output, "--text", "a").ExitCode.Should().Be(ToolExitCode.Success);
        var before = File.ReadAllBytes(output);

        var refused = ToolRun.Of("stamp", output, "-o", output, "--text", "b", "--refuse-replacement");
        var kept = File.ReadAllBytes(output);
        var named = ToolRun.Of("stamp", output, "-o", output, "--text", "b", "--refuse-replacement", "--id", "other");
        var replaced = ToolRun.Of("stamp", output, "-o", output, "--text", "c");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().StartWith($"adpdf: refused: {output}: Page ")
            .And.EndWith(" has a mark known as \"stamp\" already, which the options do not let another take the place of. Leave out --refuse-replacement to replace it.\n");
        kept.Should().Equal(before);
        named.ExitCode.Should().Be(ToolExitCode.Success, named.Error);
        replaced.ExitCode.Should().Be(ToolExitCode.Success, replaced.Error);
        using var document = new PdfReader().Open(output);
        new PdfStamper().Find(document).Select(static mark => mark.Id.Value).Should().BeEquivalentTo("stamp", "other");
    }

    /// <summary>No document without a page is written in its place, and no exception ends the run.</summary>
    [Theory]
    [InlineData("stamp", "--text", "a")]
    [InlineData("stamp", "--footer", "left=a")]
    [InlineData("stamp", "--firm", "a", "--piece", "1")]
    [InlineData("bates", "--prefix", "A", "--digits", "6")]
    [InlineData("normalize", "--fit", "a4")]
    public void A_document_whose_pages_are_lost_as_they_are_read_is_refused(string verb, params string[] options)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ImposedDocument.LostOnceRebuilt());
        var output = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of([verb, input, "-o", output, .. options]);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable, run.Error);
        run.Error.Should().Be($"adpdf: {input}: the document has no page; adpdf info says what is wrong with it.\n");
        Directory.GetFiles(directory.Path, "*", SearchOption.AllDirectories).Should().Equal(input);
    }

    /// <summary>A page asked for by its number is looked for among those left, and no exception ends the run.</summary>
    [Theory]
    [InlineData("LOST: Invalid pages '2': The selection names page 2", "stamp", "FILE", "--pdf", "LOST:2")]
    [InlineData("Invalid pages '2': The selection names page 2", "pages", "LOST", "remove", "2")]
    [InlineData("Invalid pages '2': The selection names page 2", "pages", "LOST", "select", "2")]
    [InlineData("LOST: Invalid pages '2': The selection names page 2", "pages", "FILE", "insert", "2", "--from", "LOST", "--to", "1")]
    [InlineData("Invalid page '2': a page number from 1 to 1.", "attachments", "LOST", "add", "FILE", "--page", "2")]
    public void A_page_lost_as_it_is_read_is_named_in_no_document(string error, string verb, params string[] arguments)
    {
        using var directory = new TempDirectory();
        var lost = ToolRun.WriteFile(directory, ImposedDocument.FirstLostOnceRebuilt());
        var file = Path.Combine(directory.Path, "file.pdf");
        File.WriteAllBytes(file, ThreePages());
        var output = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of([verb, .. arguments.Select(Named), "-o", output]);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: {Named(error)}");
        File.Exists(output).Should().BeFalse();

        string Named(string text) => text.Replace("LOST", lost, StringComparison.Ordinal).Replace("FILE", file, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Me Martin")]
    [InlineData(null)]
    public void A_stamp_as_an_annotation_is_what_the_annotator_puts(string? author)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        string[] options = ["stamp", input, "-o", output, "--overwrite", "--text", "RECEIVED {page}", "--position", "top-right", "--angle", "10", "--opacity", "0.5", "--pages", "1,3", "--as-annotation", .. author is null ? Array.Empty<string>() : ["--by", author]];

        var text = ToolRun.Of(options);
        var run = ToolRun.Of([.. options, "--json"]);

        text.Output.Should().StartWith($"Put a stamp as an annotation{(author is null ? string.Empty : $" by {author}")} on 2 of 3 pages into {output}: full rewrite, ");
        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.Evaluate(CorpusToolTests.StampSchema.Value, json, "annotated");
        var annotated = json.RootElement.GetProperty("annotated");
        annotated.GetProperty("pages").GetInt32().Should().Be(2);
        (annotated.TryGetProperty("by", out var by) ? by.GetString() : null).Should().Be(author);
        Written(input, _ => document => new PdfAnnotator().Stamp(
                document,
                PdfStamp.CreateBuilder().Line("RECEIVED {page}").AtTopRight().Turned(10).Faded(0.5).OnPages((PdfPageIndex)0, (PdfPageIndex)2).Build(),
                new PdfStampAnnotationOptions { Author = author }))
            .Should().Equal(File.ReadAllBytes(output));
    }

    [Theory]
    [InlineData(PdfVisibility.OnlyWhenPrinted, null, "--print-only")]
    [InlineData(PdfVisibility.OnlyOnScreen, null, "--screen-only")]
    [InlineData(PdfVisibility.EverywhereAlike, "Office use", "--layer", "Office use")]
    [InlineData(PdfVisibility.OnlyWhenPrinted, "Office use", "--print-only", "--layer", "Office use")]
    public void A_mark_is_seen_where_it_is_asked_and_in_the_layer_named(PdfVisibility visibility, string? layer, params string[] options)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var stamp = PdfStamp.CreateBuilder().Line("COPY").Build() with { Visibility = visibility, Layer = layer is null ? null : (PdfLayerName)layer };
        var footer = PdfHeaderFooter.CreateBuilder().Footer(static footer => footer.Center("COPY")).Build() with { Visibility = visibility, Layer = layer is null ? null : (PdfLayerName)layer };

        ToolRun.Of(["stamp", input, "-o", output, "--text", "COPY", .. options]).ExitCode.Should().Be(ToolExitCode.Success);
        Written(input, stamper => document => stamper.Stamp(document, stamp)).Should().Equal(File.ReadAllBytes(output));
        ToolRun.Of(["stamp", input, "-o", output, "--overwrite", "--footer", "center=COPY", .. options]).ExitCode.Should().Be(ToolExitCode.Success);
        Written(input, stamper => document => stamper.Stamp(document, footer)).Should().Equal(File.ReadAllBytes(output));
        ToolRun.Of(["stamp", input, "-o", output, "--overwrite", "--text", "COPY", "--as-annotation", .. options]).ExitCode.Should().Be(ToolExitCode.Success);
        Written(input, _ => document => new PdfAnnotator().Stamp(document, stamp)).Should().Equal(File.ReadAllBytes(output));
        using var annotated = new PdfReader().Open(output);
        annotated.Annotations.Select(static annotation => annotation.Layer).Distinct().Should().Equal(layer);
    }

    [Fact]
    public void A_claim_a_mark_seen_in_one_place_breaks_is_said_without_the_names_of_the_library()
    {
        using var directory = new TempDirectory();

        var run = ToolRun.Of("stamp", Corpus.PathOf("vendor/verapdf/pdfa2b-content-pass.pdf"), "--image", Corpus.PathOf("vendor/pngsuite/basn2c08.png"), "--print-only", "-o", Path.Combine(directory.Path, "out.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.Refused);
        run.Error.Should().Contain("have the mark seen everywhere").And.NotContain("EverywhereAlike");
    }

    [Fact]
    public void A_layer_no_file_can_name_is_refused()
    {
        var run = ToolRun.Of("stamp", "a.pdf", "-o", "b.pdf", "--text", "a", "--layer", "a\ud800");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain(" of --layer: ").And.NotContain("Parameter");
    }

    [Fact]
    public void A_stamp_as_an_annotation_that_cannot_be_put_says_why()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var direct = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [<< /Type /Page /MediaBox [0 0 612 792] >>] /Count 1 >>")
            .BuildClassic(1), "direct.pdf");
        var broken = ToolRun.WriteFile(directory, "no image"u8.ToArray(), "broken.png");

        var page = ToolRun.Of("stamp", direct, "-o", output, "--text", "a", "--as-annotation");
        var image = ToolRun.Of("stamp", input, "-o", output, "--image", broken, "--as-annotation");

        (page.ExitCode, image.ExitCode).Should().Be((ToolExitCode.Unreadable, ToolExitCode.Unreadable));
        page.Error.Should().StartWith($"adpdf: {direct}: ").And.Contain("Page 1");
        image.Error.Should().StartWith($"adpdf: {broken}: ");
        File.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("9", "Invalid pages '9': ")]
    [InlineData("2-z,7", "Invalid pages '2-z,7': ")]
    [InlineData("label:iv", "Invalid pages 'label:iv': ")]
    public void A_stamp_on_pages_the_document_lacks_is_refused_alike_drawn_or_as_an_annotation(string pages, string because)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var drawn = ToolRun.Of("stamp", input, "-o", output, "--text", "a", "--pages", pages);
        var annotated = ToolRun.Of("stamp", input, "-o", output, "--text", "a", "--pages", pages, "--as-annotation");

        annotated.ExitCode.Should().Be(ToolExitCode.Usage);
        annotated.Error.Should().StartWith($"adpdf: {because}").And.Be(drawn.Error);
        File.Exists(output).Should().BeFalse();
    }

    /// <summary>A document of three pages of 200 points a side.</summary>
    internal static byte[] ThreePages() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Count 3 /Kids [3 0 R 4 0 R 5 0 R] /MediaBox [0 0 200 200] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(5, "<< /Type /Page /Parent 2 0 R >>")
        .BuildClassic(1);

    /// <summary>What the library writes of <paramref name="input"/> with the marks <paramref name="mark"/> puts.</summary>
    private static byte[] Written(string input, Func<PdfStamper, Action<IPdfDocument>> mark, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var document = new PdfReader().Open(input);
        mark(new PdfStamper())(document);
        var written = new MemoryStream();
        document.Save(written, new PdfSaveOptions { Mode = mode });
        return written.ToArray();
    }

    private static (string Input, string Output) Files(TempDirectory directory) =>
        (ToolRun.WriteFile(directory, ThreePages()), Path.Combine(directory.Path, "out.pdf"));
}
