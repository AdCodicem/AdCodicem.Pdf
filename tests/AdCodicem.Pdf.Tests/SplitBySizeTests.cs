using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's split by size: no part written is longer than the bound but a page that is alone, every page is once and in order, and
/// finding the parts takes a bounded number of measures (<see cref="SplitPacker"/>).
/// </summary>
public class SplitBySizeTests
{
    private const string Journal = "documents/stress/reportlab-journal-1000-pages.pdf";

    [Theory]
    [InlineData(Journal, 128 * 1024)]
    [InlineData(Journal, 256 * 1024)]
    [InlineData(Journal, 20_000)]
    [InlineData(Journal, 100_000_000)]
    [InlineData("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 200_000)]
    [InlineData("vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf", 400_000)]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", 300_000)]
    [InlineData("vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf", 150_000)]
    public void Every_part_is_under_the_bound_or_a_page_alone_and_told(string file, int most)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        var splitter = new PdfSplitter(options => options.SplitBySize(most).TakeCertifiedParts());

        var plan = splitter.Analyze(document);
        var lengths = Lengths(splitter, plan);

        plan.Parts.SelectMany(part => part.Pages.Select(page => (int)page)).Should().Equal(Enumerable.Range(0, document.Pages.Count));
        var over = plan.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SplitPageOverSize).Select(entry => entry.Part!.Value).ToList();
        lengths.Select((length, part) => (length, part)).Where(entry => entry.length > most).Select(entry => entry.part).Should().Equal(over);
        over.Should().AllSatisfy(part => plan.Parts[part].Pages.Should().ContainSingle());
        splitter.Analyze(document).Parts.Select(part => part.Pages.Count).Should().Equal(plan.Parts.Select(part => part.Pages.Count));
    }

    [Theory]
    [InlineData(458_010, 108_719, true)]
    [InlineData(918_466, 163_079, true)]
    [InlineData(1_300_639, 163_079, true)]
    [InlineData(2_000, 163_079, false)]
    public void A_part_measured_with_the_resources_a_guard_kept_is_written_with_them(int limit, int most, bool within)
    {
        // A page pruned has resources of its own, where those kept are shared: a part pruned further than when it was measured
        // could be longer than the bound.
        var reader = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = limit } });
        using var document = reader.Open(Corpus.PathOf("vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf"));
        var splitter = new PdfSplitter(options => options.SplitBySize(most).TakeCertifiedParts());

        var plan = splitter.Analyze(document);
        var reached = document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck);
        var result = splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream()));

        reached.Should().Be(1);
        document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck).Should().Be(1, "the write has no search left to bound");
        result.Parts.Should().OnlyContain(part => part.BytesWritten <= most);
        result.Parts[^1].Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept)
            .Which.Message.Should().Contain("as much as PdfReaderLimits.MaxContentCheckLength lets it");

        // Each part stops at the page its measure stopped at.
        var stops = ((PdfSplitPlan)plan).PruneUntil.Select(extent => extent!.Pages).ToList();
        stops.Exists(pages => pages is > 0 and < int.MaxValue).Should().Be(within, "the bound is spent within a part, or before the first page");
        result.Parts.Select(part => (int?)part.Report.Entries.SingleOrDefault(entry => entry.Code == PdfOperationCode.ResourcesKept)?.PageIndex ?? int.MaxValue).Should().Equal(stops);
    }

    [Theory]
    [InlineData(300_000, false)] // The title alone, past what the writer holds back, is longer than a part may be: the measure stops there.
    [InlineData(10, true)] // The splitter that analyzes keeps the resources.
    public void A_page_whose_measure_searched_nothing_is_searched_within_a_bound(int title, bool kept)
    {
        // The page's content decodes to 128 MB.
        using var data = new MemoryStream();

        using (var deflate = new ZLibStream(data, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(Enumerable.Repeat((byte)' ', 1 << 20).ToArray());
        }

        var content = Convert.ToHexString(data.ToArray());
        var file = $"""
            %PDF-1.7
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Count 1 /MediaBox [0 0 9 9] /Kids [3 0 R] >>
            endobj
            3 0 obj
            << /Type /Page /Parent 2 0 R /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Courier >> >> >> /Contents [{string.Concat(Enumerable.Repeat("4 0 R ", 128))}] >>
            endobj
            4 0 obj
            << /Filter [/ASCIIHexDecode /FlateDecode] /Length {content.Length} >>
            stream
            {content}
            endstream
            endobj
            5 0 obj
            << /Title ({new string('a', title)}) >>
            endobj
            trailer
            << /Root 1 0 R /Info 5 0 R /Size 6 >>
            %%EOF
            """.ReplaceLineEndings("\n");
        var reader = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 4 << 20 } });
        using var document = reader.Open(Encoding.ASCII.GetBytes(file));
        var splitter = new PdfSplitter(options => options.SplitBySize(100_000));

        var plan = (kept ? new PdfSplitter(options => options.SplitBySize(100_000).KeepUnusedResources()) : splitter).Analyze(document);
        var before = document.Reader.Guard.Decoded;
        var result = splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream()));

        plan.Report.Contains(PdfOperationCode.SplitPageOverSize).Should().Be(!kept);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck);
        result.Parts.Should().ContainSingle().Which.Report.Contains(PdfOperationCode.ResourcesKept).Should().BeTrue();
        (document.Reader.Guard.Decoded - before).Should().BeLessThan(32 << 20, "twice the bound is 8 MB, which is decoded more than once");
    }

    [Theory]
    [InlineData(1_000_000, false, true)]
    [InlineData(1_000_000, true, false)]
    [InlineData(500_000, true, true)]
    public void A_part_measured_is_written_within_twice_the_bound(int limit, bool measured, bool kept)
    {
        // The search takes some 1,470,000 bytes: more than the bound, and less than twice that.
        var reader = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = limit } });
        using var document = (PdfDocument)reader.Open(Corpus.PathOf("vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf"));
        var options = new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };
        var reads = new DocumentReads { PruneUntil = measured ? PruneExtent.Whole : null };

        var written = PageAssemblyWriter.Write(
            [new(document, [.. Enumerable.Range(0, document.Pages.Count)])],
            new MemoryStream(),
            options,
            new OperationMonitor(null, TestContext.Current.CancellationToken),
            AssemblySettings.For(options) with { Reads = reads });

        written.Report.Contains(PdfOperationCode.ResourcesKept).Should().Be(kept);
    }

    [Fact]
    public void What_ends_the_search_of_a_part_ends_no_other()
    {
        // The first page draws a form that does not decode.
        var file = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Count 3 /MediaBox [0 0 9 9] /Kids [3 0 R 4 0 R 5 0 R] >>\nendobj\n");

        for (var page = 0; page < 3; page++)
        {
            _ = file.Append(page + 3).Append(" 0 obj\n<< /Type /Page /Parent 2 0 R /Contents ").Append(page == 0 ? 6 : 7)
                .Append(" 0 R /Resources << /XObject << /X 8 0 R >> /Font << /F 9 0 R >> >> >>\nendobj\n");
        }

        _ = file.Append("6 0 obj\n<< /Length 5 >>\nstream\n/X Do\nendstream\nendobj\n7 0 obj\n<< /Length 1 >>\nstream\nn\nendstream\nendobj\n")
            .Append("8 0 obj\n<< /Type /XObject /Subtype /Form /BBox [0 0 9 9] /Filter /FlateDecode /Length 4 >>\nstream\nnone\nendstream\nendobj\n")
            .Append("9 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>\nendobj\ntrailer\n<< /Root 1 0 R /Size 10 >>\n%%EOF\n");
        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(file.ToString()));
        var splitter = new PdfSplitter(options => options.SplitBySize(1));

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream()));

        result.Parts.Select(part => part.Report.Contains(PdfOperationCode.ResourcesKept)).Should().Equal(true, false, false);
    }

    [Fact]
    public void A_part_measured_without_the_resources_its_pages_do_not_use_is_written_without_them()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf"));
        var pruned = new PdfSplitter(options => options.SplitBySize(100_000).TakeCertifiedParts());
        var kept = new PdfSplitter(options => options.SplitBySize(100_000).TakeCertifiedParts().KeepUnusedResources());

        var fewer = pruned.Analyze(document);
        var more = kept.Analyze(document);
        var result = pruned.Write(fewer, PdfSplitOutput.To(_ => new MemoryStream()));

        fewer.Parts.Should().HaveCountLessThan(more.Parts.Count);
        result.Parts.Should().OnlyContain(part => part.BytesWritten <= 100_000 && !part.Report.Contains(PdfOperationCode.ResourcesKept));
        Lengths(kept, more).Should().OnlyContain(length => length <= 100_000);
    }

    [Theory]
    [InlineData(PdfSplitAttachments.FirstPart)]
    [InlineData(PdfSplitAttachments.EveryPart)]
    [InlineData(PdfSplitAttachments.None)]
    public void The_files_a_part_carries_count_in_its_length(PdfSplitAttachments attachments)
    {
        const int most = 40_000;
        const string files = "/Names << /EmbeddedFiles << /Names [(a.txt) 900 0 R] >> >>";
        using var document = Document(
            200, files, (900, "<< /Type /Filespec /F (a.txt) /UF (a.txt) /EF << /F 901 0 R >> >>"), (901, $"<< /Length 20000 >>\nstream\n{new string('a', 20_000)}\nendstream"));
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.BySize(most), Attachments = attachments });

        var plan = splitter.Analyze(document);

        plan.Parts.Should().HaveCountGreaterThan(1);
        Lengths(splitter, plan).Should().OnlyContain(length => length <= most);

        if (attachments == PdfSplitAttachments.FirstPart)
        {
            plan.Parts[1].Pages.Count.Should().BeGreaterThan(plan.Parts[0].Pages.Count, "the first part alone holds the file");
        }
    }

    [Fact]
    public void A_document_that_cannot_be_read_is_no_part_too_long()
    {
        // The image is read by the measure alone: the estimate goes by its length.
        var bytes = SharedImage(3, 100_000);
        var image = bytes.AsSpan().IndexOf("xxxx"u8) + 50_000;
        var opened = false;
        using var source = new WatchedSource(bytes, (offset, length) =>
        {
            if (opened && offset <= image && offset + length > image)
            {
                throw new IOException("The disk is gone.");
            }
        });
        using var document = new PdfReader().Open(source, ownsSource: false);
        opened = true;

        FluentActions.Invoking(() => new PdfSplitter(options => options.SplitBySize(150_000).KeepUnusedResources()).Analyze(document))
            .Should().Throw<IOException>().WithMessage("The disk is gone.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Looking_at_the_pages_stops_at_once_when_it_is_canceled_or_past_the_limit(bool canceled)
    {
        // A megabyte and more of pages, all looked at before the first part is measured.
        const int pages = 1_000;
        using var cancellation = new CancellationTokenSource();
        var bytes = Pages(pages, 2_000);
        var middle = bytes.Length / 2;
        var (watching, furthest) = (false, 0L);
        using var source = new WatchedSource(bytes, (offset, length) =>
        {
            if (watching)
            {
                furthest = Math.Max(furthest, offset + length);

                if (canceled && offset + length > middle)
                {
                    cancellation.Cancel();
                }
            }
        });
        using var document = new PdfReader(reader => reader.Limit(limits => limits.CapSplitCatalogEntries(canceled ? 1_000_000 : 500))).Open(source, ownsSource: false);

        // Settling the index reads the headers of the whole file, which any split does first: the looking alone is watched.
        document.Reader.SettleIndex();
        _ = document.Pages.Listed();
        watching = true;

        var analyze = FluentActions.Invoking(() => new PdfSplitter(options => options.SplitBySize(100_000_000).DropCrossPartLinks()).Analyze(document, cancellationToken: cancellation.Token));

        if (canceled)
        {
            analyze.Should().Throw<OperationCanceledException>();
        }
        else
        {
            analyze.Should().Throw<PdfLimitExceededException>();
        }

        furthest.Should().BeInRange(1, bytes.Length * 3 / 4);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Links_that_pages_share_count_for_each_page(bool followed)
    {
        // Any page may be a part of its own, whose links are looked up again.
        var links = string.Concat(Enumerable.Repeat("<< /Subtype /Link /Rect [0 0 1 1] /Dest [10 0 R /Fit] >> ", 1_000));
        using var written = Document(100, string.Empty, [(900, $"[{links}]"), .. Enumerable.Range(0, 100).Select(page => (10 + (2 * page), "/Annots 900 0 R"))]);
        using var document = new PdfReader(reader => reader.Limit(limits => limits.CapSplitCatalogEntries(150_000))).Open(written.Source, ownsSource: false);

        var analyze = FluentActions.Invoking(() => new PdfSplitter(options => _ = followed ? options.SplitBySize(100_000_000) : options.SplitBySize(100_000_000).DropCrossPartLinks()).Analyze(document));

        if (followed)
        {
            analyze.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            analyze.Should().NotThrow();
        }
    }

    [Fact]
    public void A_page_listed_again_starts_another_part()
    {
        // Pages 1 and 2, then page 2 again, and page 1 again: no part may hold an object twice.
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 4 0 R 3 0 R] /Count 4 /MediaBox [0 0 9 9] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        builder.WithObject(4, "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        new PdfSplitter(options => options.SplitBySize(1_000_000)).Analyze(document).Parts.Select(part => part.Pages.Count).Should().Equal(2, 2);
    }

    [Fact]
    public void A_bound_below_a_page_makes_a_part_of_each_and_says_so()
    {
        using var document = Document(3);

        var plan = new PdfSplitter(options => options.SplitBySize(1)).Analyze(document);

        plan.Parts.Select(part => part.Title).Should().Equal("Page 1", "Page 2", "Page 3");
        plan.Report.Entries.Select(entry => (entry.Code, entry.Part, (int?)entry.PageIndex)).Should().Equal(
            (PdfOperationCode.SplitPageOverSize, 0, 0), (PdfOperationCode.SplitPageOverSize, 1, 1), (PdfOperationCode.SplitPageOverSize, 2, 2));
    }

    [Fact]
    public void What_pages_of_two_parts_share_counts_in_both()
    {
        // Eight pages that show one image of 30 KB, and nothing else that weighs.
        using var document = new PdfReader().Open(SharedImage(8, 30_000));
        var lengths = new PageLengths(document, static () => { });
        lengths.Start();

        var first = lengths.Add(0);
        var second = lengths.Add(1);
        lengths.Start();

        first.Should().BeGreaterThan(30_000);
        second.Should().BeLessThan(1_000);
        lengths.Add(1).Should().BeGreaterThan(30_000);
        new PdfSplitter(options => options.SplitBySize(35_000)).Analyze(document).Parts.Should().ContainSingle();
    }

    [Fact]
    public void A_part_too_long_gives_back_what_covers_the_excess_and_then_halves()
    {
        // Every measure past the bound by one byte, whatever is measured, until a page is left.
        var measured = new List<int>();

        Pack(64, 1_000_000, (start, end, _, _) =>
        {
            measured.Add(end - start);
            return start > 0 || end == 1 ? 1 : 1_000_001;
        });

        measured[..8].Should().Equal(64, 63, 62, 31, 15, 7, 3, 1);
    }

    [Fact]
    public void A_part_past_twice_the_bound_is_halved_at_once()
    {
        var measured = new List<int>();

        Pack(64, 1_000_000, (start, end, _, stop) =>
        {
            measured.Add(end - start);
            return end - start > 20 ? stop + 1 : 1;
        });

        measured[..3].Should().Equal(64, 32, 16);
    }

    [Fact]
    public void The_second_time_a_part_gives_back_what_the_measures_say_covers_the_excess()
    {
        // The pages take what they are estimated at, over a million bytes they do not say: ten too many.
        using var document = Document(64);
        var lengths = new PageLengths(document, static () => { });
        lengths.Start();
        var page = lengths.Add(0);
        var measured = new List<int>();

        Pack(64, 1_000_000, (start, end, _, _) =>
        {
            measured.Add(end - start);
            return start > 0 ? 1 : 1_000_000 + (page * (end - start - 54));
        });

        measured[..2].Should().Equal(64, 63);
        measured[2].Should().BeInRange(52, 54);
    }

    [Fact]
    public void What_the_estimate_missed_of_a_part_is_taken_off_the_next_one()
    {
        using var document = Document(400);
        var measures = new List<int>();

        // Each part has 5,000 bytes the pages do not say, and each page takes 300, over twice its estimate: fifty pages fit.
        var parts = new SplitPacker(400, 20_000, new PageLengths(document, static () => { }), (start, end, part, _) =>
        {
            measures.Add(part);
            return 5_000 + ((end - start) * 300);
        }).Pack().ToList();

        parts.Should().OnlyContain(part => !part.Over);
        measures.Where(part => part > 0).CountBy(part => part).Should().OnlyContain(part => part.Value <= 2, "the first part tells what to expect of the others");
        parts[..^1].Should().OnlyContain(part => part.End - part.Start >= 40, "a part is not left half empty");
    }

    [Fact]
    public void The_measures_of_a_page_alone_stop_at_the_bound_and_the_others_at_twice_it()
    {
        var stops = new HashSet<(bool Alone, long Stop)>();

        Pack(4, 1_000, (start, end, _, stop) =>
        {
            stops.Add((end - start == 1, stop));
            return stop + 1;
        });
        Pack(2, long.MaxValue, (start, end, _, stop) =>
        {
            stops.Add((end - start == 1, stop));
            return 1;
        });

        stops.Should().BeSubsetOf([(true, 1_000), (false, 2_000), (false, long.MaxValue)]);
    }

    [Fact]
    public void What_a_measure_past_twice_the_bound_says_is_not_compared_with_the_next_one()
    {
        var page = LengthOfAPage();

        // A page takes two and a half times its estimate: a hundred are past twice the bound, and forty fit it.
        FirstPart(100, page * 100, (pages, stop) => Math.Min(pages * page * 5 / 2, stop + 1)).Should().Be(40);
    }

    [Fact]
    public void Pages_that_come_to_the_bound_by_estimate_are_tried_together()
    {
        // The content of each of the first nine pages is a byte shorter.
        var fifty = (LengthOfAPage() * 50) - 9;

        FirstPart(100, fifty, (_, _) => fifty).Should().Be(50);
        FirstPart(100, fifty - 1, (_, _) => fifty - 1).Should().Be(49);
    }

    [Fact]
    public void A_part_far_shorter_than_its_estimate_makes_the_next_one_at_most_twice_the_bound_by_estimate()
    {
        // The first page is estimated at a hundred thousand bytes, and takes what nine pages do.
        using var document = Document(200, string.Empty, (10, $"/X ({new string('x', 100_000)})"));
        var page = LengthOfAPage();
        var tried = new List<int>();

        _ = new SplitPacker(200, page * 10, new PageLengths(document, static () => { }), (start, end, _, _) =>
        {
            tried.Add(end - start);
            return page * 9;
        }).Pack().Take(2).ToList();

        tried.Should().Equal(1, 20);
    }

    [Fact]
    public void Pages_that_seem_to_add_nothing_do_not_make_the_next_part_try_the_rest_of_the_document()
    {
        // The pages tried last added a byte to the part: by that alone, the next part would hold them all.
        using var document = Document(2_000);
        var most = LengthOfAPage() * 100;
        var tried = new List<int>();

        _ = new SplitPacker(2_000, most, new PageLengths(document, static () => { }), (start, end, _, _) =>
        {
            tried.Add(end - start);
            return (most * 9 / 10) - (tried.Count == 1 ? 1 : 0);
        }).Pack().Take(2).ToList();

        tried.Should().HaveCount(3);
        tried[2].Should().BeInRange(500, 1_000);
    }

    [Theory]
    [InlineData("{index}-{title}", PdfObjectStreamMode.Never)]
    [InlineData("{index}-{title}", PdfObjectStreamMode.Generate)]
    [InlineData("été (volume) {title} {label}", PdfObjectStreamMode.Never)]
    [InlineData("é", PdfObjectStreamMode.Generate)] // Parts told apart by a suffix alone.
    [InlineData("a", PdfObjectStreamMode.Never)]
    [InlineData("第{index}部", PdfObjectStreamMode.Never)] // Written in UTF-16, in hexadecimal.
    [InlineData("Отчёт о проверке {index}", PdfObjectStreamMode.Generate)]
    public void The_names_of_the_other_parts_files_count_in_the_length_of_the_links_to_them(string names, PdfObjectStreamMode streams)
    {
        // The first pages lead to every page, and every page to the first: the parts' names are most of what they hold.
        var most = streams == PdfObjectStreamMode.Never ? 40_000 : 5_000;
        const int pages = 300;
        string Links(int page) => string.Concat((page < 5 ? Enumerable.Range(0, pages) : Enumerable.Repeat(page % 5, 1)).Select(target =>
            $"<< /Subtype /Link /Rect [0 0 1 1] /Dest [{10 + (2 * target)} 0 R /XYZ 0 {target} 0] >> "));
        using var document = Document(
            pages, "/PageLabels << /Nums [0 << /P (A\\(b\\)-) /S /D >> 150 << /P <FEFF00E900E9> /S /R >>] >>", [.. Enumerable.Range(0, pages).Select(page => (10 + (2 * page), $"/Annots [{Links(page)}]"))]);
        var splitter = Splitter(PdfSplitStrategy.BySize(most));

        var plan = splitter.Analyze(document);
        var written = splitter.Write(plan, PdfSplitOutput.To(_ => Stream.Null));

        written.Parts.Should().HaveCountGreaterThan(2).And.AllSatisfy(part => (part.BytesWritten <= most || part.Part.Pages.Count == 1).Should().BeTrue());
        written.Parts.Should().Contain(part => part.Report.Contains(PdfOperationCode.LinkMadeRemote));

        // In one part, no link leads to another.
        var whole = Splitter(PdfSplitStrategy.ByPageCount(pages));
        var length = Math.Max(document.Source.Length, Lengths(whole, whole.Analyze(document)).Single());
        Splitter(PdfSplitStrategy.BySize(length)).Analyze(document).Parts.Should().ContainSingle();

        PdfSplitter Splitter(PdfSplitStrategy strategy) =>
            new(new PdfSplitOptions { Strategy = strategy, FileNames = names, SaveOptions = new PdfSaveOptions { ObjectStreams = streams } });
    }

    [Theory]
    [InlineData(100_000)]
    [InlineData(35_000)] // By estimate, no part holds two pages.
    public void Pages_that_each_hold_a_copy_of_one_resource_fill_their_parts(int most)
    {
        // The writer keeps the copies once: an estimate counts each, twenty times what the pages come to.
        var copy = $"<< /Length 20000 >>\nstream\n{new string('f', 20_000)}\nendstream";
        using var document = Document(
            300, string.Empty, [.. Enumerable.Range(0, 300).Select(page => (10 + (2 * page), $"/Resources << /Font << /F {1000 + page} 0 R >> >> /X ({new string('x', 1000)})")), .. Enumerable.Range(1000, 300).Select(number => (number, copy))]);
        var splitter = new PdfSplitter(options => options.SplitBySize(most));

        var lengths = Lengths(splitter, splitter.Analyze(document));

        lengths.Should().OnlyContain(length => length <= most);
        lengths[..^1].Should().OnlyContain(length => length >= most * 3 / 4);
    }

    [Fact]
    public void A_part_is_measured_a_bounded_number_of_times_whatever_the_measures_say()
    {
        using var document = Document(500);
        var random = new Random(1);

        for (var round = 0; round < 300; round++)
        {
            // Each page and each part comes to anything, or, one time in three, each measure does.
            var pages = Enumerable.Range(0, 500).Select(_ => (long)Math.Exp(random.NextDouble() * 12)).ToArray();
            var fixedLength = (long)Math.Exp(random.NextDouble() * 12);
            var most = (long)Math.Exp(5 + (random.NextDouble() * 10));
            var wild = round % 3 == 0;
            var measures = new Dictionary<int, int>();
            long Length(int start, int end) => fixedLength + pages[start..end].Sum();

            var parts = new SplitPacker(500, most, new PageLengths(document, static () => { }), (start, end, part, stop) =>
            {
                measures[part] = measures.GetValueOrDefault(part) + 1;
                return Math.Min(wild ? random.NextInt64(1, most * 3) : Length(start, end), stop + 1);
            }).Pack().ToList();

            parts.SelectMany(part => Enumerable.Range(part.Start, part.End - part.Start)).Should().Equal(Enumerable.Range(0, 500));
            measures.Values.Max().Should().BeLessThanOrEqualTo(SplitPacker.HalvedFrom + SplitPacker.MostGrowths + 1 + 9, "nine halvings of 500 pages leave one");

            if (!wild)
            {
                parts.Should().AllSatisfy(part => part.Over.Should().Be(Length(part.Start, part.End) > most)).And.AllSatisfy(part => (part.Over && part.End > part.Start + 1).Should().BeFalse());
            }
        }
    }

    [Fact]
    public void Looking_at_the_pages_stops_when_it_is_canceled()
    {
        using var document = Document(100);
        var looked = 0;
        var lengths = new PageLengths(document, () =>
        {
            if (++looked > 10)
            {
                throw new OperationCanceledException();
            }
        });

        FluentActions.Invoking(() => new SplitPacker(100, 1_000_000, lengths, (_, _, _, _) => 1).Pack().ToList()).Should().Throw<OperationCanceledException>();
    }

    /// <summary>What each page of <see cref="Document"/> but the first nine is estimated at: its content has a digit more.</summary>
    private static long LengthOfAPage()
    {
        using var document = Document(100);
        var lengths = new PageLengths(document, static () => { });
        lengths.Start();
        return lengths.Add(50);
    }

    /// <summary>Gives how many pages the first part has, of a document of <paramref name="pages"/> whose measures <paramref name="measure"/> gives for a number of pages.</summary>
    private static int FirstPart(int pages, long most, Func<int, long, long> measure)
    {
        using var document = Document(pages);
        return new SplitPacker(pages, most, new PageLengths(document, static () => { }), (start, end, _, stop) => measure(end - start, stop)).Pack().Select(part => part.End - part.Start).First();
    }

    private static void Pack(int pages, long most, Func<int, int, int, long, long> measure)
    {
        using var document = Document(pages);
        var parts = new SplitPacker(pages, most, new PageLengths(document, static () => { }), measure).Pack().ToList();
        parts.SelectMany(part => Enumerable.Range(part.Start, part.End - part.Start)).Should().Equal(Enumerable.Range(0, pages));
    }

    /// <summary>
    /// A document of <paramref name="count"/> pages, numbered 10, 12 and so on, each with a content of its number, the entries
    /// <paramref name="objects"/> give the page's object, and those of its objects numbered from 900 on.
    /// </summary>
    private static PdfDocument Document(int count, string catalog = "", params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(0, count).Select(page => $"{10 + (2 * page)} 0 R"))}] /Count {count} /MediaBox [0 0 10 10] >>");
        var entries = objects.Where(entry => entry.Number < 900).ToDictionary(entry => entry.Number, entry => entry.Body);

        for (var page = 0; page < count; page++)
        {
            var number = 10 + (2 * page);
            builder.WithObject(number, $"<< /Type /Page /Parent 2 0 R /Contents {number + 1} 0 R {entries.GetValueOrDefault(number)} >>");
            builder.Stream(number + 1, string.Empty, $"p{page + 1}");
        }

        foreach (var (number, body) in objects.Where(entry => entry.Number >= 900))
        {
            builder.WithObject(number, body);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static List<long> Lengths(PdfSplitter splitter, IPdfSplitPlan plan) =>
        [.. splitter.Write(plan, PdfSplitOutput.To(_ => Stream.Null)).Parts.Select(part => part.BytesWritten)];

    private static byte[] SharedImage(int pages, int length)
    {
        var file = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        _ = file.Append("2 0 obj\n<< /Type /Pages /Count ").Append(pages).Append(" /MediaBox [0 0 9 9] /Resources << /XObject << /I 3 0 R >> >> /Kids [");

        for (var page = 0; page < pages; page++)
        {
            _ = file.Append(page + 4).Append(" 0 R ");
        }

        _ = file.Append("] >>\nendobj\n3 0 obj\n<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Length ").Append(length)
            .Append(" >>\nstream\n").Append('x', length).Append("\nendstream\nendobj\n");

        for (var page = 0; page < pages; page++)
        {
            _ = file.Append(page + 4).Append(" 0 obj\n<< /Type /Page /Parent 2 0 R >>\nendobj\n");
        }

        return Encoding.ASCII.GetBytes(file.Append("trailer\n<< /Root 1 0 R /Size ").Append(pages + 4).Append(" >>\n%%EOF\n").ToString());
    }

    /// <summary>A document of <paramref name="count"/> pages, each with a content of <paramref name="length"/> bytes, the page objects first in the file.</summary>
    private static byte[] Pages(int count, int length)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(10, count).Select(page => $"{page} 0 R"))}] /Count {count} /MediaBox [0 0 9 9] >>");

        for (var page = 0; page < count; page++)
        {
            builder.WithObject(10 + page, $"<< /Type /Page /Parent 2 0 R /Contents {10 + count + page} 0 R >>");
        }

        for (var page = 0; page < count; page++)
        {
            builder.Stream(10 + count + page, string.Empty, new string(' ', length));
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>Bytes read as those of a file on a disk are, each read told to <paramref name="read"/> first by its offset and length.</summary>
    private sealed class WatchedSource(byte[] bytes, Action<long, int> read) : PdfFileSource
    {
        public override long Length => bytes.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, bytes.Length - offset);
            read(offset, count);
            bytes.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }
    }
}
