using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fifth slice: <see cref="PdfPageLabels"/> writes each page's label as viewers show it, and a document's labels are
/// read from its <c>/PageLabels</c> number tree, whatever shape a file gives it.
/// </summary>
public class PageLabelTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>";

    [Theory]
    [InlineData(PdfPageLabelStyle.Decimal, 1, "1")]
    [InlineData(PdfPageLabelStyle.Decimal, 9_223_372_036_854_775_807, "9223372036854775807")]
    [InlineData(PdfPageLabelStyle.UpperRoman, 1, "I")]
    [InlineData(PdfPageLabelStyle.UpperRoman, 4, "IV")]
    [InlineData(PdfPageLabelStyle.UpperRoman, 1994, "MCMXCIV")]
    [InlineData(PdfPageLabelStyle.UpperRoman, 3999, "MMMCMXCIX")]
    [InlineData(PdfPageLabelStyle.UpperRoman, 4000, "MMMM")]
    [InlineData(PdfPageLabelStyle.LowerRoman, 4888, "mmmmdccclxxxviii")]
    [InlineData(PdfPageLabelStyle.LowerRoman, 8, "viii")]
    [InlineData(PdfPageLabelStyle.UpperLetters, 1, "A")]
    [InlineData(PdfPageLabelStyle.UpperLetters, 26, "Z")]
    [InlineData(PdfPageLabelStyle.UpperLetters, 27, "AA")]
    [InlineData(PdfPageLabelStyle.UpperLetters, 52, "ZZ")]
    [InlineData(PdfPageLabelStyle.UpperLetters, 53, "AAA")]
    [InlineData(PdfPageLabelStyle.LowerLetters, 28, "bb")]
    [InlineData(PdfPageLabelStyle.None, 7, "")]
    public void Each_style_writes_its_numbers_as_viewers_do(PdfPageLabelStyle style, long number, string expected)
    {
        var labels = new PdfPageLabels([new PdfPageLabelRange((PdfPageIndex)0, style, firstNumber: number)]);

        labels.GetLabel((PdfPageIndex)0).Should().Be(expected);
    }

    [Fact]
    public void A_range_numbers_its_pages_on_from_its_first_behind_its_prefix()
    {
        var labels = new PdfPageLabels(
        [
            new PdfPageLabelRange((PdfPageIndex)2, PdfPageLabelStyle.LowerRoman),
            new PdfPageLabelRange((PdfPageIndex)4, PdfPageLabelStyle.Decimal, "A-", 7),
            new PdfPageLabelRange((PdfPageIndex)6, PdfPageLabelStyle.None, "Cover"),
        ]);

        Labels(labels, 9).Should().Equal("", "", "i", "ii", "A-7", "A-8", "Cover", "Cover", "Cover");
    }

    [Fact]
    public void Without_ranges_each_page_shows_its_number()
    {
        Labels(PdfPageLabels.None, 3).Should().Equal("1", "2", "3");
        PdfPageLabels.None.Ranges.Should().BeEmpty();
    }

    [Fact]
    public void A_number_past_the_largest_stays_there()
    {
        var labels = new PdfPageLabels([new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.Decimal, firstNumber: long.MaxValue - 1)]);

        Labels(labels, 3).Should().Equal("9223372036854775806", "9223372036854775807", "9223372036854775807");
    }

    [Fact]
    public void A_label_is_cut_at_the_default_guard()
    {
        var labels = new PdfPageLabels(
        [
            new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.UpperLetters, "P-", 26L * 10_000),
            new PdfPageLabelRange((PdfPageIndex)1, PdfPageLabelStyle.UpperRoman, firstNumber: long.MaxValue),
            new PdfPageLabelRange((PdfPageIndex)2, PdfPageLabelStyle.Decimal, new string('x', 5000)),
        ]);

        labels.GetLabel((PdfPageIndex)0).Should().Be("P-" + new string('Z', 4094));
        labels.GetLabel((PdfPageIndex)1).Should().Be(new string('M', 4096));
        labels.GetLabel((PdfPageIndex)2).Should().Be(new string('x', 4096));
    }

    [Fact]
    public void A_label_cut_inside_its_roman_numerals_keeps_their_case()
    {
        var label = new PageLabel(PdfPageLabelStyle.LowerRoman, "p", 2888);

        PdfPageLabels.Format(label, 5).Should().Be("pmmdc");
        PdfPageLabels.Format(label, 100).Should().Be("pmmdccclxxxviii");
        PdfPageLabels.Format(new PageLabel(PdfPageLabelStyle.Decimal, "abc", 12), 4).Should().Be("abc1");
        PdfPageLabels.Length(new PageLabel(PdfPageLabelStyle.LowerRoman, "p", 2888)).Should().Be(15);
    }

    [Fact]
    public void A_range_refuses_what_no_file_holds()
    {
        FluentActions.Invoking(() => new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.Decimal, firstNumber: 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfPageLabelRange((PdfPageIndex)0, (PdfPageLabelStyle)42)).Should().Throw<ArgumentOutOfRangeException>().WithMessage("*42 is no page label style*");
        FluentActions.Invoking(() => new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.Decimal, "a\uD800b")).Should().Throw<ArgumentException>().WithMessage("*U+D800 at character 1*");

        var range = new PdfPageLabelRange((PdfPageIndex)3, PdfPageLabelStyle.UpperLetters);
        range.Prefix.Should().BeEmpty();
        range.FirstNumber.Should().Be(1);
        range.Should().Be(new PdfPageLabelRange((PdfPageIndex)3, PdfPageLabelStyle.UpperLetters, string.Empty, 1));
    }

    [Fact]
    public void Ranges_start_at_increasing_pages()
    {
        var first = new PdfPageLabelRange((PdfPageIndex)2, PdfPageLabelStyle.Decimal);

        FluentActions.Invoking(() => new PdfPageLabels([first, new PdfPageLabelRange((PdfPageIndex)2, PdfPageLabelStyle.UpperRoman)]))
            .Should().Throw<ArgumentException>().WithMessage("*page 2 does not start past the one before it, at page 2*");
        FluentActions.Invoking(() => new PdfPageLabels([first, new PdfPageLabelRange((PdfPageIndex)1, PdfPageLabelStyle.UpperRoman)]))
            .Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfPageLabels([first, null!])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfPageLabels(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void The_plans_say_which_they_are()
    {
        var labels = new PdfPageLabels([new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.UpperRoman)]);

        PdfPageLabelPlan.Keep.Kind.Should().Be(PdfPageLabelPlanKind.Keep);
        PdfPageLabelPlan.Continuous.Kind.Should().Be(PdfPageLabelPlanKind.Continuous);
        PdfPageLabelPlan.PerPart.Kind.Should().Be(PdfPageLabelPlanKind.PerPart);
        PdfPageLabelPlan.Keep.Labels.Should().BeNull();
        PdfPageLabelPlan.Explicit(labels).Kind.Should().Be(PdfPageLabelPlanKind.Explicit);
        PdfPageLabelPlan.Explicit(labels).Labels.Should().BeSameAs(labels);
        FluentActions.Invoking(() => PdfPageLabelPlan.Explicit(null!)).Should().Throw<ArgumentNullException>();
    }

    // ---- Reading ----

    [Fact]
    public void A_document_without_a_tree_has_no_labels()
    {
        using var document = Open(4, "<< /Type /Catalog /Pages 2 0 R >>");

        document.Pages.Labels.Should().BeSameAs(PdfPageLabels.None);
        document.Pages.Labels.GetLabel((PdfPageIndex)3).Should().Be("4");
    }

    [Fact]
    public void A_tree_without_key_0_leaves_the_pages_before_its_first_key_unlabeled()
    {
        // The USGS methods report's tree starts at index 7, lower roman.
        using var document = Open(10, Catalog, "<< /Nums [7 << /S /r /St 8 >>] >>");

        Labels(document.Pages.Labels, 10).Should().Equal("", "", "", "", "", "", "", "viii", "ix", "x");
    }

    [Fact]
    public void Kids_are_read_left_to_right_and_a_key_given_twice_keeps_the_last_value()
    {
        using var document = Open(
            6,
            Catalog,
            "<< /Kids [5 0 R 6 0 R] >>",
            "<< /Limits [0 2] /Nums [0 << /S /D >> 2 << /S /A >>] >>",
            "<< /Limits [99 0] /Nums [2 << /S /R /St 4 >> 4 << /P (x) >>] >>");

        Labels(document.Pages.Labels, 6).Should().Equal("1", "2", "IV", "V", "x", "x");
    }

    [Fact]
    public void Keys_past_the_last_page_or_before_the_first_are_ignored()
    {
        using var document = Open(3, Catalog, "<< /Nums [-1 << /S /A >> 0 << /S /D >> 3 << /S /R >> 9999999999 << /S /a >> (k) << /S /r >>] >>");

        document.Pages.Labels.Ranges.Should().ContainSingle();
        Labels(document.Pages.Labels, 3).Should().Equal("1", "2", "3");
    }

    [Fact]
    public void What_a_label_dictionary_holds_wrong_reads_as_its_default()
    {
        using var document = Open(
            6,
            Catalog,
            "<< /Nums [0 (not a dictionary) 1 << /S /Q /P (q) >> 2 << /S (D) /St 0 >> 3 << /S /D /St -5 >> 4 << /S /D /St 2.5 /P 7 >> 5 << /S /D /St 3.0 >>] >>");

        Labels(document.Pages.Labels, 6).Should().Equal("", "q", "", "1", "1", "3");
    }

    [Fact]
    public void A_tree_with_no_key_within_the_pages_or_no_tree_at_all_gives_none()
    {
        using var past = Open(2, Catalog, "<< /Nums [5 << /S /D >>] >>");
        using var junk = Open(2, "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>", "(not a tree)");

        past.Pages.Labels.Should().BeSameAs(PdfPageLabels.None);
        junk.Pages.Labels.Should().BeSameAs(PdfPageLabels.None);
    }

    [Fact]
    public void Prefixes_read_as_text_in_every_encoding()
    {
        var utf16le = "FFFE" + Convert.ToHexString(Encoding.Unicode.GetBytes("Ä-"));
        var utf16be = "FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("Ж-"));
        var utf8 = "EFBBBF" + Convert.ToHexString(Encoding.UTF8.GetBytes("é-"));

        using var document = Open(
            4,
            Catalog,
            $"<< /Nums [0 << /S /D /P <{utf16le}> >> 1 << /S /D /P <{utf16be}> >> 2 << /S /D /P <{utf8}> >> 3 << /S /D /P (\\240-) >>] >>");

        Labels(document.Pages.Labels, 4).Should().Equal("Ä-1", "Ж-1", "é-1", "€-1");
    }

    [Fact]
    public void A_tree_whose_kids_loop_ends()
    {
        using var document = Open(
            3,
            Catalog,
            "<< /Kids [5 0 R 4 0 R 5 0 R] >>",
            "<< /Kids [4 0 R 5 0 R] /Nums [1 << /S /R >>] >>");

        Labels(document.Pages.Labels, 3).Should().Equal("", "I", "II");
    }

    [Fact]
    public void A_label_past_the_guard_is_cut_and_reported_once()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxPageLabelLength = 8 } };
        using var document = Open(3, options, Catalog, "<< /Nums [0 << /S /D >> 1 << /S /A /St 260 >> 2 << /S /a /St 1000 >>] >>");

        Labels(document.Pages.Labels, 3).Should().Equal("1", "ZZZZZZZZ", "llllllll");
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitPageLabel)
            .Which.Message.Should().Contain("range at page 1 gives a label of 10 characters, past the 8").And.Contain("PdfReaderLimits.MaxPageLabelLength");
        document.Diagnostics.LimitsReached.Should().Be(1);
    }

    [Fact]
    public void A_label_at_the_guard_is_whole_and_unreported()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxPageLabelLength = 10 } };
        using var document = Open(1, options, Catalog, "<< /Nums [0 << /S /A /St 260 >>] >>");

        document.Pages.Labels.GetLabel((PdfPageIndex)0).Should().Be("ZZZZZZZZZZ");
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.LimitPageLabel);
    }

    [Fact]
    public void A_range_weighed_by_its_last_page_reports_what_only_that_page_passes()
    {
        // 26 pages from Z: page 0 is Z, page 25 is YY; the guard of 1 lets the first through, not the last.
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxPageLabelLength = 1 } };
        using var document = Open(26, options, Catalog, "<< /Nums [0 << /S /A /St 26 >>] >>");

        document.Pages.Labels.GetLabel((PdfPageIndex)0).Should().Be("Z");
        document.Pages.Labels.GetLabel((PdfPageIndex)25).Should().Be("Y");
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitPageLabel).Which.Message.Should().Contain("gives a label of 2 characters");
    }

    [Fact]
    public void A_roman_label_longer_than_its_range_s_last_is_weighed_too()
    {
        // VIII, the eighth page, is longer than IX and X, which end the range.
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxPageLabelLength = 3 } };
        using var document = Open(10, options, Catalog, "<< /Nums [0 << /S /R >>] >>");

        Labels(document.Pages.Labels, 10).Should().Equal("I", "II", "III", "IV", "V", "VI", "VII", "VII", "IX", "X");
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitPageLabel).Which.Message.Should().Contain("gives a label of 4 characters");
    }

    [Fact]
    public void The_longest_label_of_a_range_is_found_in_every_style()
    {
        var label =
            from style in Gen.Elements(PdfPageLabelStyle.Decimal, PdfPageLabelStyle.UpperRoman, PdfPageLabelStyle.LowerRoman, PdfPageLabelStyle.UpperLetters, PdfPageLabelStyle.None)
            from first in Gen.OneOf(Gen.Choose(1, 30_000), Gen.Choose(1, 9).Select(n => n * 1000 - 1), Gen.Constant(int.MaxValue))
            from count in Gen.OneOf(Gen.Choose(1, 40), Gen.Choose(1, 30_000))
            select (Label: new PageLabel(style, "p.", style == PdfPageLabelStyle.None ? 1 : first), Count: count);

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(200).WithReplay(0x5EED_0884UL, 0x2545_F491_4F6C_DD1DUL).WithQuietOnSuccess(true),
            Prop.ForAll(label.ToArbitrary(), test =>
            {
                var longest = 0L;

                for (var offset = 0; offset < test.Count; offset++)
                {
                    longest = Math.Max(longest, PdfPageLabels.Length(test.Label.After(offset)));
                }

                return PdfPageLabels.Longest(test.Label, test.Count) == longest;
            }));
    }

    [Fact]
    public void The_longest_of_numbers_that_stop_at_the_largest_is_found_without_running_past_it()
    {
        // A hundred pages from the sixth number below the largest: the last 94 stay at the largest.
        var first = new PageLabel(PdfPageLabelStyle.UpperRoman, string.Empty, long.MaxValue - 5);

        PdfPageLabels.Longest(first, 100).Should().Be(Enumerable.Range(0, 6).Max(offset => PdfPageLabels.Length(first.After(offset))));
    }

    [Fact]
    public void A_cut_never_splits_a_pair_of_surrogates()
    {
        var face = char.ConvertFromUtf32(0x1F600);
        var cut = new PdfPageLabels([new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.None, new string('a', 4095) + face)]);
        var whole = new PdfPageLabels([new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.Decimal, new string('a', 4094) + face)]);

        cut.GetLabel((PdfPageIndex)0).Should().Be(new string('a', 4095), "the pair would end past the 4,096th character");
        whole.GetLabel((PdfPageIndex)0).Should().Be(new string('a', 4094) + face, "the number, not the pair, is cut");
    }

    [Theory]
    [InlineData("<< /S /D /P 6 0 R >>")]
    [InlineData("<< /S /D /P (shared-by-the-label) >>")]
    public void A_prefix_many_keys_name_is_decoded_once(string label)
    {
        // Two hundred keys name object 5, one label; its prefix is object 6 or written in it, a string of 256 KiB.
        var keys = new StringBuilder();

        for (var key = 0; key < 200; key++)
        {
            keys.Append(key).Append(" 5 0 R ");
        }

        var text = new string('p', 256 * 1024);
        using var document = Open(200, Catalog, $"<< /Nums [{keys}] >>", label.Replace("shared-by-the-label", text, StringComparison.Ordinal), $"({text})");
        var before = GC.GetAllocatedBytesForCurrentThread();

        var ranges = document.Pages.Labels.Ranges;

        ranges.Should().HaveCount(200);
        ranges.Select(range => range.Prefix).Distinct(ReferenceEqualityComparer.Instance).Should().ContainSingle().Which.Should().Be(text);

        // Once, the prefix takes 512 KB as text; decoded for each key, it took a hundred megabytes.
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(8L * 1024 * 1024);
    }

    [Theory]
    [InlineData("[0 << /S /D /St 0 >>]", "1")]
    [InlineData("[0 << /S /D /St -4 >>]", "1")]
    [InlineData("[0 << /S /R >> 1]", "I", "II")]
    public void A_start_below_1_counts_from_1_and_a_key_without_a_value_is_passed_over(string nums, params string[] expected)
    {
        using var document = Open(expected.Length, Catalog, $"<< /Nums {nums} >>");

        Labels(document.Pages.Labels, expected.Length).Should().Equal(expected);
    }

    [Fact]
    public void A_cut_at_one_character_keeps_no_half_of_a_pair()
    {
        var face = char.ConvertFromUtf32(0x1F600);

        PdfPageLabels.Format(new PageLabel(PdfPageLabelStyle.None, face, 1), 1).Should().BeEmpty();
        PdfPageLabels.Format(new PageLabel(PdfPageLabelStyle.None, face, 1), 2).Should().Be(face);
    }

    [Theory]
    [InlineData("[0 << /S /D /P 5 0 R >> 1 5 0 R]", "1", "aaa7")]
    [InlineData("[0 5 0 R 1 << /S /D /P 5 0 R >>]", "aaa7", "1")]
    public void A_prefix_that_names_a_label_is_none_whichever_is_read_first(string nums, string first, string second)
    {
        // Object 5 is a label with a prefix of its own; named as a /P, it is no string, so no prefix.
        using var document = Open(2, Catalog, $"<< /Nums {nums} >>", "<< /S /D /St 7 /P (aaa) >>");

        Labels(document.Pages.Labels, 2).Should().Equal(first, second);
    }

    [Fact]
    public void A_label_past_the_guard_throws_when_the_document_asks()
    {
        var options = PdfReaderOptions.Default with { ThrowOnLimit = true };
        using var document = Open(1, options, Catalog, "<< /Nums [0 << /S /A /St 2000000000 >>] >>");

        FluentActions.Invoking(() => document.Pages.Labels).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitPageLabel);
    }

    [Fact]
    public void A_huge_number_costs_nothing_until_it_is_written()
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        using var document = Open(1, Catalog, "<< /Nums [0 << /S /A /St 9223372036854775807 >>] >>");

        var label = document.Pages.Labels.GetLabel((PdfPageIndex)0);

        label.Should().Be(new string('G', 4096), "the 9,223,372,036,854,775,807th label is G repeated, cut at the default guard");
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1024 * 1024);
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitPageLabel);
    }

    [Fact]
    public void The_labels_are_read_again_once_the_document_changed()
    {
        using var document = Open(2, Catalog, "<< /Nums [0 << /S /R >>] >>");
        var first = document.Pages.Labels;

        document.Pages.Labels.Should().BeSameAs(first);
        document.SetObject(new PdfObjectId(4), new PdfDictionary());

        document.Pages.Labels.Should().NotBeSameAs(first).And.BeSameAs(PdfPageLabels.None);
    }

    [Fact]
    public void A_wide_and_deep_tree_reads_within_its_budget()
    {
        // 2,000 pages, a tree 500 nodes deep, each with a few hundred keys given again: what is read is the file, once.
        const int depth = 500;
        var bodies = new List<string> { Catalog };
        var keys = new StringBuilder();

        for (var key = 0; key < 400; key++)
        {
            keys.Append(key % 2000).Append(" << /S /D /St ").Append(key + 1).Append(" >> ");
        }

        for (var level = 0; level < depth; level++)
        {
            var next = level + 1 < depth ? $"/Kids [{5 + level} 0 R]" : string.Empty;
            bodies.Add($"<< {next} /Nums [{keys}] >>");
        }

        using var document = Open(2000, [.. bodies]);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        document.Pages.Labels.Ranges.Should().HaveCount(400);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(256L * 1024 * 1024);
    }

    internal static string[] Labels(PdfPageLabels labels, int count)
    {
        var all = new string[count];

        for (var index = 0; index < count; index++)
        {
            all[index] = labels.GetLabel((PdfPageIndex)index);
        }

        return all;
    }

    /// <summary>
    /// Opens a document of <paramref name="pages"/> pages under one root, object 2: the catalog first, object 1, then the
    /// other bodies from object 4 on — the label tree's root first —, the pages after them.
    /// </summary>
    internal static PdfDocument Open(int pages, params string[] bodies) => Open(pages, PdfReaderOptions.Default, bodies);

    internal static PdfDocument Open(int pages, PdfReaderOptions options, params string[] bodies)
    {
        var builder = new TestPdfBuilder();
        var first = bodies.Length + 3;
        var kids = new StringBuilder();

        for (var page = 0; page < pages; page++)
        {
            kids.Append(first + page).Append(" 0 R ");
            builder.WithObject(first + page, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");
        }

        builder.WithObject(1, bodies[0]);
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {pages} >>");
        builder.WithObject(3, "<< >>");

        for (var index = 1; index < bodies.Length; index++)
        {
            builder.WithObject(index + 3, bodies[index]);
        }

        return new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1));
    }
}
