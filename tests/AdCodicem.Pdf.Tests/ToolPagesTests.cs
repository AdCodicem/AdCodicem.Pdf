using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The verb <c>pages</c> in-process (M06, slice 12): each action over M06's page edits, the page ranges it reads, its text,
/// its JSON, and its exit codes.
/// </summary>
public class ToolPagesTests
{
    /// <summary>Five pages, page n (from 1) as wide as n hundred points, and a named destination on page 2.</summary>
    internal static readonly string[] FivePages =
    [
        "<< /Type /Catalog /Pages 2 0 R /Dests << /chapter [4 0 R /Fit] >> >>",
        "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R 6 0 R 7 0 R] /Count 5 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 800] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 800] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 800] /Rotate 90 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 800] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 500 800] >>",
    ];

    /// <summary>Three pages, page n (from 1) as wide as 600 plus n tens of points: the pages another file brings.</summary>
    private static readonly string[] ThreePages =
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 610 800] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 620 800] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 630 800] >>",
    ];

    public static TheoryData<string, int[]> Ranges => new()
    {
        { "1-3,4,z", [0, 1, 2, 3, 4] },
        { "5-3", [4, 3, 2] },
        { "z-4", [4, 3] },
        { "2,2,1-3", [1, 0, 2] },
        { "z", [4] },
        { "1-z:odd,!3", [0, 4] },
    };

    [Theory]
    [MemberData(nameof(Ranges))]
    public void Page_selections_name_pages_from_one_in_the_order_written_each_once(string text, int[] indexes)
    {
        using var document = PageLabelTests.Open(5, "<< /Type /Catalog /Pages 2 0 R >>");

        PageSelections.Parse(text).ResolveIn(document).Select(page => (int)page).Should().Equal(indexes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("1-")]
    [InlineData("1,,2")]
    [InlineData("Z")]
    public void Page_selections_refuse_what_is_not_one(string text)
    {
        FluentActions.Invoking(() => PageSelections.Parse(text)).Should().Throw<ToolUsageException>().WithMessage($"Invalid pages '{text}', at character *: a page is expected*");
    }

    [Theory]
    [InlineData("alias/p.pdf", true)]
    [InlineData("real/link.pdf", false)]
    public void An_edit_written_over_its_input_through_a_link_is_whole(string output, bool replaced)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a link.");
        using var directory = new TempDirectory();
        var real = Directory.CreateDirectory(Path.Combine(directory.Path, "real")).FullName;
        var input = Path.Combine(real, "p.pdf");
        File.WriteAllBytes(input, File.ReadAllBytes(Write(directory, "five.pdf", FivePages)));
        Directory.CreateSymbolicLink(Path.Combine(directory.Path, "alias"), "real");
        File.CreateSymbolicLink(Path.Combine(real, "link.pdf"), "p.pdf");
        var written = Path.Combine(directory.Path, output);

        var run = ToolRun.Of("pages", input, "-o", written, "remove", "1");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var result = new PdfReader().Open(written);
        result.Pages.Count.Should().Be(4);
        using var read = new PdfReader().Open(input);
        read.Pages.Count.Should().Be(replaced ? 4 : 5);
        new FileInfo(written).LinkTarget.Should().BeNull("the file written takes the place of a link");
    }

    [Fact]
    public void Page_selections_stop_at_the_last_page_or_the_place_after_it()
    {
        using var document = PageLabelTests.Open(5, "<< /Type /Catalog /Pages 2 0 R >>");

        FluentActions.Invoking(() => PageSelections.Parse("6").ResolveIn(document)).Should().Throw<ToolUsageException>()
            .WithMessage("Invalid pages '6': The selection names page 6, past the last page, 5.");
        Places("6").Should().Equal(5);
        Places("6-6").Should().Equal(5);
        Places("2,z,6").Should().BeEquivalentTo([1, 4, 5]);
        Places("4-6").Should().BeEquivalentTo([3, 4, 5]);
        Places("6-4").Should().BeEquivalentTo([3, 4, 5]);
        Places("z-6").Should().BeEquivalentTo([4, 5]);
        FluentActions.Invoking(() => Places("7")).Should().Throw<ToolUsageException>().WithMessage("*page 7, past the last page, 5.");
        FluentActions.Invoking(() => Places("6:odd")).Should().Throw<ToolUsageException>("a place is not a page a selection keeps or excludes");

        using var empty = PageLabelTests.Open(0, "<< /Type /Catalog /Pages 2 0 R >>");
        PageSelections.Parse("1").PlacesIn(empty).Select(place => (int)place).Should().Equal(0);
        FluentActions.Invoking(() => PageSelections.Parse("z").PlacesIn(empty)).Should().Throw<ToolUsageException>().WithMessage("*names a page, z, and the document has none.");

        IEnumerable<int> Places(string text) => PageSelections.Parse(text).PlacesIn(document).Select(place => (int)place);
    }

    [Fact]
    public void Page_selections_refuse_a_repeat_where_its_place_would_be_ambiguous_and_a_selection_of_no_page()
    {
        using var document = PageLabelTests.Open(5, "<< /Type /Catalog /Pages 2 0 R >>");

        FluentActions.Invoking(() => PageSelections.Parse("1-3,2").ResolveIn(document, refuseRepeats: true))
            .Should().Throw<ToolUsageException>().WithMessage("Invalid pages '1-3,2': page 2 is named twice.");
        FluentActions.Invoking(() => PageSelections.Parse("2,!2").ResolveIn(document)).Should().Throw<ToolUsageException>().WithMessage("Invalid pages '2,!2': no page is left.");
    }

    [Fact]
    public void Select_keeps_the_pages_named_in_the_order_named()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "select", "4,1,z");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        Widths(output).Should().Equal(400, 100, 500);
        run.Output.Should().Be($"Kept 3 pages into {output}: 3 pages, full rewrite, {new FileInfo(output).Length} bytes.\n  assembly.named-destination-removed: 1\n");
    }

    [Fact]
    public void Select_of_every_page_in_order_changes_none()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        ToolRun.Of("pages", input, "-o", output, "select", "1-z").ExitCode.Should().Be(ToolExitCode.Success);

        Widths(output).Should().Equal(100, 200, 300, 400, 500);
    }

    [Fact]
    public void Remove_takes_the_pages_out_and_reports_what_pointed_at_them_in_its_json()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "remove", "2,4", "--incremental", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        Widths(output).Should().Equal(100, 300, 500);
        run.Output.Should().Be(
            $$"""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-pages-1.json",
              "action": "remove",
              "named": 2,
              "pages": {
                "before": 5,
                "after": 3
              },
              "mode": "incremental",
              "version": "1.7",
              "bytesWritten": {{new FileInfo(output).Length}},
              "report": [
                {
                  "code": "assembly.named-destination-removed",
                  "pageIndex": 1,
                  "message": "Named destination /chapter pointed at a page removed."
                }
              ],
              "diagnostics": []
            }

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Remove_of_every_page_is_refused()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "remove", "1-z");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith("adpdf: Removing every page leaves no document");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void Rotate_turns_the_pages_named_a_quarter_by_default_or_as_asked()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        ToolRun.Of("pages", input, "-o", output, "rotate", "1,3").ExitCode.Should().Be(ToolExitCode.Success);
        Rotations(output).Should().Equal(90, 0, 180, 0, 0);

        var run = ToolRun.Of("pages", input, "-o", output, "--overwrite", "rotate", "3", "--degrees", "-90");
        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().StartWith($"Turned 1 page into {output}: 5 pages, full rewrite,");
        Rotations(output).Should().Equal(0, 0, 0, 0, 0);
    }

    [Theory]
    [InlineData("45")]
    [InlineData("ninety")]
    public void Rotate_refuses_what_is_no_multiple_of_ninety(string degrees)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "rotate", "1", "--degrees", degrees);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: Invalid degrees '{degrees}': a multiple of 90");
    }

    [Theory]
    [InlineData("z,1", "3", new[] { 200, 500, 100, 300, 400 })]
    [InlineData("1,2", "6", new[] { 300, 400, 500, 100, 200 })]
    [InlineData("2", "1", new[] { 200, 100, 300, 400, 500 })]
    [InlineData("2,3", "2", new[] { 100, 200, 300, 400, 500 })]
    [InlineData("3,2", "3", new[] { 100, 300, 200, 400, 500 })]
    public void Move_puts_the_pages_named_before_the_place_given(string pages, string place, int[] widths)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "move", pages, "--to", place, "--incremental");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        Widths(output).Should().Equal(widths);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("7")]
    [InlineData("first")]
    public void Move_refuses_a_place_outside_the_document(string place)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "move", "1", "--to", place);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: Invalid place '{place}': a page number from 1 to 6");
    }

    [Fact]
    public void Insert_blank_adds_a_page_the_size_of_the_one_it_goes_before_or_of_the_last()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "insert-blank", "2,6");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().StartWith($"Inserted 2 blank pages into {output}: 7 pages,");
        Widths(output).Should().Equal(100, 200, 200, 300, 400, 500, 500);
    }

    [Theory]
    [InlineData("a4", 595.28, 841.89)]
    [InlineData("LETTER", 612, 792)]
    [InlineData("100.5x200", 100.5, 200)]
    public void Insert_blank_takes_the_size_asked(string size, double width, double height)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        ToolRun.Of("pages", input, "-o", output, "insert-blank", "1", "--size", size).ExitCode.Should().Be(ToolExitCode.Success);

        using var document = new PdfReader().Open(output);
        document.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, width, height));
        document.Pages.Count.Should().Be(6);
    }

    [Theory]
    [InlineData("a5")]
    [InlineData("0x100")]
    [InlineData("100x")]
    [InlineData("x100")]
    [InlineData("20000x100")]
    [InlineData("-5x100")]
    public void Insert_blank_refuses_a_size_no_page_has(string size)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "insert-blank", "1", "--size", size);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: Invalid size '{size}'");
    }

    [Theory]
    [InlineData("3,1", "2", new[] { 100, 630, 610, 200, 300, 400, 500 })]
    [InlineData("1-z", "6", new[] { 100, 200, 300, 400, 500, 610, 620, 630 })]
    [InlineData("z", "1", new[] { 630, 100, 200, 300, 400, 500 })]
    public void Insert_puts_the_pages_named_of_another_file_before_the_place_given(string pages, string place, int[] widths)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var source = Write(directory, "source.pdf", ThreePages);

        var run = ToolRun.Of("pages", input, "-o", output, "insert", pages, "--from", source, "--to", place);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        Widths(output).Should().Equal(widths);
        run.Output.Should().StartWith($"Inserted {widths.Length - 5} page{(widths.Length == 6 ? "" : "s")} into {output}: {widths.Length} pages, full rewrite, ");
    }

    [Fact]
    public void Pages_help_names_the_insert_action_and_the_file_its_pages_come_from()
    {
        var run = ToolRun.Of("pages", "--help");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().StartWith("Usage: adpdf pages IN -o OUT select|remove|rotate|move|insert|insert-blank PAGES [options]\n")
            .And.Contain("--from FILE").And.Contain("insert: the file the pages named come from.");
    }

    [Fact]
    public void Insert_reports_the_pages_named_and_the_count_before_and_after_in_its_json()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var source = Write(directory, "source.pdf", ThreePages);

        var run = ToolRun.Of("pages", input, "-o", output, "insert", "2-3", "--from", source, "--to", "1", "--incremental", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        Widths(output).Should().Equal(620, 630, 100, 200, 300, 400, 500);
        run.Output.Should().Be(
            $$"""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-pages-1.json",
              "action": "insert",
              "named": 2,
              "pages": {
                "before": 5,
                "after": 7
              },
              "mode": "incremental",
              "version": "1.7",
              "bytesWritten": {{new FileInfo(output).Length}},
              "report": [],
              "diagnostics": []
            }

            """.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("label:A-6", 4)]
    [InlineData("label:A-3..A-6", 1, 2, 3, 4)]
    [InlineData("1-6", 1, 2, 3, 4, 5, 6)]
    [InlineData("6-r2", 4, 5, 6)]
    [InlineData("1-z,!3-5,6", 1, 2, 6)]
    [InlineData("2,!2,6", 6)]
    public void A_blank_page_goes_before_each_page_named_or_after_the_last(string pages, params int[] before)
    {
        using var directory = new TempDirectory();
        var (_, output) = Files(directory);
        var input = Write(directory, "labeled.pdf", ["<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /D /P (A-) /St 3 >>] >> >>", .. FivePages[1..]]);

        var run = ToolRun.Of("pages", input, "-o", output, "insert-blank", pages, "--size", "20x20");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var document = new PdfReader().Open(output);
        var expected = Enumerable.Range(1, 6).SelectMany(page => before.Contains(page) ? (bool[])[true, false] : [false]).SkipLast(1);
        document.Pages.Select(page => page.MediaBox.Width == 20).Should().Equal(expected);
    }

    [Theory]
    [InlineData("6-7", "The selection names page 6, past the last page, 5.")]
    [InlineData("1-z,!3-6", "The selection names page 6, past the last page, 5.")]
    [InlineData("1,!1", "no page is left.")]
    [InlineData("label:A-6", "The selection names the label 'A-6', which no page of the document shows.")]
    public void A_blank_page_s_place_the_document_lacks_is_refused_as_it_was_written(string pages, string message)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", output, "insert-blank", pages);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain($"Invalid pages '{pages}': {message}\n");
    }

    [Theory]
    [InlineData("4", "Invalid pages '4': The selection names page 4, past the last page, 3.")]
    [InlineData("1,1", "Invalid pages '1,1': page 1 is named twice.")]
    public void Insert_refuses_pages_the_other_file_does_not_have_and_names_that_file(string pages, string message)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var source = Write(directory, "source.pdf", ThreePages);

        var run = ToolRun.Of("pages", input, "-o", output, "insert", pages, "--from", source, "--to", "1");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {source}: {message}\n");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void Insert_refuses_a_place_outside_the_document()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var source = Write(directory, "source.pdf", ThreePages);

        var run = ToolRun.Of("pages", input, "-o", output, "insert", "1", "--from", source, "--to", "7");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith("adpdf: Invalid place '7': a page number from 1 to 6, one past the last page.\n");
    }

    [Fact]
    public void Insert_from_a_file_with_no_page_or_none_at_all_ends_with_the_unreadable_code()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var empty = Write(directory, "empty.pdf", "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] /Count 0 >>");
        var missing = Path.Combine(directory.Path, "missing.pdf");

        var none = ToolRun.Of("pages", input, "-o", output, "insert", "1", "--from", empty, "--to", "1");
        var absent = ToolRun.Of("pages", input, "-o", output, "insert", "1", "--from", missing, "--to", "1");

        none.ExitCode.Should().Be(ToolExitCode.Unreadable);
        none.Error.Should().Be($"adpdf: {empty}: the document has no page to take.\n");
        absent.ExitCode.Should().Be(ToolExitCode.Unreadable);
        absent.Error.Should().StartWith($"adpdf: {missing}: ");
        File.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("1-z", "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 >>")]
    [InlineData("3,1", "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>", "<< /Type /Pages /Parent 2 0 R /Kids [6 0 R] /Count 1 >>", "<< /Type /Page /Parent 2 0 R >>", "<< /Type /Pages /Parent 2 0 R /Kids [6 0 R] /Count 1 >>", "<< /Type /Page /Parent 3 0 R >>")]
    public void Insert_of_one_page_object_named_twice_through_a_tree_that_lists_it_twice_ends_with_the_unreadable_code_and_names_that_file(
        string pages, string tree, params string[] more)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var source = Write(directory, "source.pdf", ["<< /Type /Catalog /Pages 2 0 R >>", tree, .. more.Length > 0 ? more : ["<< /Type /Page /Parent 2 0 R >>"]]);

        var run = ToolRun.Of("pages", input, "-o", output, "insert", pages, "--from", source, "--to", "1");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable, run.Error);
        run.Error.Should().Be($"adpdf: {source}: two of the pages named are one page object its tree lists twice, which one insertion cannot copy twice. Insert them in separate runs.\n");
        File.Exists(output).Should().BeFalse("nothing is written");
    }

    [Fact]
    public void Insert_of_a_value_nesting_past_what_the_document_reads_back_ends_with_the_unreadable_code_unless_the_limits_are_lifted()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        // An output intent whose value nests as deep as the reader reads: copied into the document's catalog, one level deeper.
        var source = Write(
            directory,
            "source.pdf",
            "<< /Type /Catalog /Pages 2 0 R /OutputIntents 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 610 800] >>",
            $"[<< /Type /OutputIntent /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) /X {new string('[', 126)}1{new string(']', 126)} >>]");

        var refused = ToolRun.Of("pages", input, "-o", output, "insert", "1", "--from", source, "--to", "1");

        refused.ExitCode.Should().Be(ToolExitCode.Unreadable, refused.Error);
        refused.Error.Should().StartWith($"adpdf: {source}: The object nests containers deeper than ")
            .And.EndWith(" Run with --no-limits to read past it, for a file you trust.\n");
        File.Exists(output).Should().BeFalse("nothing is written");

        var lifted = ToolRun.Of("pages", input, "-o", output, "insert", "1", "--from", source, "--to", "1", "--no-limits");

        lifted.ExitCode.Should().Be(ToolExitCode.Success, lifted.Error);
        Widths(output).Should().Equal(610, 100, 200, 300, 400, 500);
    }

    [Fact]
    public void An_update_that_needs_a_number_past_the_last_the_input_names_ends_with_the_unreadable_code_and_a_full_rewrite_writes_it()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, HighNumberFile.Of(2147483646, 2147483647), "input.pdf");
        var output = Path.Combine(directory.Path, "out.pdf");

        var refused = ToolRun.Of("pages", input, "-o", output, "insert-blank", "1", "--incremental");

        refused.ExitCode.Should().Be(ToolExitCode.Unreadable, refused.Error);
        refused.Error.Should().StartWith($"adpdf: {input}: ").And.EndWith("Save without --incremental, which numbers the objects again.\n");
        File.Exists(output).Should().BeFalse("nothing is written");

        var rewritten = ToolRun.Of("pages", input, "-o", output, "insert-blank", "1");

        rewritten.ExitCode.Should().Be(ToolExitCode.Success, rewritten.Error);
        Widths(output).Should().Equal(100, 100);
    }

    [Fact]
    public void Insert_names_no_limits_only_for_a_write_refused_at_a_bound_of_the_reader_the_run_has_not_lifted()
    {
        var nesting = new PdfWriteException("The object nests containers deeper than 100, the bound a reader follows (PdfReaderLimits.MaxNestingDepth): it would read as null.");
        var original = new PdfWriteException("The original file of the pages inserted holds 2147483648 bytes: pages inserted into a document carry a stream of at most 2147483647 bytes.");

        PagesCommand.NoLimitsRemedy(nesting, unbounded: false).Should().Be(" Run with --no-limits to read past it, for a file you trust.");
        PagesCommand.NoLimitsRemedy(nesting, unbounded: true).Should().BeEmpty("the limits are lifted already");
        PagesCommand.NoLimitsRemedy(original, unbounded: false).Should().BeEmpty("no limit lifts it");
        PagesCommand.NoLimitsRemedy(new ArgumentOutOfRangeException("index", "PdfReaderLimits"), unbounded: false).Should().BeEmpty("only a write's refusal meets a bound of the reader");
    }

    [Theory]
    [InlineData("--incremental")]
    [InlineData("--json")]
    public void Insert_into_a_file_that_names_the_last_number_but_one_ends_with_the_unreadable_code_in_either_mode_and_a_rebuild_clears_it(string option)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, HighNumberFile.Of(2147483646, 2147483647), "input.pdf");
        var source = Write(directory, "source.pdf", ThreePages);
        var output = Path.Combine(directory.Path, "out.pdf");
        var rebuilt = Path.Combine(directory.Path, "rebuilt.pdf");

        var refused = ToolRun.Of("pages", input, "-o", output, "insert", "1", "--from", source, "--to", "1", option);

        refused.ExitCode.Should().Be(ToolExitCode.Unreadable, refused.Error);
        refused.Error.Should().StartWith($"adpdf: {input}: No object number is left ")
            .And.EndWith("Run adpdf repair first, with --mode rebuild where the default repair is not enough.\n");
        File.Exists(output).Should().BeFalse("nothing is written");

        ToolRun.Of("repair", input, "-o", rebuilt, "--mode", "rebuild").ExitCode.Should().Be(ToolExitCode.Success);
        var inserted = ToolRun.Of("pages", rebuilt, "-o", output, "insert", "1", "--from", source, "--to", "1", option);

        inserted.ExitCode.Should().Be(ToolExitCode.Success, inserted.Error);
        Widths(output).Should().Equal(610, 100);
    }

    [Fact]
    public void Insert_escapes_the_control_characters_of_the_file_it_names_in_a_refusal()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var source = Write(directory, "x\u001b[31mred.pdf", ThreePages);

        var run = ToolRun.Of("pages", input, "-o", output, "insert", "9", "--from", source, "--to", "1");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().NotContain("\u001b").And.Contain("x\\u001b[31mred.pdf: Invalid pages '9'");
    }

    [Fact]
    public void Insert_into_a_tree_an_edit_cannot_change_ends_with_the_unreadable_code_and_names_the_repair()
    {
        using var directory = new TempDirectory();
        var input = Write(directory, "input.pdf", "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [4 0 R 5 0 R] /Count 2 >>", "<< /Type /Page /Parent 2 0 R >>", "3 0 R", "<< /Type /Page /Parent 2 0 R >>");
        var source = Write(directory, "source.pdf", ThreePages);

        var run = ToolRun.Of("pages", input, "-o", Path.Combine(directory.Path, "out.pdf"), "insert", "1", "--from", source, "--to", "1");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {input}: Page tree node ").And.EndWith("Run adpdf repair first, with --mode rebuild where the default repair is not enough.\n");
    }

    [Fact]
    public void Insert_may_write_over_the_file_its_pages_come_from()
    {
        using var directory = new TempDirectory();
        var (input, _) = Files(directory);
        var source = Write(directory, "source.pdf", ThreePages);

        ToolRun.Of("pages", input, "-o", source, "insert", "1", "--from", source, "--to", "6").ExitCode.Should().Be(ToolExitCode.Success);

        Widths(source).Should().Equal(100, 200, 300, 400, 500, 610);
        Directory.GetFiles(directory.Path).Should().HaveCount(2);
    }

    [Fact]
    public void A_certified_file_s_pages_are_refused_unless_the_caller_allows_its_certification_voided()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var certified = Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf");

        var refused = ToolRun.Of("pages", input, "-o", output, "insert", "1", "--from", certified, "--to", "1");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().Contain("certified").And.Contain("--allow-invalidating-signatures");
        File.Exists(output).Should().BeFalse("nothing is written");

        var inserted = ToolRun.Of("pages", input, "-o", output, "insert", "1", "--from", certified, "--to", "1", "--allow-invalidating-signatures", "--json");

        inserted.ExitCode.Should().Be(ToolExitCode.Success, inserted.Error);
        inserted.Output.Should().Contain("assembly.certification-voided");
        using var written = new PdfReader().Open(output);
        written.Pages.Should().HaveCount(6);
        written.GetSignatures().Should().BeEmpty("the certification does not survive its pages' copy");
    }

    [Fact]
    public void A_signed_file_keeps_its_signature_through_an_update_that_inserts_pages()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var source = Write(directory, "source.pdf", ThreePages);
        var signed = Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf");
        int before;

        using (var original = new PdfReader().Open(signed))
        {
            before = original.Pages.Count;
        }

        var run = ToolRun.Of("pages", signed, "-o", output, "insert", "2", "--from", source, "--to", $"{before + 1}", "--incremental");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var document = new PdfReader().Open(output);
        document.Pages.Should().HaveCount(before + 1);
        ((int)document.Pages[(PdfPageIndex)before].MediaBox.Width).Should().Be(620);
        document.GetSignatures().Should().ContainSingle();
        var revision = File.ReadAllBytes(signed);
        File.ReadAllBytes(output).AsSpan(0, revision.Length).SequenceEqual(revision).Should().BeTrue("the signed revision is left as it is");
    }

    [Theory]
    [InlineData("Option '--to' goes with move or insert only.", "rotate", "1", "--to", "2")]
    [InlineData("Option '--from' goes with insert only.", "select", "1", "--from", "other.pdf")]
    [InlineData("Missing option: --from FILE.", "insert", "1", "--to", "1")]
    [InlineData("Missing option: --to N.", "insert", "1", "--from", "other.pdf")]
    [InlineData("Option '--degrees' goes with rotate only.", "remove", "1", "--degrees", "90")]
    [InlineData("Option '--size' goes with insert-blank only.", "select", "1", "--size", "a4")]
    [InlineData("Missing option: --to N.", "move", "1")]
    [InlineData("Unknown action 'split': select, remove, rotate, move, insert or insert-blank.", "split", "1")]
    [InlineData("Invalid pages '1,1': page 1 is named twice.", "select", "1,1")]
    [InlineData("Missing arguments: IN, then the action, then the pages.", "remove")]
    [InlineData("Unexpected argument 'extra': IN, the action and the pages are expected.", "remove", "1", "extra")]
    public void Pages_refuses_a_command_line_that_does_not_fit_its_action(string message, params string[] tail)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of(["pages", input, "-o", output, .. tail]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}\n");
    }

    [Fact]
    public void Pages_may_write_over_its_input()
    {
        using var directory = new TempDirectory();
        var (input, _) = Files(directory);

        ToolRun.Of("pages", input, "-o", input, "remove", "1").ExitCode.Should().Be(ToolExitCode.Success);

        Widths(input).Should().Equal(200, 300, 400, 500);
        Directory.GetFiles(directory.Path).Should().ContainSingle();
    }

    [Fact]
    public void A_signed_file_keeps_its_signature_through_an_update_and_refuses_a_rewrite()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var signed = Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf");

        var refused = ToolRun.Of("pages", signed, "-o", output, "rotate", "1");
        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().Contain("--allow-invalidating-signatures");

        ToolRun.Of("pages", signed, "-o", output, "rotate", "1", "--incremental").ExitCode.Should().Be(ToolExitCode.Success);
        using var document = new PdfReader().Open(output);
        document.Pages[(PdfPageIndex)0].Rotate.Should().Be(PdfPageRotation.Clockwise90);
        document.GetSignatures().Should().ContainSingle();
    }

    [Fact]
    public void A_tree_an_edit_cannot_change_ends_with_the_unreadable_code_and_names_the_repair()
    {
        using var directory = new TempDirectory();
        var input = Write(directory, "input.pdf", "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [4 0 R 5 0 R] /Count 2 >>", "<< /Type /Page /Parent 2 0 R >>", "3 0 R", "<< /Type /Page /Parent 2 0 R >>");

        var run = ToolRun.Of("pages", input, "-o", Path.Combine(directory.Path, "out.pdf"), "remove", "1");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().EndWith("Run adpdf repair first, with --mode rebuild where the default repair is not enough.\n");
    }

    [Fact]
    public void An_output_that_cannot_be_written_ends_with_its_own_code()
    {
        using var directory = new TempDirectory();
        var (input, _) = Files(directory);

        var run = ToolRun.Of("pages", input, "-o", Path.Combine(directory.Path, "missing", "out.pdf"), "rotate", "1");

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
    }

    private static (string Input, string Output) Files(TempDirectory directory) =>
        (Write(directory, "input.pdf", FivePages), Path.Combine(directory.Path, "out.pdf"));

    internal static string Write(TempDirectory directory, string name, params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return ToolRun.WriteFile(directory, builder.BuildClassic(rootNumber: 1), name);
    }

    internal static int[] Widths(string path)
    {
        using var document = new PdfReader().Open(path);
        return [.. document.Pages.Select(page => (int)page.MediaBox.Width)];
    }

    private static int[] Rotations(string path)
    {
        using var document = new PdfReader().Open(path);
        return [.. document.Pages.Select(page => page.Rotate.Value)];
    }
}
