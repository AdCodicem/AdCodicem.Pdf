using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using static AdCodicem.Pdf.Tests.ImposedDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>M09's twelfth slice: the pages of a document laid on sheets, in a grid or as a booklet (ADR 74).</summary>
public sealed class PdfImposerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Two_pages_side_by_side_keep_their_size_by_default()
    {
        var (output, report, plan) = Impose(Of(3), _ => { });

        Cells(plan).Should().BeEquivalentTo<int[]>([[0, 1], [2, -1]], options => options.WithStrictOrdering());
        plan.Sheets[0].Size.Should().Be(new PdfPageSize(400, 300));
        plan.Sheets[0].Cells[1].Should().Be(new PdfImposedPage(new(200, 0, 400, 300), (PdfPageIndex)1, new(200, 0, 400, 300), 1, Turned: false));
        plan.Sheets[1].Cells[1].Should().Be(new PdfBlankCell(new(200, 0, 400, 300)));
        plan.Report.Entries.Should().BeEmpty();
        report.Entries.Should().BeEmpty();

        using var written = new PdfReader().Open(output);
        written.Pages.Count.Should().Be(2);
        written.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 400, 300));
        Drawn(written, 0).Should().Equal(0, 1);
        Drawn(written, 1).Should().Equal(2);
        PageContent(written.Pages[(PdfPageIndex)0]).Should().Be("q 1 0 0 1 0 0 cm /P1 Do Q\nq 1 0 0 1 200 0 cm /P2 Do Q\n");
        written.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, "", new[] { 0, 1, 2, 3, 4, 5 }, 0)]
    [InlineData(true, "", new[] { 0, 1, 2, 3, 4, 5 }, 0)]
    [InlineData(false, "/ViewerPreferences << /Direction /R2L >>", new[] { 0, 1, 2, 3, 4, 5 }, 200)]
    [InlineData(true, "/ViewerPreferences << /Direction /R2L >>", new[] { 0, 1, 2, 3, 4, 5 }, 200)]
    public void A_grid_is_filled_across_or_down_from_the_side_the_document_reads_from(bool down, string catalog, int[] pages, double first)
    {
        var (_, _, plan) = Impose(Of(6, catalog), options => _ = down ? options.AsGridReadDown(2, 3) : options.AsGrid(2, 3));

        Cells(plan).Should().ContainSingle().Which.Should().Equal(pages);
        var places = plan.Sheets[0].Cells.Select(cell => (cell.Area.Left, cell.Area.Bottom)).ToArray();
        places[0].Should().Be((first, 600));
        places[1].Should().Be(down ? (first, 300) : (200 - first, 600));
        places[^1].Should().Be((200 - first, 0));
    }

    [Theory]
    [InlineData(8, "", new[] { 7, 0, 1, 6, 5, 2, 3, 4 })]
    [InlineData(8, "/ViewerPreferences << /Direction /R2L >>", new[] { 0, 7, 6, 1, 2, 5, 4, 3 })]
    [InlineData(5, "", new[] { -1, 0, 1, -1, -1, 2, 3, 4 })]
    [InlineData(1, "", new[] { -1, 0, -1, -1 })]
    public void A_booklet_is_ordered_for_folding_and_its_blanks_reported(int pages, string catalog, int[] expected)
    {
        var (output, report, plan) = Impose(Of(pages, catalog), options => options.AsBooklet());

        Cells(plan).SelectMany(sheet => sheet).Should().Equal(expected);
        plan.Sheets[0].Cells.Select(cell => cell.Area.Left).Should().Equal(0, 200);
        using var written = new PdfReader().Open(output);
        written.Pages.Count.Should().Be(expected.Length / 2);
        Enumerable.Range(0, written.Pages.Count).SelectMany(sheet => Drawn(written, sheet)).Should().Equal(expected.Where(page => page >= 0));

        var blanks = expected.Length - pages;
        plan.Report.Entries.Select(entry => entry.Code).Should().Equal(blanks == 0 ? [] : [PdfOperationCode.BookletPadded]);
        report.Entries.Should().BeEquivalentTo(plan.Report.Entries);
        report.Entries.Should().OnlyContain(entry => entry.Message.Contains(blanks == 1 ? "1 blank page " : $"{blanks} blank pages "));
    }

    [Fact]
    public void A_given_sheet_scales_each_page_to_its_cell_within_the_margins_and_centers_it()
    {
        var (output, _, plan) = Impose(Of(["", "/MediaBox [0 0 50 50]"]), options => options.OnSheets(new(230, 170)).KeepMargins(10).SpaceCells(10));

        var cells = plan.Sheets.Should().ContainSingle().Which.Cells;
        cells[0].Should().Be(new PdfImposedPage(new(10, 10, 110, 160), (PdfPageIndex)0, new(10, 10, 110, 160), 0.5, Turned: false));
        cells[1].Should().Be(new PdfImposedPage(new(120, 10, 220, 160), (PdfPageIndex)1, new(120, 35, 220, 135), 2, Turned: false));
        using var written = new PdfReader().Open(output);
        PageContent(written.Pages[(PdfPageIndex)0]).Should().Be("q 0.5 0 0 0.5 10 10 cm /P1 Do Q\nq 2 0 0 2 120 35 cm /P2 Do Q\n");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_page_that_lies_among_pages_that_stand_is_turned_unless_pages_are_kept_upright(bool turned)
    {
        // The first lies: what most pages do decides.
        var (output, _, plan) = Impose(Of(["/MediaBox [0 0 300 200]", "", "/Rotate 90", "", ""]), options => _ = turned ? options.TurnPagesToFit() : options.KeepPagesUpright());

        plan.Sheets[0].Size.Should().Be(turned ? new PdfPageSize(400, 300) : new PdfPageSize(600, 300));
        plan.Sheets.SelectMany(sheet => sheet.Cells).OfType<PdfImposedPage>().Select(page => page.Turned).Should().Equal(turned, false, turned, false, false);
        using var written = new PdfReader().Open(output);
        PageContent(written.Pages[(PdfPageIndex)0]).Split('\n')[0].Should().Be(turned ? "q 0 1 -1 0 200 0 cm /P1 Do Q" : "q 1 0 0 1 0 50 cm /P1 Do Q");
        Drawn(written, 1).Should().Equal(2, 3);
    }

    [Theory]
    [InlineData("/MediaBox [0 0 300 200]", "", 600, 200, false)]
    [InlineData("", "/MediaBox [0 0 300 200]", 400, 300, false)]
    [InlineData("/MediaBox [0 0 300 300]", "/MediaBox [0 0 300 200]", 600, 300, false)]
    public void Where_as_many_pages_lie_as_stand_the_first_decides(string first, string second, double width, double height, bool firstTurned)
    {
        var (_, _, plan) = Impose(Of([first, second]), _ => { });

        plan.Sheets[0].Size.Should().Be(new PdfPageSize(width, height));
        ((PdfImposedPage)plan.Sheets[0].Cells[0]).Turned.Should().Be(firstTurned);
    }

    [Fact]
    public void Pages_of_several_sizes_share_a_cell_that_holds_the_largest_at_its_own()
    {
        var (_, _, plan) = Impose(Of(["", "/MediaBox [0 0 260 280]", "/MediaBox [0 0 100 100]"]), options => options.KeepMargins(5));

        plan.Sheets.Should().HaveCount(2).And.OnlyContain(sheet => sheet.Size == new PdfPageSize(530, 310));
        plan.Sheets.SelectMany(sheet => sheet.Cells).OfType<PdfImposedPage>().Should().OnlyContain(page => page.Scale == 1);
        ((PdfImposedPage)plan.Sheets[1].Cells[0]).Bounds.Should().Be(new PdfRectangle(85, 105, 185, 205));
    }

    [Fact]
    public void A_sheet_too_large_for_a_page_scales_every_page_alike()
    {
        var (_, _, plan) = Impose(Of(["/MediaBox [0 0 2000 1000]", ""]), options => options.AsGrid(10, 1).KeepPagesUpright());

        plan.Sheets[0].Size.Should().Be(new PdfPageSize(14_400, 720));
        plan.Sheets[0].Cells.OfType<PdfImposedPage>().Should().OnlyContain(page => Math.Abs(page.Scale - 0.72) < 1e-9);
    }

    [Fact]
    public void Borders_are_drawn_around_the_pages_in_a_color_of_their_own()
    {
        var (output, _, _) = Impose(Of(1), options => options.DrawBorders().OnSheets(new(400, 200)));

        using var written = new PdfReader().Open(output);
        var sheet = written.Pages[(PdfPageIndex)0];
        PageContent(sheet).Should().EndWith("Do Q\nq /Gray CS 0 SC 0.5 w 33.3333 0 133.3333 200 re S Q\n");
        ((PdfArray)sheet.Resources!.GetDictionary(PdfName.Get("ColorSpace"))!.Get(PdfName.Get("Gray"))!)[0].Should().Be(PdfName.Get("CalGray"));
    }

    [Fact]
    public void A_page_with_nothing_on_it_leaves_its_cell_empty()
    {
        var file = Of(["", ""], more: builder => builder.WithObject(20, "<< /Type /Page /Parent 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 3 /MediaBox [0 0 200 300] /Kids [20 0 R 99 0 R 10 0 R] >>"));

        var (output, report, _) = Impose(file, options => options.AsGrid(2, 1));

        using var written = new PdfReader().Open(output);
        PageContent(written.Pages[(PdfPageIndex)0]).Should().BeEmpty();
        written.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Contents).Should().BeFalse();
        Drawn(written, 1).Should().Equal(0);
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.BlankPageWritten).Which.Should().Match<PdfOperationEntry>(entry =>
            entry.PageIndex == (PdfPageIndex)1 && entry.Message.StartsWith("The page at index 1 ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_page_the_tree_lists_twice_is_drawn_twice()
    {
        var file = Of(["/Annots [30 0 R]"], more: builder => builder
            .WithObject(30, "<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /Dest [10 0 R /Fit] >>")
            .WithObject(2, "<< /Type /Pages /Count 2 /MediaBox [0 0 200 300] /Kids [10 0 R 10 0 R] >>"));

        var (output, report, _) = Impose(file, _ => { });

        using var written = new PdfReader().Open(output);
        Drawn(written, 0).Should().Equal(0, 0);
        report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry => entry.Code == PdfOperationCode.ImposedAnnotationsDropped && entry.PageIndex == (PdfPageIndex)1);
    }

    [Fact]
    public void A_sheet_blends_in_the_color_space_of_the_first_page_that_names_one()
    {
        var (output, _, _) = Impose(Of(["/Group << /S /Transparency >>", "/Group << /S /Transparency /CS /DeviceCMYK >>", "/Group << /S /Transparency /CS /DeviceRGB >>", ""]), options => options.AsGrid(3, 1));

        using var written = new PdfReader().Open(output);
        written.Pages[(PdfPageIndex)0].Dictionary.GetDictionary(PdfName.Get("Group"))!.Get(PdfName.Get("CS")).Should().Be(PdfName.Get("DeviceCMYK"));
        written.Pages[(PdfPageIndex)1].Dictionary.ContainsKey(PdfName.Get("Group")).Should().BeFalse();
    }

    [Fact]
    public void The_form_the_labels_and_the_structure_are_left_out_and_reported()
    {
        var file = Of(
            ["/StructParents 0 /Annots [30 0 R]", ""],
            "/AcroForm << /Fields [30 0 R] >> /PageLabels << /Nums [0 << /S /r >>] >> /MarkInfo << /Marked true >> /StructTreeRoot 40 0 R /Threads [50 0 R]",
            builder => builder
                .WithObject(30, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /Rect [0 0 9 9] /P 10 0 R >>")
                .WithObject(40, "<< /Type /StructTreeRoot /K 41 0 R /ParentTree << /Nums [0 [41 0 R]] >> >>")
                .WithObject(41, "<< /S /P /P 40 0 R /Pg 10 0 R /K 0 >>")
                .WithObject(50, "<< /Type /Thread /F 51 0 R >>")
                .WithObject(51, "<< /T 50 0 R /N 51 0 R /V 51 0 R /P 10 0 R /R [0 0 9 9] >>"));

        var (output, report, _) = Impose(file, _ => { });

        report.Entries.Select(entry => (entry.Code.Value, entry.PageIndex?.Value)).Should().BeEquivalentTo<(string, int?)>([
            (PdfOperationCodes.ImposedStructureDropped, null),
            (PdfOperationCodes.ImposedAnnotationsDropped, 0),
            (PdfOperationCodes.CatalogEntryDropped, null),
            (PdfOperationCodes.CatalogEntryDropped, null),
            (PdfOperationCodes.CatalogEntryDropped, null)]);
        using var written = new PdfReader().Open(output);
        written.Catalog!.Select(entry => entry.Key.Value).Should().BeEquivalentTo("Type", "Pages");
    }

    [Fact]
    public void The_edge_the_pages_were_turned_on_is_not_asked_of_the_sheets()
    {
        var (output, _, _) = Impose(Of(4, "/ViewerPreferences << /Duplex /DuplexFlipLongEdge /FitWindow true >>"), options => options.AsBooklet());

        using var written = new PdfReader().Open(output, cancellationToken: Token);
        var preferences = written.Catalog!.GetDictionary(PdfName.Get("ViewerPreferences"))!;
        preferences.ContainsKey(PdfName.Get("Duplex")).Should().BeFalse();
        preferences.ContainsKey(PdfName.Get("FitWindow")).Should().BeTrue();
    }

    [Theory]
    [InlineData(true, 1, 100, 10)]
    [InlineData(false, 1, 100, 150)]
    [InlineData(true, 100, 1, 10)]
    [InlineData(false, 100, 1, 150)]
    public void Cells_too_many_for_the_space_between_them_are_refused_across_as_down(bool given, int columns, int rows, double spacing)
    {
        using var document = new PdfReader().Open(Of(1));
        var imposer = new PdfImposer(options => _ = given
            ? options.AsGrid(columns, rows).SpaceCells(spacing).OnSheets(new(900, 900))
            : options.AsGrid(columns, rows).SpaceCells(spacing));

        FluentActions.Invoking(() => imposer.Analyze(document, cancellationToken: Token)).Should().Throw<ArgumentException>().WithMessage("*less than a point*");
    }

    [Fact]
    public void The_report_carries_what_the_writer_raised_after_what_reading_did()
    {
        var (output, report, _) = Impose(Of(2, "/Version /2.0"), options => options.SaveWith(save => save.WritePdf17()));

        Encoding.ASCII.GetString(output, 0, 8).Should().Be("%PDF-2.0");
        report.Diagnostics.Should().ContainSingle().Which.Diagnostic.Code.Should().Be(PdfDiagnosticCode.WriteVersionRaised);
    }

    [Fact]
    public void The_range_to_print_names_the_sheets()
    {
        var (output, _, _) = Impose(Of(6, "/ViewerPreferences << /PrintPageRange [1 1 3 4] >>"), _ => { });

        using var written = new PdfReader().Open(output);
        Numbers(written.Catalog!.GetDictionary(PdfName.Get("ViewerPreferences"))!.Get(PdfName.Get("PrintPageRange"))).Should().Equal(1, 2);
    }

    [Fact]
    public async Task An_asynchronous_write_and_a_second_one_give_the_same_bytes()
    {
        var file = Of(["/Annots [30 0 R]", "", ""], more: builder => builder.WithObject(30, "<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /Dest [20 0 R /Fit] >>"));
        var (first, report, _) = Impose(file, options => options.DrawBorders());
        using var document = new PdfReader().Open(file);
        var imposer = new PdfImposer(options => options.DrawBorders());
        var plan = imposer.Analyze(document, cancellationToken: Token);

        for (var i = 0; i < 2; i++)
        {
            using var output = new MemoryStream();
            var written = await imposer.WriteAsync(plan, output, cancellationToken: Token);

            output.ToArray().Should().Equal(first);
            written.Entries.Should().Equal(report.Entries);
        }
    }

    [Fact]
    public void Progress_counts_each_page_once_and_ends()
    {
        using var document = new PdfReader().Open(Of(3));
        var progress = new List<PdfProgress>();
        var sink = NSubstitute.Substitute.For<IProgress<PdfProgress>>();
        NSubstitute.SubstituteExtensions.When(sink, to => to.Report(NSubstitute.Arg.Any<PdfProgress>())).Do(call => progress.Add((PdfProgress)call[0]));
        var imposer = new PdfImposer();

        _ = imposer.Write(imposer.Analyze(document, sink, Token), Stream.Null, sink, Token);

        progress.Where(at => at.Stage == PdfProgressStage.Analyzing).Should().NotBeEmpty();
        progress[^1].Should().Match<PdfProgress>(at => at.Stage == PdfProgressStage.Writing && at.Completed == 3 && at.Total == 3);
    }

    [Fact]
    public void What_no_imposition_can_be_made_of_is_refused()
    {
        var imposer = new PdfImposer();
        using var document = new PdfReader().Open(Of(1));
        using var empty = new PdfReader().Open(Of(0));
        var plan = imposer.Analyze(document, cancellationToken: Token);

        FluentActions.Invoking(() => imposer.Analyze(null!, cancellationToken: Token)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => imposer.Analyze(empty, cancellationToken: Token)).Should().Throw<ArgumentException>().WithMessage("*no page*");
        FluentActions.Invoking(() => imposer.Write(null!, Stream.Null, cancellationToken: Token)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => imposer.Write(plan, null!, cancellationToken: Token)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => imposer.Write(NSubstitute.Substitute.For<IPdfImpositionPlan>(), Stream.Null, cancellationToken: Token)).Should().Throw<ArgumentException>().WithMessage("*PdfImposer made*");
        FluentActions.Invoking(() => imposer.Analyze(document, cancellationToken: new CancellationToken(canceled: true))).Should().Throw<OperationCanceledException>();
        FluentActions.Invoking(() => imposer.Write(plan, Stream.Null, cancellationToken: new CancellationToken(canceled: true))).Should().Throw<OperationCanceledException>();
        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Create(90));
        FluentActions.Invoking(() => imposer.Write(plan, Stream.Null, cancellationToken: Token)).Should().Throw<ArgumentException>().WithMessage("*edited*");
        document.Dispose();
        FluentActions.Invoking(() => imposer.Write(plan, Stream.Null, cancellationToken: Token)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => imposer.Analyze(document, cancellationToken: Token)).Should().Throw<ObjectDisposedException>();
    }

    [Theory]
    [InlineData(true, 100, 0)]
    [InlineData(true, 0, 199.5)]
    [InlineData(false, 7199.9, 0)]
    [InlineData(false, 0, 14_399.5)]
    public void Margins_that_leave_no_room_are_refused(bool given, double margin, double spacing)
    {
        using var document = new PdfReader().Open(Of(1));
        var imposer = new PdfImposer(options =>
        {
            _ = options.KeepMargins(margin).SpaceCells(spacing);
            _ = given ? options.OnSheets(new(200, 300)) : options;
        });

        FluentActions.Invoking(() => imposer.Analyze(document, cancellationToken: Token)).Should().Throw<ArgumentException>().WithMessage("*less than a point*");
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Of([""], trailer: "/Encrypt << /Filter /Standard >>"));

        FluentActions.Invoking(() => new PdfImposer().Analyze(document, cancellationToken: Token)).Should().Throw<PdfEncryptedException>();
    }


}
