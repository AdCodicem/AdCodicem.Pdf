using System.Globalization;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Style;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>
/// The sizes and the places of the boxes of the margins (CSS Paged Media 3, section 5.3), on a sheet of 800 by 1000 CSS pixels with margins of 100. What each
/// holds is a text whose characters are 6 pixels wide and whose lines are 11 high, as Chromium 159 has them in a fixed font: the places are those it prints, but
/// where a test says otherwise.
/// </summary>
public sealed class PageMarginLayoutTests
{
    private const string Sheet = "size: 800px 1000px; margin: 100px;";

    private static List<PlacedMarginBox> Place(string rules, string page = Sheet)
    {
        var bench = new PageStyleBench($"@page {{ {page} {rules} }}");
        var placed = PageMarginLayout.Place(bench.SheetOf(), bench.MarginsOf(), new FixedText());
        bench.Findings.All.Should().BeEmpty();

        return placed;
    }

    /// <summary>Writes the border box of each, in the order of the margins.</summary>
    private static string Write(List<PlacedMarginBox> boxes) => string.Join(", ", boxes.Select(box => Write(box.BorderBox)));

    private static string Write(PageArea area) => string.Join(' ', new[] { area.Left, area.Top, area.Width, area.Height }.Select(length => Math.Round(length, 1).ToString(CultureInfo.InvariantCulture)));

    private static string Text(int length) => new('a', length);

    private static string Words(int count, int length) => string.Join(' ', Enumerable.Repeat(Text(length), count));

    /// <summary>Without the box in the middle, the two others share the side (section 5.3.2.2).</summary>
    [Fact]
    public void Two_boxes_share_the_side_by_what_they_hold()
    {
        // One alone has all of it.
        Write(Place($"@top-left {{ content: '{Text(5)}' }}")).Should().Be("100 0 600 100");
        Write(Place($"@top-right {{ content: '{Text(5)}' }}")).Should().Be("100 0 600 100");

        // There is room for both: what is left goes by their longest lines.
        Write(Place($"@top-left {{ content: '{Text(10)}' }} @top-right {{ content: '{Text(30)}' }}")).Should().Be("100 0 150 100, 250 0 450 100");
        Write(Place("@top-left { content: '' } @top-right { content: '' }")).Should().Be("100 0 300 100, 400 0 300 100");

        // There is not, unless their lines are cut: what is left goes by what each is short of.
        Write(Place($"@top-left {{ content: '{Words(12, 9)}' }} @top-right {{ content: '{Words(6, 4)}' }}")).Should().Be("100 0 479.3 100, 579.3 0 120.7 100");

        // What they take is all there is: each has its longest line.
        Write(Place($"@top-left {{ content: '{Words(3, 16)}' }} @top-right {{ content: '{Words(17, 2)}' }}")).Should().Be("100 0 300 100, 400 0 300 100");

        // Nor then: what is missing is taken by their longest words.
        Write(Place($"@top-left {{ content: '{Text(80)}' }} @top-right {{ content: '{Text(100)}' }}")).Should().Be("100 0 266.7 100, 366.7 0 333.3 100");
    }

    [Fact]
    public void A_box_has_what_one_of_a_given_width_leaves()
    {
        Write(Place("@top-left { content: 'a'; width: 200px } @top-right { content: 'a' }")).Should().Be("100 0 200 100, 300 0 400 100");
        Write(Place("@top-left { content: 'a' } @top-right { content: 'a'; width: 200px }")).Should().Be("100 0 400 100, 500 0 200 100");
        Write(Place("@top-left { content: 'a'; width: 200px } @top-right { content: 'a'; width: 100px }")).Should().Be("100 0 200 100, 600 0 100 100");
        Write(Place("@top-left { content: 'a'; width: 200px }")).Should().Be("100 0 200 100");
        Write(Place("@top-left { content: 'a'; width: 700px } @top-right { content: 'a' }")).Should().Be("100 0 700 100, 700 0 0 100");
    }

    /// <summary>The box in the middle is centered whatever is beside it (section 5.3.2.2).</summary>
    [Fact]
    public void The_box_in_the_middle_stays_there()
    {
        string Three(int left, int center, int right) => Write(Place(
            (left > 0 ? $"@top-left {{ content: '{Text(left)}' }}" : string.Empty)
            + $"@top-center {{ content: '{Text(center)}' }}"
            + (right > 0 ? $"@top-right {{ content: '{Text(right)}' }}" : string.Empty)));

        Three(0, 10, 0).Should().Be("100 0 600 100");
        Three(10, 20, 0).Should().Be("100 0 150 100, 250 0 300 100");
        Three(0, 20, 10).Should().Be("250 0 300 100, 550 0 150 100");
        Three(10, 20, 15).Should().Be("100 0 180 100, 280 0 240 100, 520 0 180 100");
        Write(Place($"@top-left {{ content: '{Words(9, 9)}' }} @top-center {{ content: '{Words(8, 9)}' }} @top-right {{ content: 'aaaaa' }}"))
            .Should().Be("100 0 206.3 100, 306.3 0 187.3 100, 493.7 0 206.3 100");
        Write(Place($"@top-left {{ content: 'a' }} @top-center {{ content: 'a'; width: 100px }} @top-right {{ content: '{Text(50)}' }}"))
            .Should().Be("100 0 250 100, 350 0 100 100, 450 0 250 100");
        Write(Place($"@top-left {{ content: 'a'; width: 20px }} @top-center {{ content: '{Text(20)}' }} @top-right {{ content: '{Text(30)}' }}"))
            .Should().Be("100 0 20 100, 325 0 150 100, 475 0 225 100");
    }

    /// <summary>
    /// A side whose width is given counts for that width, as any other counts for its content. Chromium gives the middle all that two such sides leave, 200 here
    /// and nothing with 350, which section 5.3.2.2 does not say; what is written is at the same place.
    /// </summary>
    [Fact]
    public void A_side_of_a_given_width_counts_for_it()
    {
        Write(Place($"@top-left {{ content: 'a'; width: 200px }} @top-center {{ content: '{Text(20)}' }} @top-right {{ content: 'a' }}"))
            .Should().Be("100 0 200 100, 330.8 0 138.5 100, 469.2 0 230.8 100");
        Write(Place($"@top-left {{ content: 'a'; width: 350px }} @top-center {{ content: '{Text(20)}' }}")).Should().Be("100 0 350 100, 356.1 0 87.8 100");
    }

    [Fact]
    public void Margins_borders_and_padding_are_part_of_what_is_shared()
    {
        Write(Place("@top-left { content: 'aaaaaaaaaa'; padding: 0 20px; border: 5px solid; margin: 10px } @top-right { content: 'aaaaa' }"))
            .Should().Be("110 10 467.5 80, 587.5 0 112.5 100");
        Write(Place("@top-left { content: 'aaaaa'; padding: 0 30px } @top-center { content: 'aaaaa'; padding: 0 10px } @top-right { content: 'aaaaa' }"))
            .Should().Be("100 0 234.8 100, 334.8 0 130.4 100, 465.2 0 234.8 100");

        // A margin that is auto is none along the side (section 5.3.2.1).
        Write(Place("@top-left { content: 'aaaaa'; margin: 0 auto } @top-right { content: 'aaaaa' }")).Should().Be("100 0 300 100, 400 0 300 100");
        Write(Place("@top-left { content: 'a'; box-sizing: border-box; width: 200px; padding: 20px }")).Should().Be("100 0 200 100");

        var box = Place("@top-left { content: 'a'; margin: 1px; border: 2px solid; padding: 3px 4px 5px 6px }").Single();
        Write(box.Content).Should().Be("109 6 584 86");
        (box.Box, box.Style.ValueOf("margin-top")).Should().Be((PageMarginBox.TopLeft, "1px"));
    }

    /// <summary>A box hung out of the page by a margin less than nothing is no wider for it, and the others share what it leaves, as Chromium has it with two.</summary>
    [Fact]
    public void A_box_hung_out_of_the_page_leaves_the_others_their_share()
    {
        Write(Place("@top-left { content: 'aa'; margin-left: -50px } @top-right { content: 'aa' }")).Should().Be("50 0 12 100, 62 0 638 100");
        Write(Place("@top-left { content: 'aa' } @top-right { content: 'aa'; margin-right: -50px }")).Should().Be("100 0 638 100, 738 0 12 100");
        Write(Place("@top-left { content: 'aa'; margin-left: -24px } @top-right { content: ''; margin-right: -50px }")).Should().Be("76 0 674 100, 750 0 0 100");
        Write(Place("@left-top { content: 'a'; margin-top: -50px } @left-bottom { content: 'a' }")).Should().Be("0 61 100 839, 0 50 100 11");

        // Not even where there is no room for the longest line, then for the longest word, of the other.
        Write(Place($"@top-left {{ content: 'aa'; margin-left: -50px }} @top-right {{ content: '{Words(20, 9)}' }}")).Should().Be("50 0 12 100, 62 0 638 100");
        Write(Place($"@top-left {{ content: 'aa'; margin-left: -50px }} @top-right {{ content: '{Text(200)}' }}")).Should().Be("50 0 12 100, 62 0 638 100");

        // The box in the middle has all there is, and no more; each of the others is as wide as what its margin hangs.
        Write(Place($"@top-left {{ content: 'aa'; margin-left: -50px }} @top-center {{ content: '{Words(2, 9)}' }} @top-right {{ content: 'aa'; margin-right: -50px }}"))
            .Should().Be("50 0 50 100, 100 0 600 100, 700 0 50 100");

        // A band alone has all of the side and what it is hung out by, whatever its text: shorter than that, as long, or none.
        foreach (var length in (ReadOnlySpan<int>)[0, 15, 16, 17])
        {
            Write(Place($"@top-center {{ content: '{Text(length)}'; margin: 0 -48px }}")).Should().Be("52 0 696 100");
        }

        foreach (var length in (ReadOnlySpan<int>)[7, 8, 9])
        {
            Write(Place($"@top-left {{ content: '{Text(length)}'; margin: 0 -24px }} @top-right {{ content: '' }}")).Should().Be("76 0 648 100, 700 0 0 100");
        }

        Write(Place("@top-center { content: '' }")).Should().Be("100 0 600 100");
        Write(Place("@top-center { content: ''; padding: 0 50px; margin: 0 -50px }")).Should().Be("50 0 700 100");

        // Three boxes that are all hung out share by what they hold, the one in the middle being over the others by its margins alone.
        Write(Place("@top-left { content: 'aa'; margin-left: -50px } @top-center { content: 'aa'; margin: 0 -50px } @top-right { content: 'aa'; margin-right: -50px }"))
            .Should().Be("50 0 279.3 100, 279.3 0 241.3 100, 470.7 0 279.3 100");

        // Nor is what hangs out taken from what a box in the middle with more than there is for it has.
        Write(Place($"@top-left {{ content: 'aa'; margin-left: -100px }} @top-center {{ content: '{Words(12, 10)}' }} @top-right {{ content: 'aa'; margin-right: -100px }}"))
            .Should().Be("0 0 100 100, 100 0 600 100, 700 0 100 100");

        // One given a width holds that.
        Write(Place("@top-left { content: 'aa'; width: 200px; margin-left: -300px } @top-center { content: 'aa'; margin: 0 -50px }"))
            .Should().Be("-200 0 200 100, 384 0 32 100");
        Write(Place("@top-center { content: 'aa'; margin: 0 -50px }")).Should().Be("50 0 700 100");
        Write(Place($"@top-center {{ content: '{Text(40)}'; margin: 0 -50px }}")).Should().Be("50 0 700 100");
        Write(Place("@top-left { content: '' } @top-center { content: 'aa'; margin: 0 -50px }")).Should().Be("100 0 0 100, 50 0 700 100");
        Write(Place("@top-left { content: '' } @top-right { content: 'aa'; margin: 0 -50px }")).Should().Be("100 0 0 100, 50 0 700 100");
        Write(Place("@top-left { content: 'aa'; margin: 0 -50px } @top-right { content: '' }")).Should().Be("50 0 700 100, 700 0 0 100");
    }

    [Theory]
    [InlineData("min-content", 54)]
    [InlineData("max-content", 114)]
    [InlineData("fit-content", 114)]
    [InlineData("fit-content(60px)", 60)]
    [InlineData("fit-content(10px)", 54)]
    [InlineData("fit-content; padding: 0 250px", 600)]
    [InlineData("10px; padding: 0 10%", 130)]
    [InlineData("50%", 300)]
    [InlineData("calc(50% - 10px)", 290)]
    public void A_width_may_be_that_of_the_content_or_a_share_of_the_side(string width, double expected) =>
        Place($"@top-left {{ content: '{Words(2, 9)}'; width: {width} }}").Single().BorderBox.Width.Should().Be(expected);

    /// <summary>
    /// The widths are shared again with the most, then with the least, in place of those that pass them (section 5.3.2.3). Chromium holds to neither where the
    /// width is <c>auto</c>; WeasyPrint does.
    /// </summary>
    [Fact]
    public void The_most_and_the_least_are_held_to()
    {
        Write(Place($"@top-left {{ content: '{Text(30)}'; max-width: 100px }} @top-right {{ content: 'aaaaa' }}")).Should().Be("100 0 100 100, 200 0 500 100");
        Write(Place($"@top-left {{ content: 'aaaaa'; min-width: 400px }} @top-right {{ content: '{Text(30)}' }}")).Should().Be("100 0 400 100, 500 0 200 100");
        Write(Place($"@top-left {{ content: 'a' }} @top-center {{ content: '{Text(30)}'; max-width: 100px }} @top-right {{ content: 'a' }}"))
            .Should().Be("100 0 250 100, 350 0 100 100, 450 0 250 100");
        Write(Place($"@top-left {{ content: 'a' }} @top-center {{ content: 'a' }} @top-right {{ content: 'a'; max-width: 50px }}"))
            .Should().Be("100 0 283 100, 383 0 34 100, 650 0 50 100");

        // One that passes its own once another is held is held as well, and the least is stronger than the most.
        Write(Place($"@top-left {{ content: '{Text(50)}'; max-width: 100px }} @top-right {{ content: 'a'; max-width: 200px }}")).Should().Be("100 0 100 100, 500 0 200 100");
        Write(Place("@top-left { content: 'a'; max-width: 100px; min-width: 150px } @top-right { content: 'a' }")).Should().Be("100 0 150 100, 250 0 450 100");
        Write(Place("@top-left { content: 'a'; min-width: 400px } @top-right { content: 'a'; min-width: 250px }")).Should().Be("100 0 400 100, 450 0 250 100");
        Write(Place("@top-left { content: 'a' } @top-center { content: 'a'; min-width: 400px } @top-right { content: 'a' }"))
            .Should().Be("100 0 100 100, 200 0 400 100, 600 0 100 100");

        // Nothing is the least a width may be: margins that leave less have the sharing done again.
        Write(Place("@top-left { content: 'aa'; margin: 0 350px } @top-right { content: 'aa' }")).Should().Be("450 0 0 100, 700 0 0 100");
        Write(Place("@top-left { content: 'a'; width: 300px; max-width: 100px }")).Should().Be("100 0 100 100");
    }

    /// <summary>Across the margin, what is not given is what is left (section 5.3.3): on the outside, the margin gives way.</summary>
    [Theory]
    [InlineData("top-left", "", "0 100")]
    [InlineData("top-left", "height: 30px", "70 30")]
    [InlineData("top-left", "height: 30px; margin: 10px 0", "60 30")]
    [InlineData("top-left", "height: 30px; margin: auto 0", "35 30")]
    [InlineData("top-left", "height: 30px; margin: auto 0 10px", "60 30")]
    [InlineData("top-left", "height: 30px; margin: 10px 0 auto", "10 30")]
    [InlineData("top-left", "margin: 10px 0", "10 80")]
    [InlineData("top-left", "margin: auto 0", "0 100")]
    [InlineData("top-left", "margin: auto 0 10px", "0 90")]
    [InlineData("top-left", "height: 130px; margin: auto 0", "-30 130")]
    [InlineData("top-left", "height: 100px; margin: auto 0", "0 100")]
    [InlineData("top-left", "height: 130px; margin: auto 0 10px", "-40 130")]
    [InlineData("top-left", "margin: 80px 0", "20 0")]
    [InlineData("top-left", "min-height: 150px", "-50 150")]
    [InlineData("top-left", "max-height: 20px", "80 20")]
    [InlineData("top-left", "max-height: 20px; margin: auto 0", "40 20")]
    [InlineData("top-left", "max-height: 20px; min-height: 40px; margin: auto 0", "30 40")]
    [InlineData("top-left", "height: 50%; margin: 10%", "40 50")]
    [InlineData("top-left", "height: 20px; padding: 10%", "60 40")]
    [InlineData("top-left", "height: min-content", "89 11")]
    [InlineData("top-left", "height: 30px; padding: 5px; border: 1px solid", "58 42")]
    [InlineData("bottom-left", "", "900 100")]
    [InlineData("bottom-left", "height: 30px", "900 30")]
    [InlineData("bottom-left", "height: 30px; margin: 10px 0", "910 30")]
    [InlineData("bottom-left", "height: 130px; margin: auto 0", "900 130")]
    [InlineData("bottom-left", "margin: 80px 0", "980 0")]
    public void A_box_fills_the_margin_it_is_in(string box, string declarations, string expected) =>
        Write(Place($"@{box} {{ content: 'aaaaa'; {declarations} }}").Single().BorderBox with { Left = 0, Width = 0 })[2..].Replace(" 0 ", " ", StringComparison.Ordinal).Should().Be(expected);

    /// <summary>On the left and on the right, the heights are shared and the widths fill (section 5.3.2.5). A height is the same with every break taken.</summary>
    [Fact]
    public void The_sides_are_as_the_top_and_the_bottom_turned()
    {
        Write(Place("@left-top { content: 'a' } @left-middle { content: 'a' } @left-bottom { content: 'a' }"))
            .Should().Be("0 633.3 100 266.7, 0 366.7 100 266.7, 0 100 100 266.7");
        Write(Place("@right-top { content: 'a' } @right-middle { content: 'a' } @right-bottom { content: 'a' }"))
            .Should().Be("700 100 100 266.7, 700 366.7 100 266.7, 700 633.3 100 266.7");
        Write(Place($"@left-top {{ content: 'a' }} @left-bottom {{ content: '{Words(5, 9)}' }}")).Should().Be("0 233.3 100 666.7, 0 100 100 133.3");
        Write(Place("@left-top { content: 'a'; width: 30px } @left-middle { content: 'a'; width: 30px; margin: 0 10px 0 auto } @left-bottom { content: 'a'; width: 30px; margin: 0 auto }"))
            .Should().Be("35 633.3 30 266.7, 60 366.7 30 266.7, 70 100 30 266.7");
        Write(Place("@right-top { content: 'a'; width: 30px; height: 50px } @right-bottom { content: 'aaaaa'; width: min-content; height: min-content }"))
            .Should().Be("700 100 30 50, 700 889 30 11");
        Write(Place($"@left-top {{ content: '{Words(5, 9)}'; max-height: 300px }} @left-bottom {{ content: 'a' }}")).Should().Be("0 400 100 500, 0 100 100 300");
    }

    [Fact]
    public void A_corner_fills_both_of_its_margins()
    {
        Write(Place(
            "@top-left-corner { content: 'a'; width: 50px; height: 40px } @top-right-corner { content: 'a'; margin: 10% } @bottom-right-corner { content: 'a'; width: 130px; height: 20px } @bottom-left-corner { content: 'a' }"))
            .Should().Be("50 60 50 40, 710 10 80 80, 700 900 130 20, 0 900 100 100");
        Write(Place("@top-left-corner { content: 'a' } @bottom-right-corner { content: 'a' }", "size: 800px 1000px; margin: 10px 20px 30px 40px;")).Should().Be("0 0 40 10, 780 970 20 30");
    }

    /// <summary>The border and the padding of the page are beside its margins, not in them.</summary>
    [Fact]
    public void The_side_is_that_of_the_border_of_the_page()
    {
        Write(Place("@top-left { content: 'a' } @left-top { content: 'a' }", $"{Sheet} border: 20px solid; padding: 10px;")).Should().Be("100 0 600 100, 0 100 100 800");

        // A page whose content goes past its sheet has no margin for a box, which is then on the edge of the content.
        Write(Place("@top-left { content: 'a' }", "size: 800px 1000px; margin: -20px;")).Should().Be("-20 -20 840 0");
    }

    /// <summary>Whatever they hold, three boxes along a side are where they are to be, and take it all where nothing else is asked for.</summary>
    [Fact]
    public void Boxes_along_a_side_keep_to_their_places()
    {
        var length = Gen.Choose(0, 120);

        Prop.ForAll(
            Gen.Three(Gen.Two(length)).ToArbitrary(),
            sides =>
            {
                var ((a, x), (b, y), (c, z)) = sides;
                var boxes = Place($"@top-left {{ content: '{Words(1 + (x % 7), a)}' }} @top-center {{ content: '{Words(1 + (y % 7), b)}' }} @top-right {{ content: '{Words(1 + (z % 7), c)}' }}");
                var (left, middle, right) = (boxes[0].BorderBox, boxes[1].BorderBox, boxes[2].BorderBox);

                left.Left.Should().Be(100);
                (middle.Left + (middle.Width / 2)).Should().BeApproximately(400, 1e-6);
                (right.Left + right.Width).Should().BeApproximately(700, 1e-6);
                (left.Width + middle.Width + right.Width).Should().BeApproximately(600, 1e-6);
                boxes.Should().OnlyContain(box => box.BorderBox.Width >= 0);
            }).QuickCheckThrowOnFailure();
    }

    /// <summary>A text whose characters are all as wide, cut at its spaces.</summary>
    private sealed class FixedText : IPageMarginContents
    {
        private const double Character = 6;
        private const double Line = 11;

        public (double Least, double Most) WidthsOf(in PageMarginStyle box)
        {
            var words = WordsOf(box);

            return (words.Max(word => word.Length) * Character, (words.Sum(word => word.Length) + words.Length - 1) * Character);
        }

        public double HeightOf(in PageMarginStyle box, double width)
        {
            var (lines, left) = (1, width);

            foreach (var word in WordsOf(box))
            {
                if (word.Length * Character > left && left < width)
                {
                    (lines, left) = (lines + 1, width);
                }

                left -= (word.Length + 1) * Character;
            }

            return lines * Line;
        }

        private static string[] WordsOf(in PageMarginStyle box) => box.Style.ValueOf("content").Trim('"').Split(' ');
    }
}
