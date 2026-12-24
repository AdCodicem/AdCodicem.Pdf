using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's splitter: the parts each strategy finds, what each part keeps of the document and what its report says it left, and
/// the plan that a write refuses once the document is no longer the one analyzed. <see cref="SplitOutputTests"/> has where
/// the parts go, <see cref="SplitFileNamesTests"/> how they are named.
/// </summary>
public class PdfSplitterTests
{
    /// <summary>Two unlabeled pages, three in lower roman, then decimal, which starts again at the eighth page.</summary>
    private const string Labels = "/PageLabels << /Nums [0 << >> 2 << /S /r >> 5 << /S /D >> 7 << /S /D /St 1 >>] >>";

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void A_label_range_past_the_last_page_starts_no_part(int start)
    {
        using var document = Document(2, $"/PageLabels << /Nums [0 << /S /r >> 1 << /S /D >> {start} << /S /A >>] >>");

        new PdfSplitter(split => split.SplitByLabels()).Analyze(document).Parts.Select(part => part.Pages.Count).Should().Equal(1, 1);
    }

    [Fact]
    public void A_part_s_report_carries_what_its_own_reading_and_its_writing_raised()
    {
        // The second page's content is shorter than its /Length says, and the document is PDF 2.0, written as 1.7.
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Version /2.0 >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>")
            .WithObject(5, "<< /Length 9 >>\nstream\nq Q\nendstream")
            .BuildClassic(rootNumber: 1));
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByPageCount(1), SaveOptions = new PdfSaveOptions { Version = PdfOutputVersion.Pdf17 } });

        var parts = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream())).Parts;

        parts[0].Report.Diagnostics.Should().NotContain(d => d.Diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid);
        parts[1].Report.Diagnostics.Should().ContainSingle(d => d.Diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid);
        parts.Select(part => part.Report.Diagnostics[^1].Diagnostic.Code).Should().AllBeEquivalentTo(PdfDiagnosticCode.WriteVersionRaised, "the writer's follow the document's");
    }

    [Fact]
    public void A_page_the_tree_lists_twice_goes_into_two_parts_and_not_twice_into_one()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(file);

        new PdfSplitter().Analyze(document).Parts.Should().HaveCount(2);
        FluentActions.Invoking(() => new PdfSplitter(split => split.SplitByPageCount(2)).Analyze(document))
            .Should().Throw<ArgumentException>().WithMessage("Part 0 takes page 1, a page object its tree lists twice*").WithParameterName("document");
    }

    [Theory]
    [InlineData(true, "A", "B")]
    [InlineData(false, "A B", "A B")]
    public void Each_part_leaves_behind_the_resources_its_pages_do_not_use(bool prune, string first, string second)
    {
        using var document = Sharing(PdfReaderLimits.Default);
        var splitter = new PdfSplitter(split => _ = prune ? split : split.KeepUnusedResources());

        var parts = Write(splitter, splitter.Analyze(document));

        parts.Select(Fonts).Should().Equal(first, second);
        parts.ForEach(part => part.Dispose());
    }

    [Fact]
    public void The_parts_of_a_split_share_the_bound_on_what_finding_their_resources_takes()
    {
        // The bound lets the first page's content be read, not the second's.
        using var document = Sharing(new PdfReaderLimits { MaxContentCheckLength = 60_000 });
        var splitter = new PdfSplitter();
        var streams = new List<MemoryStream>();

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => Keep(streams)));

        var parts = Open(streams);
        parts.Select(Fonts).Should().Equal("A", "A B");
        result.Parts.Select(part => part.Report.Count(PdfOperationCode.ResourcesKept)).Should().Equal(0, 1);
        document.Diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck).Should().Be(1);
        parts.ForEach(part => part.Dispose());
    }

    [Fact]
    public void A_bound_one_part_spent_is_reported_once_and_stops_the_search_of_the_parts_after_it()
    {
        using var document = Sharing(new PdfReaderLimits { MaxContentCheckLength = 1_000 });
        var splitter = new PdfSplitter();
        var streams = new List<MemoryStream>();

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => Keep(streams)));

        result.Parts.Select(part => part.Report.Count(PdfOperationCode.ResourcesKept)).Should().Equal(1, 1);
        document.Diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck).Should().Be(1);
    }

    /// <summary>Two pages that share one list of two fonts, each using its own.</summary>
    private static PdfDocument Sharing(PdfReaderLimits limits)
    {
        const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Resources 7 0 R /Contents ";
        const string Font = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>";
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>")
            .WithObject(3, Page + "5 0 R >>")
            .WithObject(4, Page + "6 0 R >>")
            .Stream(5, string.Empty, "/A 1 Tf" + new string(' ', 40_000))
            .Stream(6, string.Empty, "/B 1 Tf" + new string(' ', 40_000))
            .WithObject(7, "<< /Font << /A 8 0 R /B 9 0 R >> >>")
            .WithObject(8, Font)
            .WithObject(9, Font);
        return new PdfReader(new PdfReaderOptions { Limits = limits }).Open(builder.BuildClassic(rootNumber: 1));
    }

    private static string Fonts(PdfDocument part) =>
        string.Join(' ', part.Pages[(PdfPageIndex)0].Resources!.GetDictionary(PdfName.Font)!.Select(entry => entry.Key.Value));

    [Fact]
    public void Each_page_is_a_part_by_default()
    {
        using var document = Document(3);

        var plan = new PdfSplitter().Analyze(document);

        plan.Parts.Select(part => (part.Index, part.Title, Pages(part), part.FileName)).Should().Equal(
            (0, "Page 1", "1", "1-Page 1.pdf"), (1, "Page 2", "2", "2-Page 2.pdf"), (2, "Page 3", "3", "3-Page 3.pdf"));
        plan.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(1, 1, "1")]
    [InlineData(5, 2, "1,2|3,4|5")]
    [InlineData(4, 2, "1,2|3,4")]
    [InlineData(3, 3, "1,2,3")]
    [InlineData(3, int.MaxValue, "1,2,3")]
    public void A_part_starts_every_so_many_pages(int pages, int perPart, string expected)
    {
        using var document = Document(pages);

        Parts(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByPageCount(perPart) }, document).Should().Be(expected);
    }

    [Fact]
    public void A_part_is_made_of_each_range_in_its_order_and_the_pages_left_out_are_told()
    {
        using var document = Document(6);
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByRanges(PdfPageSelection.Parse("3,1-2"), [^1], PdfPageSelection.Parse("2")) });

        var plan = splitter.Analyze(document);

        plan.Parts.Select(Pages).Should().Equal("3,1,2", "6", "2");
        plan.Parts.Select(part => part.Title).Should().Equal("Pages 3,1-2", "Page 6", "Page 2");
        plan.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.SplitPagesLeftOut && entry.PageIndex == (PdfPageIndex)3 && entry.Message == "2 pages of the document are in no part, page 4 the first.");
        Marks(Write(splitter, plan)[0]).Should().Equal("p3", "p1", "p2");
    }

    [Fact]
    public void A_long_label_is_cut_at_a_character_s_end_in_a_title()
    {
        var prefix = "FEFF" + string.Concat(Enumerable.Repeat("0061", 99)) + "D83DDE000062";
        using var document = Document(2, $"/PageLabels << /Nums [0 << /P <{prefix}> >> 1 << /P (B) >>] >>");

        new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByLabels() }).Analyze(document).Parts[0].Title.Should().Be("Page " + new string('a', 99));
    }

    [Fact]
    public void One_page_left_out_is_told_as_one()
    {
        using var document = Document(2);

        new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByRanges([0]) }).Analyze(document)
            .Report.Entries.Should().ContainSingle().Which.Message.Should().Be("1 page of the document is in no part, page 2 the first.");
    }

    [Fact]
    public void A_part_starts_where_the_labels_change_style_or_prefix_and_not_where_they_only_number_again()
    {
        using var document = Document(9, Labels);
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByLabels(), FileNames = "{label}" });

        var plan = splitter.Analyze(document);

        plan.Parts.Select(Pages).Should().Equal("1,2", "3,4,5", "6,7,8,9");
        plan.Parts.Select(part => part.Title).Should().Equal(["Pages 1-2", "Pages i-iii", "Pages 1-2"], "a page without a label is named by its number");
        plan.Parts.Select(part => part.FileName).Should().Equal("1.pdf", "i.pdf", "1-2.pdf");
        plan.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SplitFileNameChanged).Which.Part.Should().Be(2);
        var written = Write(splitter, plan);
        PageLabelTests.Labels(written[1].Pages.Labels, 3).Should().Equal("i", "ii", "iii");
        PageLabelTests.Labels(written[2].Pages.Labels, 4).Should().Equal("1", "2", "1", "2");
    }

    [Theory]
    [InlineData("/PageLabels << /Nums [0 << /S /D /P (A-) >> 1 << /S /D /P (B-) >> 2 << /S /D /P (B-) /St 9 >>] >>", "1|2,3", 0)]
    [InlineData("/PageLabels << /Nums [1 << /S /D >> 40 << /S /r >>] >>", "1|2,3", 0)]
    [InlineData("/PageLabels << /Nums [0 << /S /D >> 1 << /S /D >>] >>", "1,2,3", 1)]
    [InlineData("", "1,2,3", 1)]
    public void Labels_that_never_change_make_one_part_and_say_so(string labels, string expected, int missing)
    {
        using var document = Document(3, labels);
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByLabels() });

        var plan = splitter.Analyze(document);

        string.Join('|', plan.Parts.Select(Pages)).Should().Be(expected);
        plan.Report.Count(PdfOperationCode.SplitBoundaryMissing).Should().Be(missing);
    }

    [Fact]
    public void A_document_of_one_page_has_no_boundary_to_miss()
    {
        using var document = Document(1);

        new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByLabels() }).Analyze(document).Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_title_lists_the_first_runs_of_many_and_cuts_a_long_label()
    {
        using var document = Document(20, $"/PageLabels << /Nums [0 << /P ({new string('x', 300)}) >>] >>");

        new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByRanges(PdfPageSelection.Parse("1-z:odd"), PdfPageSelection.Parse("1,3,5,7,9,11,13,15-16")) }).Analyze(document)
            .Parts.Select(part => part.Title).Should().Equal("Pages 1,3,5,7,9,11,13,15,…", "Pages 1,3,5,7,9,11,13,15-16");
        new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByLabels() }).Analyze(document)
            .Parts.Should().ContainSingle().Which.Title.Should().Be($"Pages {new string('x', 100)}-{new string('x', 100)}");
    }

    [Theory]
    [InlineData(PdfSplitAttachments.FirstPart, 1, 0)]
    [InlineData(PdfSplitAttachments.EveryPart, 1, 1)]
    [InlineData(PdfSplitAttachments.None, 0, 0)]
    public void The_files_attached_to_the_document_go_where_the_options_say_and_the_other_parts_tell(PdfSplitAttachments attachments, int first, int second)
    {
        const string files = "/Names << /EmbeddedFiles << /Names [(a.xml) 90 0 R] >> >> /AF [90 0 R]";
        using var document = Document(2, files, (90, "<< /Type /Filespec /F (a.xml) /UF (a.xml) /AFRelationship /Data /EF << /F 91 0 R >> >>"), (91, "<< /Length 4 >>\nstream\n<a/>\nendstream"));
        var splitter = new PdfSplitter(new PdfSplitOptions { Attachments = attachments });
        var streams = new List<MemoryStream>();

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => Keep(streams)));

        var written = Open(streams);
        written.Select(part => part.Attachments.Count).Should().Equal(first, second);
        written.Select(part => part.Catalog!.Get(PdfName.Get("AF")) is null).Should().Equal(first == 0, second == 0);
        result.Parts.Select(part => part.Report.Count(PdfOperationCode.SplitAttachmentsLeftOut)).Should().Equal(1 - first, 1 - second);
        Encoding.ASCII.GetString(streams[1].ToArray()).Contains("<a/>", StringComparison.Ordinal).Should().Be(second == 1, "no byte of a file left out stays");
    }

    [Fact]
    public void A_file_a_page_holds_goes_with_the_page()
    {
        using var document = Document(2, string.Empty, (12, "/AF [90 0 R]"), (90, "<< /Type /Filespec /F (a.xml) /UF (a.xml) /AFRelationship /Data /EF << /F 91 0 R >> >>"), (91, "<< /Length 4 >>\nstream\n<a/>\nendstream"));
        var splitter = new PdfSplitter(new PdfSplitOptions { Attachments = PdfSplitAttachments.None });

        var written = Write(splitter, splitter.Analyze(document));

        written[0].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Get("AF")).Should().BeNull();
        written[1].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Get("AF")).Should().NotBeNull();
    }

    [Fact]
    public void A_file_of_an_annotation_the_catalog_associates_stays_associated_where_its_page_goes()
    {
        const string catalog = "/Names << /EmbeddedFiles << /Names [(b.xml) 93 0 R] >> >> /AF [90 0 R 93 0 R]";
        using var document = Document(
            2,
            catalog,
            (12, "/Annots [92 0 R]"),
            (90, "<< /Type /Filespec /F (a.xml) /UF (a.xml) /AFRelationship /Data /EF << /F 91 0 R >> >>"),
            (91, "<< /Length 4 >>\nstream\n<a/>\nendstream"),
            (92, "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 1 1] /FS 90 0 R >>"),
            (93, "<< /Type /Filespec /F (b.xml) /UF (b.xml) /AFRelationship /Data /EF << /F 94 0 R >> >>"),
            (94, "<< /Length 4 >>\nstream\n<b/>\nendstream"));
        var splitter = new PdfSplitter(new PdfSplitOptions { Attachments = PdfSplitAttachments.None });

        var written = Write(splitter, splitter.Analyze(document));

        written[0].Catalog!.Get(PdfName.Get("AF")).Should().BeNull();
        var kept = ((PdfArray)written[1].Catalog!.Get(PdfName.Get("AF"))!).Should().ContainSingle().Which.Resolve();
        ((PdfDictionary)((PdfArray)written[1].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!).Resolved(0)).Get(PdfName.Get("FS")).Should().BeSameAs(kept);
        written[1].Catalog!.Get(PdfName.Names).Should().BeNull();
    }

    [Theory]
    [InlineData("F", PdfSplitAttachments.FirstPart, false, true)]
    [InlineData("F", PdfSplitAttachments.EveryPart, false, false)]
    [InlineData("F", PdfSplitAttachments.None, true, true)]
    [InlineData("E", PdfSplitAttachments.None, false, false)]
    public void A_part_without_the_files_a_pdf_a_4f_claim_asks_for_loses_the_claim_and_says_so(string level, PdfSplitAttachments attachments, bool first, bool second)
    {
        var packet = $"""<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="4" pdfaid:rev="2020" pdfaid:conformance="{level}"/></rdf:RDF></x:xmpmeta>""";
        using var document = Document(
            2,
            "/Version /2.0 /Metadata 92 0 R /Names << /EmbeddedFiles << /Names [(a.xml) 90 0 R] >> >> /AF [90 0 R]",
            (90, "<< /Type /Filespec /F (a.xml) /UF (a.xml) /AFRelationship /Data /EF << /F 91 0 R >> >>"),
            (91, "<< /Length 4 >>\nstream\n<a/>\nendstream"),
            (92, $"<< /Type /Metadata /Subtype /XML /Length {packet.Length} >>\nstream\n{packet}\nendstream"));
        var splitter = new PdfSplitter(new PdfSplitOptions { Attachments = attachments });
        var streams = new List<MemoryStream>();

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => Keep(streams)));

        result.Parts.Select(part => part.Report.Contains(PdfOperationCode.ConformanceClaimRemoved)).Should().Equal(first, second);
        Open(streams).Select(part => Encoding.UTF8.GetString(((PdfStream)part.Catalog!.Get(PdfName.Metadata)!).Decode().Span).Contains("pdfaid:part", StringComparison.Ordinal)).Should().Equal(!first, !second);
    }

    [Fact]
    public void Each_part_keeps_the_fields_of_its_pages()
    {
        using var document = Document(
            2,
            "/AcroForm << /Fields [90 0 R 91 0 R] /CO [90 0 R 91 0 R] >>",
            (10, "/Annots [90 0 R]"),
            (12, "/Annots [91 0 R]"),
            (90, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (first) /V (1) /Rect [0 0 1 1] /P 10 0 R >>"),
            (91, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (second) /V (2) /Rect [0 0 1 1] /P 12 0 R >>"));
        var splitter = new PdfSplitter();

        var written = Write(splitter, splitter.Analyze(document));

        written.Select(Fields).Should().Equal("first", "second");

        static string Fields(PdfDocument part) => string.Join(',', ((PdfArray)part.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.Get(PdfName.Get("Fields"))!)
            .Select(field => ((PdfDictionary)field.Resolve()).Get(PdfName.Get("T"))!.ToString()!.Trim('"')));
    }

    [Fact]
    public void A_part_s_report_lists_the_first_bookmarks_it_leaves_and_counts_the_others()
    {
        const int items = 40;
        var bodies = Enumerable.Range(0, items).Select(item => (91 + item,
            $"<< /Title (Item {item}) /Parent 90 0 R /Dest [{10 + (2 * (item % 2))} 0 R /Fit]"
            + (item > 0 ? $" /Prev {90 + item} 0 R" : string.Empty) + (item < items - 1 ? $" /Next {92 + item} 0 R" : string.Empty) + " >>"));
        using var document = Document(2, "/Outlines 90 0 R", [(90, $"<< /Type /Outlines /First 91 0 R /Last {90 + items} 0 R /Count {items} >>"), .. bodies]);
        var splitter = new PdfSplitter();

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream()));

        foreach (var part in result.Parts)
        {
            var dropped = part.Report.Entries.Where(entry => entry.Code == PdfOperationCode.OutlineItemDropped).ToList();
            dropped.Should().HaveCount(11);
            dropped[^1].Message.Should().Be("10 more, as the 10 entries of this code before.");
        }
    }

    [Fact]
    public async Task The_same_document_gives_the_same_parts_whether_written_together_or_alone_and_synchronously_or_not()
    {
        using var document = Document(7, Labels);
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByPageCount(3) });
        var plan = splitter.Analyze(document);
        List<MemoryStream> first = [], second = [], later = [];

        var result = splitter.Write(plan, PdfSplitOutput.To(_ => Keep(first)));
        _ = splitter.Write(plan, PdfSplitOutput.To(_ => Keep(second)));
        var asynchronous = await splitter.WriteAsync(plan, PdfSplitOutput.To(_ => Keep(later)), cancellationToken: TestContext.Current.CancellationToken);

        first.Should().HaveCount(3);

        for (var part = 0; part < 3; part++)
        {
            var bytes = first[part].ToArray();
            second[part].ToArray().Should().Equal(bytes);
            later[part].ToArray().Should().Equal(bytes);
            result.Parts[part].BytesWritten.Should().Be(bytes.Length);
            asynchronous.Parts[part].Part.Should().BeSameAs(plan.Parts[part]);

            var extracted = new MemoryStream();
            _ = document.Pages.Extract(extracted, [.. plan.Parts[part].Pages]);
            bytes.Should().Equal(extracted.ToArray(), "a part is what Extract writes of its pages");
        }
    }

    [Fact]
    public void Progress_goes_over_the_pages_of_every_part()
    {
        using var document = Document(5);
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByPageCount(2) });
        var seen = new List<PdfProgress>();
        var progress = new Recorder(seen);

        var plan = splitter.Analyze(document, progress);
        seen.Should().OnlyContain(step => step.Stage == PdfProgressStage.Analyzing);
        seen[^1].Completed.Should().Be(5);
        seen.Clear();
        _ = splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream()), progress);

        var writing = seen.Where(step => step.Stage == PdfProgressStage.Writing).ToList();
        writing.Should().OnlyContain(step => step.Total == 5);
        writing.Select(step => step.Completed).Should().BeInAscendingOrder();
        writing[^1].Completed.Should().Be(5);
    }

    [Fact]
    public void A_plan_is_refused_once_its_document_changed_or_closed_and_another_s_plan_always()
    {
        var document = Document(2);
        var splitter = new PdfSplitter();
        var plan = splitter.Analyze(document);
        var output = PdfSplitOutput.To(_ => throw new InvalidOperationException("Nothing is to be opened."));

        FluentActions.Invoking(() => splitter.Write(NSubstitute.Substitute.For<IPdfSplitPlan>(), output)).Should().Throw<ArgumentException>().WithParameterName("plan");
        FluentActions.Invoking(() => splitter.Write(null!, output)).Should().Throw<ArgumentNullException>().WithParameterName("plan");
        FluentActions.Invoking(() => splitter.Write(plan, null!)).Should().Throw<ArgumentNullException>().WithParameterName("output");

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
        FluentActions.Invoking(() => splitter.Write(plan, output)).Should().Throw<ArgumentException>().WithMessage("The document was edited since it was analyzed. Analyze it again.*");
        FluentActions.Invoking(() => (object)splitter.WriteAsync(plan, output).AsTask()).Should().Throw<ArgumentException>("the call refuses, not its task");

        document.Dispose();
        FluentActions.Invoking(() => splitter.Write(plan, output)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => splitter.Analyze(document)).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_document_edited_between_two_parts_stops_the_split()
    {
        using var document = Document(2);
        var splitter = new PdfSplitter();
        var opened = 0;

        FluentActions.Invoking(() => splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(part =>
        {
            if (++opened == 2)
            {
                document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
            }

            return new MemoryStream();
        }))).Should().Throw<ArgumentException>().WithMessage("The document was edited since it was analyzed.*");
        opened.Should().Be(2);
    }

    [Fact]
    public void What_cannot_be_split_is_refused_by_the_analysis()
    {
        using var empty = Document(0);
        using var document = Document(2);
        var splitter = new PdfSplitter();

        FluentActions.Invoking(() => splitter.Analyze(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => splitter.Analyze(NSubstitute.Substitute.For<IPdfDocument>())).Should().Throw<ArgumentException>().WithParameterName("document");
        FluentActions.Invoking(() => splitter.Analyze(empty)).Should().Throw<ArgumentException>().WithMessage("The document has no page*");
        FluentActions.Invoking(() => new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByRanges([0], [4]) }).Analyze(document))
            .Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByRanges(PdfPageSelection.Parse("1,1")) }).Analyze(document))
            .Should().Throw<ArgumentException>("a part holds a page once");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        FluentActions.Invoking(() => splitter.Analyze(document, cancellationToken: canceled.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        var file = Corpus.PathsWhere(entry => entry.Expect.Encrypted).First(path => File.Exists(Corpus.PathOf(path)));
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

        FluentActions.Invoking(() => new PdfSplitter().Analyze(document)).Should().Throw<PdfEncryptedException>().WithMessage("The document is encrypted*");
    }

    [Fact]
    public void A_certified_document_is_refused_unless_the_options_insist()
    {
        var file = CorpusAssemblyTests.Certified.First().Data;
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));
        PdfSplitOptions[] insisting =
        [
            new() { CertifiedParts = PdfCertifiedPartPolicy.Insist },
            new() { SaveOptions = new PdfSaveOptions { AllowInvalidatingSignatures = true } },
        ];

        FluentActions.Invoking(() => new PdfSplitter().Analyze(document)).Should().Throw<PdfSignatureInvalidationException>();

        foreach (var options in insisting)
        {
            var splitter = new PdfSplitter(options);
            var plan = splitter.Analyze(document);
            splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream())).Parts[0].Report.Count(PdfOperationCode.CertificationVoided).Should().Be(1);
            FluentActions.Invoking(() => new PdfSplitter().Write(plan, PdfSplitOutput.To(_ => new MemoryStream())))
                .Should().Throw<PdfSignatureInvalidationException>("the policy of the splitter that writes holds");
        }
    }

    [Fact]
    public void A_signed_document_s_original_goes_with_the_parts_that_lose_a_signature()
    {
        const string file = "vendor/pyhanko/acrobat-reader-signed-twice.pdf";
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        var signedPages = document.Pages.Select((page, index) => (page, index)).Where(entry => entry.page.Dictionary.Get(PdfName.Annots) is PdfArray annotations
            && annotations.Any(annotation => (annotation.Resolve() as PdfDictionary)?.GetName(PdfName.Get("FT"))?.Value == "Sig")).Select(entry => entry.index).ToHashSet();
        var splitter = new PdfSplitter(new PdfSplitOptions { SignedParts = PdfSignedPartPolicy.AttachOriginal });
        var original = File.ReadAllBytes(Corpus.PathOf(file));

        var written = Write(splitter, splitter.Analyze(document));

        signedPages.Should().NotBeEmpty();

        for (var part = 0; part < written.Count; part++)
        {
            var carried = written[part].Attachments.Any(attachment => Bytes(attachment).AsSpan().SequenceEqual(original));
            carried.Should().Be(signedPages.Contains(part), $"part {part}");
        }

        FluentActions.Invoking(() => new PdfSplitter(new PdfSplitOptions { SignedParts = PdfSignedPartPolicy.Refuse }).Analyze(document))
            .Should().Throw<PdfSignatureInvalidationException>();
    }

    [Fact]
    public void Options_refuse_what_no_part_could_be_written_with()
    {
        FluentActions.Invoking(() => new PdfSplitOptions { Strategy = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Strategy");
        FluentActions.Invoking(() => new PdfSplitOptions { PageLabels = null! }).Should().Throw<ArgumentNullException>().WithParameterName("PageLabels");
        FluentActions.Invoking(() => new PdfSplitOptions { Attachments = (PdfSplitAttachments)9 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Attachments");
        FluentActions.Invoking(() => new PdfSplitOptions { Structure = (PdfStructurePolicy)99 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Structure");
        FluentActions.Invoking(() => new PdfSplitOptions { SignedParts = (PdfSignedPartPolicy)99 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("SignedParts");
        FluentActions.Invoking(() => new PdfSplitOptions { CertifiedParts = (PdfCertifiedPartPolicy)99 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("CertifiedParts");
        FluentActions.Invoking(() => new PdfSplitOptions { SaveOptions = null! }).Should().Throw<ArgumentNullException>().WithParameterName("SaveOptions");
        FluentActions.Invoking(() => new PdfSplitOptions { SaveOptions = new PdfSaveOptions { Mode = PdfSaveMode.Incremental } }).Should().Throw<ArgumentException>().WithParameterName("SaveOptions");
        FluentActions.Invoking(() => new PdfSplitOptions { SaveOptions = new PdfSaveOptions { DocumentId = new PdfDocumentId([1], [2]) } }).Should().Throw<ArgumentException>().WithParameterName("SaveOptions").WithMessage("*DocumentId is given*");
        FluentActions.Invoking(() => PdfSplitStrategy.ByPageCount(0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("pagesPerPart");
        FluentActions.Invoking(() => PdfSplitStrategy.ByRanges()).Should().Throw<ArgumentException>().WithParameterName("selections");
        FluentActions.Invoking(() => PdfSplitStrategy.ByRanges([0], null!)).Should().Throw<ArgumentNullException>().WithParameterName("selections");
        PdfSplitOptions.Default.Strategy.Should().Be(PdfSplitStrategy.ByPageCount(1));
        PdfSplitStrategy.ByRanges([0, 1]).Should().Be(PdfSplitStrategy.ByRanges([0, 1])).And.NotBe(PdfSplitStrategy.ByRanges([0], [1]));
        PdfSplitStrategy.ByRanges([0, 1]).GetHashCode().Should().Be(PdfSplitStrategy.ByRanges([0, 1]).GetHashCode());
    }

    /// <summary>
    /// A document of <paramref name="count"/> pages, page n's content <c>pn</c>, its catalog with <paramref name="catalog"/>
    /// and the objects given, from 90 on: page n, from 0, is object 10 + 2n, for up to 40 pages, and a body given under its
    /// number is what its dictionary holds besides.
    /// </summary>
    internal static PdfDocument Document(int count, string catalog = "", params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder();

        for (var page = 0; page < count; page++)
        {
            _ = kids.Append(CultureInfo.InvariantCulture, $"{10 + (2 * page)} 0 R ");
            var number = 10 + (2 * page);
            var entries = Array.Find(objects, entry => entry.Number == number).Body;
            builder.WithObject(number, $"<< /Type /Page /Parent 2 0 R /Contents {number + 1} 0 R {entries} >>");
            builder.Stream(11 + (2 * page), string.Empty, $"p{page + 1}");
        }

        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {count} /MediaBox [0 0 10 10] >>");

        foreach (var (number, body) in objects.Where(entry => entry.Number >= 90))
        {
            builder.WithObject(number, body);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    [Fact]
    public void The_reports_of_the_parts_list_so_many_faults_of_the_catalog_in_all_and_count_the_others()
    {
        const int Keys = 30_000;
        using var document = Document(5, $"/Perms << {string.Concat(Enumerable.Range(0, Keys).Select(key => $"/K{key} 1 "))} >>");
        var splitter = new PdfSplitter();

        var parts = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream())).Parts;

        parts.Select(part => part.Report.Entries.Count(entry => entry.Code == PdfOperationCode.CatalogEntryDropped))
            .Should().Equal(Keys, Keys, Keys, 10_001, 1);
        parts[3].Report.Entries[^1].Message.Should().Be("20000 more, as the 10000 entries of this code before.");
        parts[4].Report.Entries[^1].Message.Should().Be("30000 entries of this code, not listed: the reports of the parts before list 100000 of its kind already.");
    }

    [Fact]
    public void The_bookmarks_each_part_leaves_out_share_the_room_of_the_reports()
    {
        const int Pages = 11_000;
        using var document = Document(Pages, "/Outlines 90000 0 R /Perms << /K 1 >>", [
            (90_000, "<< /First 90001 0 R >>"),
            .. Enumerable.Range(1, 20).Select(item => (90_000 + item, $"<< /Title (t) /Dest [10 0 R /Fit] {(item < 20 ? $"/Next {90_001 + item} 0 R" : "")} >>"))]);
        var splitter = new PdfSplitter();

        var parts = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream())).Parts;

        parts.Sum(part => part.Report.Entries.Count(entry => entry.Code != PdfOperationCode.CatalogEntryDropped && !entry.Message.Contains("of this code", StringComparison.Ordinal))).Should().Be(100_000);
        parts[^1].Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutlineItemDropped)
            .Which.Message.Should().Be("20 entries of this code, not listed: the reports of the parts before list 100000 of its kind already.");
        parts[^1].Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.CatalogEntryDropped, "what a part loses of its own is listed all the same")
            .Which.Message.Should().NotContain("of this code");
    }

    [Fact]
    public void What_an_analysis_needs_of_the_catalog_is_read_once_whatever_the_parts()
    {
        const int Extensions = 200;
        using var source = Document(20, $"/Extensions << {string.Concat(Enumerable.Range(0, Extensions).Select(key => $"/K{key} {90 + key} 0 R "))} >>",
            [.. Enumerable.Range(90, Extensions).Select(number => (number, "<< /BaseVersion /1.7 /ExtensionLevel 1 >>"))]);
        var file = new MemoryStream();
        _ = source.Save(file);
        using var document = new PdfReader(reader => reader.Limit(limits => limits.CapSplitCatalogEntries(5 * Extensions))).Open(file.ToArray());

        new PdfSplitter().Analyze(document).Parts.Should().HaveCount(20, "each extension read for each of the parts would count past the bound");
    }

    /// <summary>The content of each page.</summary>
    internal static List<string> Marks(PdfDocument document) =>
        [.. document.Pages.Select(page => Encoding.ASCII.GetString(((PdfStream)page.Dictionary.Get(PdfName.Contents)!).GetRawBytes().Span))];

    private static string Parts(PdfSplitOptions options, PdfDocument document) =>
        string.Join('|', new PdfSplitter(options).Analyze(document).Parts.Select(Pages));

    private static string Pages(PdfSplitPart part) => string.Join(',', part.Pages.Select(page => (int)page + 1));

    private static List<PdfDocument> Write(PdfSplitter splitter, IPdfSplitPlan plan)
    {
        var streams = new List<MemoryStream>();
        _ = splitter.Write(plan, PdfSplitOutput.To(_ => Keep(streams)));
        return Open(streams);
    }

    private static MemoryStream Keep(List<MemoryStream> streams)
    {
        streams.Add(new MemoryStream());
        return streams[^1];
    }

    private static List<PdfDocument> Open(List<MemoryStream> streams) => [.. streams.Select(stream => new PdfReader().Open(stream.ToArray()))];

    private static byte[] Bytes(PdfAttachment attachment)
    {
        using var stream = attachment.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class Recorder(List<PdfProgress> seen) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => seen.Add(value);
    }
}
