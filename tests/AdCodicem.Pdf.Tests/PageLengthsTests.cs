using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a split by size estimates each page adds to a part (<see cref="PageLengths"/>), and how it measures one (<see cref="MeasuringStream"/>).</summary>
public class PageLengthsTests
{
    private const int Heavy = 100_000;

    [Theory]
    [InlineData("/Annots [<< /Subtype /Link /Dest [12 0 R /Fit] >>]", false)] // Another page, its content heavy.
    [InlineData("/Annots [<< /Subtype /Widget /Parent 90 0 R >>]", false)] // A field, which the form's merge copies.
    [InlineData("/B [90 0 R]", false)] // A thread's beads, which no part keeps.
    [InlineData("/Annots [<< /Subtype /Link /P 1 0 R >>]", false)] // The catalog, which names the heavy stream.
    [InlineData("/Annots [91 0 R]", true)]
    [InlineData("/Resources 91 0 R", true)] // Through the dictionary of a stream.
    [InlineData("/Annots [90 0 R 90 0 R 90 0 R]", true)] // Held once.
    [InlineData("/Annots [90 0 R] /X 90 0 R", true)]
    public void A_page_is_estimated_by_what_a_copy_of_it_leads_to(string entries, bool heavy)
    {
        var stream = $"<< /Length {Heavy} >>\nstream\n{new string('x', Heavy)}\nendstream";
        using var document = PdfSplitterTests.Document(
            3,
            "/X 90 0 R",
            (10, $"/Resources << >> {entries}".Replace("/Resources << >> /Resources", "/Resources", StringComparison.Ordinal)),
            (12, "/Resources << >> /X 90 0 R"),
            (90, stream),
            (91, "<< /SMask 90 0 R /Length 1 >>\nstream\nx\nendstream"));
        var lengths = new PageLengths(document, static () => { });
        lengths.Start();

        lengths.Add(0).Should().BeInRange(heavy ? Heavy : 0, heavy ? Heavy + 1_000 : 1_000);
    }

    [Fact]
    public void The_page_tree_is_not_followed()
    {
        using var document = Inheriting(1, 1, out _, "/Resources << >> /Annots [<< /Subtype /Link /P 2 0 R >>]");
        var lengths = new PageLengths(document, static () => { });
        lengths.Start();

        lengths.Add(0).Should().BeLessThan(1_000, "the image of the resources the node holds is not the page's");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_a_page_holds_or_inherits_counts_for_each_part_it_is_looked_at_for(bool inherited)
    {
        const int values = 1_000;
        using var document = Inheriting(1, inherited ? values : 1, out _, inherited ? string.Empty : $"/X [{string.Concat(Enumerable.Repeat("[]", values))}]");
        var reads = new DocumentReads();
        var lengths = new PageLengths(document, static () => { });
        reads.Start(document);

        for (var part = 0; part < 10; part++)
        {
            lengths.Start();
            _ = lengths.Add(0);

            // A part written in between, as the measure of one is.
            reads.End(document);
            reads.Start(document);
        }

        reads.Entries.Should().BeGreaterThan(5 * values);
    }

    [Fact]
    public void Resources_pages_inherit_are_in_each_and_the_objects_they_name_once_a_part()
    {
        using var document = Inheriting(3, 1_000, out _);
        var lengths = new PageLengths(document, static () => { });
        lengths.Start();

        lengths.Add(0).Should().BeInRange(24_000, 27_000);
        lengths.Add(1).Should().BeInRange(4_000, 7_000);
        lengths.Start();
        lengths.Add(2).Should().BeInRange(24_000, 27_000);
    }

    [Theory]
    [InlineData(1)] // Each page is a part.
    [InlineData(20)] // One part, measured or not.
    public void What_pages_inherit_counts_for_each_page_written(int pagesPerPart)
    {
        using var document = Inheriting(20, 100_000, out var bytes);
        using var bounded = new PdfReader(reader => reader.Limit(limits => limits.CapSplitCatalogEntries(700_000))).Open(bytes);
        var strategy = PdfSplitStrategy.ByPageCount(pagesPerPart);
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = strategy });

        FluentActions.Invoking(() => splitter.Write(splitter.Analyze(bounded), PdfSplitOutput.To(_ => Stream.Null))).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => new PdfSplitter(options => options.SplitBySize(100_000_000)).Analyze(bounded)).Should().Throw<PdfLimitExceededException>();
        splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => Stream.Null)).Parts.Should().HaveCount(20 / pagesPerPart);
    }

    /// <summary>A document whose page tree holds resources of many empty arrays and an image of 20,000 bytes, which its pages inherit, each with <paramref name="entries"/>.</summary>
    private static PdfDocument Inheriting(int pages, int arrays, out byte[] bytes, string entries = "")
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(
            2,
            $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(10, pages).Select(page => $"{page} 0 R"))}] /Count {pages} /MediaBox [0 0 9 9] /Resources << /XObject << /I 3 0 R >> /X [{string.Concat(Enumerable.Repeat("[]", arrays))}] >> >>");
        builder.Stream(3, "/Subtype /Image", new string('x', 20_000));

        for (var page = 0; page < pages; page++)
        {
            builder.WithObject(10 + page, $"<< /Type /Page /Parent 2 0 R {entries} >>");
        }

        bytes = builder.BuildClassic(rootNumber: 1);
        return new PdfReader().Open(bytes);
    }

    [Fact]
    public void A_measure_refuses_the_write_that_passes_its_bound_and_tells_its_length()
    {
        using var measured = new MeasuringStream(10);
        measured.Write(new byte[10]);

        measured.Stopped.Should().BeFalse();
        FluentActions.Invoking(() => measured.Write([1])).Should().Throw<IOException>();
        measured.Stopped.Should().BeTrue();
        measured.Written.Should().Be(11);
    }

    [Fact]
    public void A_measure_is_only_written()
    {
        using var measured = new MeasuringStream(10);
        measured.Write([1, 2, 3], 1, 2);
        measured.Flush();

        measured.Written.Should().Be(2);
        (measured.CanWrite, measured.CanRead, measured.CanSeek).Should().Be((true, false, false));
        FluentActions.Invoking(() => measured.Length).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => measured.Position).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => measured.Position = 0).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => measured.Read([1], 0, 1)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => measured.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => measured.SetLength(0)).Should().Throw<NotSupportedException>();
    }

    /// <summary>Patterns, each with the label of the first page, the others labeled 1, 2 and so on.</summary>
    public static TheoryData<string, string> Names => new()
    {
        { "{label}", new string('a', 30) },
        { "{index} {title} (a) {label}", new string('a', 30) },
        { "a", string.Empty }, // Parts told apart by a suffix alone.
        { "é", string.Empty },
        { "第{index}部", string.Empty }, // Written in UTF-16, in hexadecimal.
        { "{label}", "報" }, // One name alone is.
        { "{label}", new string('(', 30) }, // Each escaped.
        { "{index}{label}{label}{label}{label}" + new string('x', 33) + "Ω", new string('L', 41) }, // Nor does the longest number.
        { "CON", string.Empty }, // Which Windows reserves.
        { "{title}" + new string('é', 93) + "中", string.Empty }, // The longest title leaves no room for the last character, a shorter one does.
    };

    [Theory]
    [MemberData(nameof(Names))]
    public void The_name_that_stands_for_any_part_s_file_is_as_long_as_the_longest(string pattern, string first)
    {
        // The last page has the longest number.
        const int count = 120;
        var labels = new PdfPageLabels([new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.None, first), new PdfPageLabelRange((PdfPageIndex)1, PdfPageLabelStyle.Decimal)]);

        // Whether the document makes three parts, forty or a part a page.
        var written = new[] { 3, 40, count }.SelectMany(parts =>
        {
            var names = new SplitFileNames(pattern, parts);
            return Enumerable.Range(0, parts).Select(part => names.Give(part, SplitPages.Numbered(part, part + 1).Title, SplitFileNames.LabelOf(labels, part)).Name);
        });

        var looked = 0;
        var longest = LongestFileName.Of(pattern, count, labels, () => looked++);

        looked.Should().Be(count, "the work stops where it is canceled");

        longest.For(0).Should().HaveLength(longest.For(99).Length).And.NotBe(longest.For(99)).And.Be(longest.For(0));
        written.Select(Written).Max().Should().BeLessThanOrEqualTo(Written(longest.For(0)));

        static int Written(string name)
        {
            var bytes = new System.Buffers.ArrayBufferWriter<byte>();
            new PdfObjectSerializer().Write(PdfString.FromText(name), bytes);
            return bytes.WrittenCount;
        }
    }

    [Fact]
    public void Resources_a_page_has_of_its_own_count_once()
    {
        // The resources in each page, read once and written once, or in the node above them, written alone.
        using var first = Inheriting(20, 1, out var written, $"/Resources << /X [{string.Concat(Enumerable.Repeat("[]", 10_000))}] >>");
        using var second = Inheriting(20, 10_000, out var inherited);

        Least(written).Should().BeInRange(Least(inherited) * 3 / 2, Least(inherited) * 5 / 2);

        // The least bound the split is written whole under.
        static int Least(byte[] bytes)
        {
            var (refused, enough) = (0, 1_000_000);

            while (enough - refused > 100)
            {
                var bound = (refused + enough) / 2;
                using var document = new PdfReader(reader => reader.Limit(limits => limits.CapSplitCatalogEntries(bound))).Open(bytes);
                var splitter = new PdfSplitter(options => options.SplitByPageCount(1));

                try
                {
                    _ = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => Stream.Null));
                    enough = bound;
                }
                catch (PdfLimitExceededException)
                {
                    refused = bound;
                }
            }

            enough.Should().BeLessThan(1_000_000);
            return enough;
        }
    }
}
