using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's split by separator: where the parts start and what becomes of the separators, and which pages are blank by their
/// content (<see cref="BlankPages"/>), a page in doubt never being one.
/// </summary>
public class SplitBySeparatorTests
{
    // One letter for each page: x has content, - is blank.
    [Theory]
    [InlineData("xx-x-xxx", "1,2|4|6,7,8", "1,2|3,4|5,6,7,8", 2, 3)]
    [InlineData("x--x", "1|4", "1|2,3,4", 2, 2)]
    [InlineData("-x-x-", "2|4", "1,2|3,4,5", 3, 1)]
    [InlineData("--x-", "3", "1,2,3,4", 3, 1)]
    [InlineData("xxx", "1,2,3", "1,2,3", 0, 0)]
    [InlineData("---", "1,2,3", "1,2,3", 0, 0)]
    [InlineData("-", "1", "1", 0, 0)]
    [InlineData("x", "1", "1", 0, 0)]
    public void A_part_starts_after_each_run_of_separators(string pages, string dropped, string kept, int left, int first)
    {
        using var document = Pages([.. pages.Select(page => page == 'x' ? "0 0 1 1 re f" : "q Q")]);
        var one = !dropped.Contains('|', StringComparison.Ordinal) && pages.Length > 1;

        var plan = new PdfSplitter(options => options.SplitBySeparator()).Analyze(document);
        var whole = new PdfSplitter(options => options.SplitBySeparator().KeepSeparators()).Analyze(document);

        Parts(plan).Should().Be(dropped);
        Parts(whole).Should().Be(kept);
        plan.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SplitPagesLeftOut).Select(entry => (entry.Message, (int)entry.PageIndex!.Value + 1))
            .Should().Equal(left == 0 ? [] : [($"{left} separators are in no part, page {first} the first.", first)]);
        whole.Report.Contains(PdfOperationCode.SplitPagesLeftOut).Should().BeFalse();
        plan.Report.Count(PdfOperationCode.SplitBoundaryMissing).Should().Be(one ? 1 : 0);
        whole.Report.Count(PdfOperationCode.SplitBoundaryMissing).Should().Be(one ? 1 : 0);
    }

    [Fact]
    public void The_scan_batch_is_split_at_its_blank_pages()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("documents/scan/qpdf-scan-batch-blank-separators.pdf"));

        Parts(new PdfSplitter(options => options.SplitBySeparator()).Analyze(document)).Should().Be("1,2,3,4|6|8");
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("q 1 0 0 1 0 0 cm 2 w 0 J 0 j 4 M [1 2] 0 d /Perceptual ri 1 i /G gs Q", true)]
    [InlineData("0 0 m 1 1 l 1 1 1 1 1 1 c 1 1 1 1 v 1 1 1 1 y h 0 0 1 1 re W n 0 0 1 1 re W* n", true)]
    [InlineData("BT /F 1 Tf 0 Tc 0 Tw 1 Tz 1 TL 0 Tr 0 Ts 1 1 Td 1 1 TD 1 0 0 1 0 0 Tm T* ET", true)]
    [InlineData("/C CS /C cs 1 SC 1 SCN 1 sc 1 scn 1 G 1 g 1 0 0 RG 1 0 0 rg 0 0 0 1 K 0 0 0 1 k", true)]
    [InlineData("/T MP /T /P DP /T BMC EMC /T << /A true /B false /C null /D (f S Do) /E <00> >> BDC EMC BX EX % f", true)]
    [InlineData("0 0 1 1 re f", false)]
    [InlineData("0 0 1 1 re F", false)]
    [InlineData("0 0 1 1 re f*", false)]
    [InlineData("0 0 1 1 re S", false)]
    [InlineData("0 0 1 1 re s", false)]
    [InlineData("0 0 1 1 re B", false)]
    [InlineData("0 0 1 1 re b*", false)]
    [InlineData("/S sh", false)]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G ID x EI", false)]
    [InlineData("BT ( ) Tj ET", false)]
    [InlineData("BT [( )] TJ ET", false)]
    [InlineData("BT ( ) ' ET", false)]
    [InlineData("BT 1 1 ( ) \" ET", false)]
    [InlineData("BX unknown EX", false)]
    [InlineData("q W*n Q", false)]
    [InlineData("q { Q", false)]
    [InlineData("q } Q", false)]
    [InlineData("q ) Q", false)]
    [InlineData("q <00 0 0 1 1 re f", false)] // No end, and what paints is in it.
    [InlineData("(a( ) 0 0 1 1 re f", false)]
    [InlineData("/T (\\) f) DP", true)]
    [InlineData("Do", false)]
    [InlineData("/None Do", false)]
    public void Content_is_blank_only_where_every_operator_is_known_to_paint_nothing(string content, bool blank)
    {
        using var document = Pages(content);

        IsBlank(document).Should().Be(blank);
    }

    [Theory]
    [InlineData("/Contents null", "null", true)]
    [InlineData("/Contents [null 91 0 R]", "null", true)]
    [InlineData("/Contents 90 0 R", "null", false)] // Lost, as what a file cut short names is.
    [InlineData("/Contents 99 0 R", "null", false)]
    [InlineData("/Contents [90 0 R 91 0 R]", "<< /Length 1 >>\nstream\nq\nendstream", true)]
    [InlineData("/Contents 90 0 R", "<< >>", false)]
    [InlineData("/Contents 90 0 R", "<< /Length 1 /Filter /None >>\nstream\nq\nendstream", false)]
    [InlineData("/Contents 90 0 R", "<< /Length 4 /Filter /FlateDecode >>\nstream\nnone\nendstream", false)]
    [InlineData("/Contents 90 0 R", "<< /Length 1 /Filter /DCTDecode >>\nstream\nq\nendstream", false)]
    [InlineData("/Contents 90 0 R", "<< /Length 1 /F (page.txt) >>\nstream\nq\nendstream", false)] // Its content is in another file.
    [InlineData("/Annots null", "null", true)]
    [InlineData("/Annots [null]", "null", true)]
    [InlineData("/Annots 90 0 R", "[]", true)]
    [InlineData("/Annots 90 0 R", "null", false)]
    [InlineData("/Annots 90 0 R", "(none)", false)]
    [InlineData("/Annots [90 0 R]", "null", false)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Popup >>", true)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Popup /AP null >>", true)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Popup /AP << /N 91 0 R >> >>", false)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Link /Border [0 0 0] >>", true)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Link /Border [0 0 0 [1]] >>", true)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Link /Border [0 0 1] >>", false)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Link /Border [0 0] >>", false)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Link /BS << /W 0 >> >>", true)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Link /BS << /W 2 >> /Border [0 0 0] >>", false)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Link >>", false)] // Its border is 1 wide.
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Square /Border [0 0 0] >>", false)]
    [InlineData("/Annots [90 0 R]", "<< /Subtype /Widget /FT /Tx /MK << /BC [0] >> >>", false)]
    [InlineData("/Annots [90 0 R]", "<< >>", false)]
    public void What_a_page_holds_is_blank_where_it_is_read_whole_and_shows_nothing(string entries, string held, bool blank)
    {
        using var document = Build(1, $"/X 1 {entries}", (90, held), (91, "<< /Length 2 >>\nstream\n Q\nendstream"));

        IsBlank(document).Should().Be(blank);
    }

    [Theory]
    [InlineData("q Q", "", true)]
    [InlineData("0 0 1 1 re f", "", false)]
    [InlineData("/B Do", "/Resources << /XObject << /B 92 0 R >> >>", true)]
    [InlineData("/C Do", "/Resources << /XObject << /C 93 0 R >> >>", false)]
    [InlineData("/A Do", "", false)] // Whether what draws it or the page names it is in doubt.
    [InlineData("/A Do", "/Resources << /XObject << /A 91 0 R >> >>", true)] // Draws itself.
    [InlineData("/I Do", "/Resources << /XObject << /I 94 0 R >> >>", false)]
    [InlineData("/N Do", "/Resources << /XObject << /N 99 0 R >> >>", false)]
    public void A_form_drawn_is_blank_as_its_own_content_is(string content, string resources, bool blank)
    {
        using var document = Build(
            1,
            "/Contents 90 0 R /Resources << /XObject << /A 91 0 R /C 93 0 R >> >>",
            (90, "<< /Length 9 >>\nstream\nq /#41 Do\nendstream"),
            (91, Form(content, resources)),
            (92, Form("n", string.Empty)),
            (93, Form("S", string.Empty)),
            (94, "<< /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Length 1 >>\nstream\n \nendstream")); // Which, read as content, says nothing.

        IsBlank(document).Should().Be(blank);
    }

    [Fact]
    public void A_page_the_file_does_not_hold_is_not_blank()
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 9 9] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        document.Pages.Should().HaveCount(2);
        new BlankPages(document, new DocumentReads()).IsBlank(document.Pages[(PdfPageIndex)1], default).Should().BeFalse("what it was is not known");
    }

    [Fact]
    public void Reading_a_page_stops_when_it_is_canceled()
    {
        using var document = Pages("q Q");

        FluentActions.Invoking(() => new BlankPages(document, new DocumentReads()).IsBlank(document.Pages[(PdfPageIndex)0], new OperationMonitor(new CancellationToken(canceled: true))))
            .Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void The_function_given_tells_the_separators_once_for_each_page_in_order()
    {
        using var document = Pages("f", "f", "f");
        var asked = new List<int>();

        var plan = new PdfSplitter(options => options.SplitBySeparator(page =>
        {
            asked.Add(page.Index);
            return page.Index == 1;
        })).Analyze(document);

        asked.Should().Equal(0, 1, 2);
        Parts(plan).Should().Be("1|3");
        plan.Report.Entries.Should().ContainSingle().Which.Message.Should().Be("1 separator is in no part, page 2 the first.");
    }

    [Fact]
    public void What_the_function_throws_reaches_the_caller_and_the_document_stays_usable()
    {
        using var document = Pages("f", "f");
        var thrown = new FormatException();

        FluentActions.Invoking(() => new PdfSplitter(options => options.SplitBySeparator(_ => throw thrown)).Analyze(document))
            .Should().Throw<FormatException>().Which.Should().BeSameAs(thrown);

        new PdfSplitter().Analyze(document).Parts.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void A_function_that_edits_the_document_is_refused(int at, bool removes)
    {
        using var document = Pages("f", "f");

        FluentActions.Invoking(() => new PdfSplitter(options => options.SplitBySeparator(page =>
        {
            if (page.Index == at && removes)
            {
                document.Pages.RemoveAt((PdfPageIndex)1);
            }
            else if (page.Index == at)
            {
                document.Pages.Rotate(page.Index, PdfPageRotation.Clockwise90);
            }

            return false;
        })).Analyze(document)).Should().Throw<InvalidOperationException>().WithMessage("*edited while it was analyzed*");
    }

    [Theory]
    [InlineData(BlankPages.MaxDrawn, true)]
    [InlineData(BlankPages.MaxDrawn + 1, false)]
    public void Content_pages_share_is_read_once_and_draws_so_many_names_at_most(int names, bool blank)
    {
        // Two pages of one content, given twice, which draws one form under many names, each twice.
        var drawn = Enumerable.Range(0, names).Select(name => $"/N{name}").ToList();
        var content = string.Concat(drawn.Select(name => $"{name} Do {name} Do ")) + new string(' ', 6400);
        using var document = Build(
            2,
            $"/Contents [90 0 R 90 0 R] /Resources << /XObject << {string.Concat(drawn.Select(name => $"{name} 91 0 R "))} >> >>",
            (90, $"<< /Length {content.Length} >>\nstream\n{content}\nendstream"),
            (91, Form("n", string.Empty)));
        var reads = new DocumentReads();
        var pages = new BlankPages(document, reads);

        pages.IsBlank(document.Pages[(PdfPageIndex)0], default).Should().Be(blank);
        var once = reads.Entries;
        pages.IsBlank(document.Pages[(PdfPageIndex)1], default).Should().Be(blank);

        once.Should().BeInRange(content.Length / 32, (content.Length / 32) + 60, "what else is counted is the objects read");
        reads.Entries.Should().BeLessThan(once + 60, "the objects are gone over again, and not the content");
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n%%EOF\n")]
    [InlineData("\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0")] // As a download that did not end leaves it.
    public void Content_cut_is_not_blank(string tail)
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 9 9] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 32 >>\nstream\nq 1 0 0 1 0 0 cm Q 0 0 1 1 re f \nendstream")
            .BuildClassic(rootNumber: 1);
        using var cut = new PdfReader().Open((byte[])[.. file.AsSpan(0, file.AsSpan().IndexOf(" cm Q"u8) + 3), .. Encoding.ASCII.GetBytes(tail)]);

        IsBlank(cut).Should().BeFalse();

        // Nor once its page is in a longer document.
        using var longer = Pages(new string(' ', 10_000));
        longer.Pages.Insert((PdfPageIndex)0, cut);
        new BlankPages(longer, new DocumentReads()).IsBlank(longer.Pages[(PdfPageIndex)0], default).Should().BeFalse();
        new BlankPages(longer, new DocumentReads()).IsBlank(longer.Pages[(PdfPageIndex)1], default).Should().BeTrue();
    }

    [Theory]
    [InlineData("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] ", "")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Contents ", "")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Resources << ", "")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Annots 4 0 R >>", "[ >>")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Annots 4 0 R >>", "[ << /Type /Annot /Subtype /Link /Border [0 0 0] /Dest /Lost >> ")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>", "[ ")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Annots 4 0 R >>", "[ ")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>", "<< /Type /Annot /Subtype /Popup ")]
    public void A_page_that_may_have_lost_entries_is_not_blank(string page, string held)
    {
        foreach (var next in (string[])["", "\nendobj\n", "\n9 0 obj\nnull\nendobj\n"])
        {
            // The file stops short, or the object does.
            using var cut = new PdfReader().Open(Encoding.ASCII.GetBytes(
                "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 9 9] >>\nendobj\n" +
                $"3 0 obj\n{page}{(held.Length == 0 ? "" : $"\nendobj\n4 0 obj\n{held}")}{next}"));

            IsBlank(cut).Should().BeFalse(next);

            using var longer = Pages(" ");
            longer.Pages.Insert((PdfPageIndex)0, cut);
            IsBlank(longer).Should().BeFalse(next);
            longer.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
            IsBlank(longer).Should().BeFalse(next);
        }
    }

    [Fact]
    public void A_copy_of_a_list_that_may_have_lost_entries_leaves_the_page_not_blank()
    {
        using var document = Build(1, "/Annots 90 0 R", (90, "[ "));
        var id = new PdfObjectId(90, 0);

        document.SetObject(id, ((PdfArray)document.GetObject(id)).Clone());

        IsBlank(document).Should().BeFalse();
    }

    [Fact]
    public void Blank_pages_put_in_a_shorter_document_are_blank()
    {
        using var longer = Pages("0 0 1 1 re f", new string(' ', 10_000), "0 0 1 1 re f");
        using var shorter = Pages("0 0 1 1 re f");
        shorter.Pages.Insert((PdfPageIndex)1, longer);

        Parts(new PdfSplitter(options => options.SplitBySeparator()).Analyze(shorter)).Should().Be("1,2|4");
    }

    [Theory]
    [InlineData(BlankPages.MaxNameLength, true)]
    [InlineData(BlankPages.MaxNameLength + 1, false)]
    public void A_name_drawn_is_so_long_at_most(int length, bool blank)
    {
        var name = new string('N', length);
        using var document = Build(
            1,
            $"/Contents 90 0 R /Resources << /XObject << /{name} 91 0 R >> >>",
            (90, Form($"/{name} Do", string.Empty)),
            (91, Form("n", string.Empty)));

        IsBlank(document).Should().Be(blank);
    }

    [Theory]
    [InlineData("/Filter 91 0 R /Length 24", "302030203920392072652066", "/ASCIIHexDecode")] // Read as it is, a number.
    [InlineData("/Length 91 0 R", "q Q % endstream\n0 0 9 9 re f", "28")]
    public void Content_a_limit_hides_how_to_read_is_not_blank(string entries, string data, string hidden)
    {
        // The object is cut by a limit before what it holds, which is then not known; nothing is said of the file.
        using var document = Build(
            1,
            "/Contents 90 0 R",
            reader => reader.Limit(limits => limits.CapObjectLength(16 * 1024)),
            (90, $"<< {entries} >>\nstream\n{data}\nendstream"),
            (91, new string(' ', 20_000) + hidden));

        IsBlank(document).Should().BeFalse();
    }

    [Fact]
    public void An_operator_of_any_length_is_read()
    {
        using var document = Pages(new string('q', 10_000_000));

        IsBlank(document).Should().BeFalse();
    }

    [Fact]
    public void Compressed_content_that_ends_early_is_not_blank()
    {
        var whole = Compressed(new string(' ', 100) + string.Join(' ', Enumerable.Range(0, 500)) + " f");
        using var document = Compressed(whole.AsSpan(0, whole.Length / 2), new PdfReader());

        IsBlank(document).Should().BeFalse();
    }

    [Fact]
    public void Content_longer_than_the_reader_decodes_is_not_blank_whether_limits_throw_or_not()
    {
        using var document = Compressed(
            Compressed(new string(' ', 10_000)),
            new PdfReader(reader => reader.ThrowOnLimit().Limit(limits => limits.CapDecodedStreamLength(5_000))));

        IsBlank(document).Should().BeFalse();
    }

    [Fact]
    public void Each_stream_counts_against_what_a_split_reads_however_short()
    {
        var streams = Enumerable.Range(100, 200).ToList();
        using var document = Build(1, $"/Contents [{string.Concat(streams.Select(stream => $"{stream} 0 R "))}]", [.. streams.Select(stream => (stream, "<< /Length 1 >>\nstream\nq\nendstream"))]);
        var reads = new DocumentReads();

        new BlankPages(document, reads).IsBlank(document.Pages[(PdfPageIndex)0], default).Should().BeTrue();

        reads.Entries.Should().Be(290, "a stream weighs half an entry, an item of the array a quarter, and the object read the rest");
    }

    [Fact]
    public void The_annotations_read_count_against_what_a_split_reads()
    {
        var annotations = Enumerable.Range(100, 200).ToList();
        using var document = Build(
            1,
            $"/Annots [{string.Concat(annotations.Select(annotation => $"{annotation} 0 R "))}]",
            reader => reader.Limit(limits => limits.CapSplitCatalogEntries(100)),
            [.. annotations.Select(annotation => (annotation, "<< /Subtype /Popup >>"))]);

        FluentActions.Invoking(() => IsBlank(document)).Should().Throw<PdfLimitExceededException>("going over them alone takes 50");
    }

    [Fact]
    public void Annotations_written_in_the_page_count_each_time_they_are_gone_over()
    {
        using var document = Build(1, $"/Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /Popup >> ", 400))}]");
        var reads = new DocumentReads();
        var pages = new BlankPages(document, reads);

        pages.IsBlank(document.Pages[(PdfPageIndex)0], default).Should().BeTrue();
        var once = reads.Entries;
        pages.IsBlank(document.Pages[(PdfPageIndex)0], default).Should().BeTrue();

        (reads.Entries - once).Should().Be(100, "each is a quarter of an entry");
    }

    [Fact]
    public void The_analysis_stops_when_the_function_cancels_it()
    {
        using var document = Pages("f", "f", "f");
        using var source = new CancellationTokenSource();
        var asked = 0;

        FluentActions.Invoking(() => new PdfSplitter(options => options.SplitBySeparator(_ =>
        {
            asked++;
            source.Cancel();
            return false;
        })).Analyze(document, cancellationToken: source.Token)).Should().Throw<OperationCanceledException>();

        asked.Should().Be(1);
    }

    [Fact]
    public void What_a_split_reads_is_checked_after_each_stream_of_a_page()
    {
        var content = new string(' ', 6400);
        using var document = Build(
            1,
            "/Contents [90 0 R 91 0 R]",
            reader => reader.Limit(limits => limits.CapSplitCatalogEntries(150)),
            (90, $"<< /Length {content.Length} >>\nstream\n{content}\nendstream"),
            (91, $"<< /Length {content.Length} >>\nstream\n{content}\nendstream"));
        var pages = new BlankPages(document, new DocumentReads());

        FluentActions.Invoking(() => pages.IsBlank(document.Pages[(PdfPageIndex)0], default))
            .Should().Throw<PdfLimitExceededException>("the first takes 200");
    }

    [Fact]
    public void The_content_read_counts_against_what_a_split_reads()
    {
        using var document = Compressed(
            Compressed(new string(' ', 100_000)),
            new PdfReader(reader => reader.Limit(limits => limits.CapSplitCatalogEntries(1_000))));

        FluentActions.Invoking(() => new PdfSplitter(options => options.SplitBySeparator()).Analyze(document))
            .Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxSplitCatalogEntries));
    }

    private static bool IsBlank(PdfDocument document) => new BlankPages(document, new DocumentReads()).IsBlank(document.Pages[(PdfPageIndex)0], default);

    private static byte[] Compressed(string content)
    {
        using var compressed = new MemoryStream();

        using (var compressor = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            compressor.Write(Encoding.ASCII.GetBytes(content));
        }

        return compressed.ToArray();
    }

    /// <summary>A document of one page, whose content <paramref name="compressed"/> holds.</summary>
    private static PdfDocument Compressed(ReadOnlySpan<byte> compressed, PdfReader reader)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 9 9] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>");
        builder.Stream(4, "/Filter /FlateDecode", compressed.ToArray());
        return reader.Open(builder.BuildClassic(rootNumber: 1));
    }

    private static string Parts(IPdfSplitPlan plan) =>
        string.Join('|', plan.Parts.Select(part => string.Join(',', part.Pages.Select(page => (int)page + 1))));

    private static string Form(string content, string entries) =>
        $"<< /Subtype /Form /BBox [0 0 9 9] {entries} /Length {content.Length} >>\nstream\n{content}\nendstream";

    /// <summary>A document of a page for each content.</summary>
    private static PdfDocument Pages(params string[] contents)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', contents.Select((_, page) => $"{10 + (2 * page)} 0 R"))}] /Count {contents.Length} /MediaBox [0 0 9 9] >>");

        for (var page = 0; page < contents.Length; page++)
        {
            builder.WithObject(10 + (2 * page), $"<< /Type /Page /Parent 2 0 R /Contents {11 + (2 * page)} 0 R >>");
            builder.Stream(11 + (2 * page), string.Empty, contents[page]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>A document of <paramref name="count"/> pages that hold the same <paramref name="entries"/>.</summary>
    private static PdfDocument Build(int count, string entries, params (int Number, string Body)[] objects) => Build(count, entries, static _ => { }, objects);

    private static PdfDocument Build(int count, string entries, Action<PdfReaderOptionsBuilder> configure, params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(10, count).Select(page => $"{page} 0 R"))}] /Count {count} /MediaBox [0 0 9 9] >>");

        for (var page = 0; page < count; page++)
        {
            builder.WithObject(10 + page, $"<< /Type /Page /Parent 2 0 R {entries} >>");
        }

        foreach (var (number, body) in objects)
        {
            builder.WithObject(number, body);
        }

        return new PdfReader(configure).Open(builder.BuildClassic(rootNumber: 1));
    }
}
