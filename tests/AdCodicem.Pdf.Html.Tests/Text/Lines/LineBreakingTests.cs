using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>Where the lines of a text end. What is expected is what Chromium has, in the same fonts.</summary>
public sealed class LineBreakingTests
{
    [Theory]
    [InlineData("width: 60px", "one two three four", "one two|three|four")]
    [InlineData("width: 1px", "one two", "one|two")]
    [InlineData("width: 60px; white-space: nowrap", "one two three four", "one two three four")]
    [InlineData("width: 60px; white-space: pre", "one  two\nthree four", "one  two|three four")]
    [InlineData("width: 60px; white-space: pre-line", "one  two\nthree four", "one two|three|four")]
    [InlineData("width: 48px; white-space: pre-wrap", "one two  three", "one|two|three")]
    [InlineData("width: 52px; white-space: pre-wrap", "one two  three", "one two|three")]
    [InlineData("width: 48px; white-space: break-spaces", "one two    three", "one |two    |three")]
    [InlineData("width: 56px; white-space: break-spaces", "one two    three", "one two |   three")]
    [InlineData("width: 56px; white-space: break-spaces", "one two ", "one two ")]
    [InlineData("width: 1px; white-space: pre-wrap", "a\n\nb", "a||b")]
    [InlineData("width: 60px", "one <b>two</b><i>three</i> four", "one|twothree|four")]
    [InlineData("width: 60px", "one two<br>three<br><br>four", "one two|three||four")]
    [InlineData("width: 60px", "one two<br>", "one two")]
    public void A_line_ends_as_late_as_its_width_lets_it(string style, string text, string lines) => LineBench.Break($"<div style=\"{style}\">{text}</div>").Should().Be(lines);

    [Theory]
    [InlineData("", "unbreakable", "unbreakable")]
    [InlineData("overflow-wrap: break-word", "unbreakable", "unbr|eaka|ble")]
    [InlineData("overflow-wrap: anywhere", "unbreakable", "unbr|eaka|ble")]
    [InlineData("word-break: break-word", "unbreakable", "unbr|eaka|ble")]
    [InlineData("word-break: break-all", "a unbreakable", "a un|brea|kabl|e")]
    [InlineData("overflow-wrap: anywhere", "a unbreakable", "a|unbr|eaka|ble")]
    [InlineData("overflow-wrap: anywhere; white-space: nowrap", "unbreakable", "unbreakable")]
    [InlineData("line-break: anywhere", "a unbreakable", "a un|brea|kabl|e")]
    public void A_word_too_long_for_its_line_is_cut_where_its_style_lets_it(string style, string text, string lines) => LineBench.Break($"<div style=\"width: 32px; {style}\">{text}</div>").Should().Be(lines);

    /// <summary>A space that a zero width space takes away takes with it the end of a line it allowed, and the other allows its own.</summary>
    [Fact]
    public void A_space_that_is_taken_away_allows_nothing() =>
        LineBench.Break("<div style=\"width: 1px\"><span style=\"white-space: nowrap\">a </span>\n\u200Bbc</div>").Should().Be("a\u200B|bc");

    /// <summary>A carriage return, which HTML has where it is written as a reference alone, is a space (CSS Text 3, section 4).</summary>
    [Theory]
    [InlineData("<div>a</div>&#13;\n<div>b</div>&#13;\n<div>c</div>", "a|b|c")]
    [InlineData("<p>&#13;&#10;</p>", "")]
    [InlineData("<div style=\"width: 47px\">foo bar&#13;&#10;bazar</div>", "foo bar|bazar")]
    [InlineData("<div style=\"white-space: pre\">foo&#13;bar</div>", "foo bar")]
    [InlineData("<div style=\"white-space-collapse: preserve-spaces\">foo&#13;bar</div>", "foo bar")]
    public void A_carriage_return_is_a_space(string body, string lines) => LineBench.Break(body).Should().Be(lines);

    /// <summary>A part of a text between two blocks in an inline box is in that box from its start to its end.</summary>
    [Fact]
    public void A_text_between_blocks_in_a_box_has_its_lines() => LineBench.Break("<span>x<div>b</div>y<div>c</div>z</span>").Should().Be("x|b|y|c|z");

    /// <summary>Other ends of a line end it in any style, and take no room (CSS Text 3, section 5.1).</summary>
    [Theory]
    [InlineData("\u2028")]
    [InlineData("\u2029")]
    [InlineData("\v")]
    [InlineData("\u0085")]
    public void A_line_ends_at_each_sign_of_its_end(string end)
    {
        using var bench = new LineBench();
        var lines = bench.LinesIn($"<div style=\"width: 100px; text-align: right; text-indent: 9px each-line\">foo{end}foo</div>");

        lines.Should().HaveCount(2);
        lines.Select(static line => (line.Left, LineBench.TextOf(line.Fragment).TrimEnd('\v', '\u0085', '\u2028', '\u2029'))).Distinct().Should().HaveCount(1);
    }

    /// <summary>A soft hyphen with no room for its hyphen is passed where the rest of the word has room; where nothing has, the line ends at the first. Each soft hyphen is written here as the hyphen it may be.</summary>
    [Theory]
    [InlineData("width: 26px", "foo&shy;l next", "foo-l|next")]
    [InlineData("width: 24px", "foo&shy;bar", "foo-|bar")]
    [InlineData("width: 26px", "foo&shy;i&shy;i&shy;bar", "foo-|i-i-|bar")]
    [InlineData("width: 31px; hyphenate-character: '----'", "foo&shy;i&shy;i", "foo-i-i")]
    [InlineData("width: 26px", "foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i foo&shy;i",
        "foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i|foo-i")]
    [InlineData("width: 24px", "foo&shy;l&shy;bar", "foo-|l-|bar")]
    [InlineData("width: 22px", "a foo&shy;l next", "a|foo-|l|next")]
    public void A_hyphen_needs_no_room_where_the_word_is_whole(string style, string text, string lines) => LineBench.Break($"<div style=\"{style}\">{text}</div>").Replace('\u2010', '-').Replace('\u00AD', '-').Should().Be(lines);

    /// <summary>The rules of a language and how strict they are. Chromium lets a small kana start a line but under the strict ones; CSS Text 3 does under the loose ones alone (section 5.3).</summary>
    [Theory]
    [InlineData("word-break: keep-all", "", "日本語日本語", "日本語日本語")]
    [InlineData("", "", "日本語日本語", "日本|語日|本語")]
    [InlineData("line-break: strict", "ja", "日本ァ日本", "日|本ァ|日本")]
    [InlineData("line-break: loose", "ja", "日本ァ日本", "日本|ァ日|本")]
    [InlineData("", "ja", "日本ァ日本", "日|本ァ|日本")]
    [InlineData("line-break: loose", "ja", "日本〜日本", "日本|〜日|本")]
    [InlineData("line-break: loose", "fr", "日本〜日本", "日|本〜|日本")]
    public void Lines_end_as_their_language_has_it(string style, string language, string text, string lines) => LineBench.Break($"<div lang=\"{language}\" style=\"width: 40px; {style}\">{text}</div>").Should().Be(lines);

    [Theory]
    [InlineData("", "super\u00ADcalifragilistic", "super\u00AD|califragilistic")]
    [InlineData("hyphens: none", "super\u00ADcalifragilistic", "super\u00ADcalifragilistic")]
    [InlineData("", "super\u00AD<b>cali</b>", "super\u00AD|cali")]
    [InlineData("width: 300px", "super\u00ADcalifragilistic", "super\u00ADcalifragilistic")]
    public void A_word_is_cut_at_its_soft_hyphen(string style, string text, string lines) => LineBench.Break($"<div style=\"width: 50px; {style}\">{text}</div>").Should().Be(lines);

    /// <summary>A reader of the document finds the soft hyphen of its source, whatever is drawn; and the line is as wide as what is drawn.</summary>
    [Theory]
    [InlineData("", 39.98)]
    [InlineData("letter-spacing: 1px", 44.98)]
    [InlineData("hyphenate-character: '='", 43.67)]
    [InlineData("hyphenate-character: ''", 34.66)]
    [InlineData("hyphenate-character: '---------------------------------'", 39.98)]
    public void A_cut_word_ends_with_a_hyphen_that_reads_as_a_soft_one(string style, double width)
    {
        using var bench = new LineBench();

        var line = bench.LinesIn($"<div style=\"width: 50px; {style}\">super\u00ADcalifragilistic</div>")[0];

        LineBench.TextOf(line.Fragment).TrimEnd('\u00AD').Should().Be("super");
        line.Fragment.Width.Pixels.Should().BeApproximately(width, 0.02);
    }

    /// <summary>A space that is between a text that wraps and one that does not is where its own style says.</summary>
    [Theory]
    [InlineData("aaaa <span style=\"white-space: nowrap\">bbbb cccc</span> dddd", "aaaa|bbbb cccc|dddd")]
    [InlineData("aaaa<span style=\"white-space: nowrap\"> bbbb cccc </span>dddd", "aaaa bbbb cccc dddd")]
    [InlineData("<span style=\"white-space: nowrap\">aaaa </span> bbbb", "aaaa|bbbb")]
    [InlineData("<span style=\"white-space: nowrap\">aaaa</span>-<span style=\"white-space: nowrap\">bbbb</span>", "aaaa-|bbbb")]
    public void A_text_that_does_not_wrap_may_be_among_others_that_do(string text, string lines) => LineBench.Break($"<div style=\"width: 50px\">{text}</div>").Should().Be(lines);

    [Theory]
    [InlineData("aaa<img style=\"width: 30px\">b", "aaa|#b")]
    [InlineData("a <img style=\"width: 30px\"> b", "a #|b")]
    [InlineData("a\u00A0<img style=\"width: 30px\">b", "a\u00A0#|b")]
    [InlineData("<img style=\"width: 30px\"><img style=\"width: 30px\">", "#|#")]
    [InlineData("<span style=\"white-space: nowrap\"><img style=\"width: 30px\"><img style=\"width: 30px\"></span>", "##")]
    public void A_line_may_end_on_either_side_of_a_box(string text, string lines) => LineBench.Break($"<div style=\"width: 42px\">{text}</div>").Should().Be(lines);

    /// <summary>What is around an inline box goes with its first letter and with its last.</summary>
    [Theory]
    [InlineData("one <span style=\"padding-left: 20px\">two</span>", "one|two")]
    [InlineData("one <span style=\"padding-right: 20px\">two</span>", "one|two")]
    [InlineData("one <span style=\"margin-left: -20px\">two</span> a", "one two a")]
    [InlineData("<span style=\"padding: 0 9px\">one two</span>", "one|two")]
    [InlineData("<span style=\"padding: 0 9px\">a b c</span>", "a b c")]
    [InlineData("<span style=\"padding: 0 8px; box-decoration-break: clone\">aa bb cc</span>", "aa bb|cc")]
    [InlineData("<span style=\"padding: 0 9px; box-decoration-break: clone\">aa bb cc</span>", "aa|bb|cc")]
    public void What_is_around_an_inline_box_takes_room(string text, string lines) => LineBench.Break($"<div style=\"width: 51px\">{text}</div>").Should().Be(lines);

    /// <summary>Three sizes: lines of at least a word, of all the text, of what a style with "anywhere" lets one have.</summary>
    [Theory]
    [InlineData("one two\u00A0three", "", 60.0, 87.1)]
    [InlineData("unbreakable", "overflow-wrap: break-word", 78.2, 78.2)]
    [InlineData("iii", "overflow-wrap: anywhere", 4.45, 13.34)]
    [InlineData("one two<br>three", "", 32.0, 50.7)]
    [InlineData("one two", "white-space: nowrap", 50.7, 50.7)]
    [InlineData("one <img style=\"width: 60px\">", "", 60, 87.1)]
    [InlineData("", "", 0, 0)]
    [InlineData("<span></span>", "", 0, 0)]
    public void The_least_and_the_most_a_text_is_wide(string text, string style, double least, double most)
    {
        using var bench = new LineBench();

        Width("min-content").Should().BeApproximately(least, 0.5);
        Width("max-content").Should().BeApproximately(most, 0.5);

        double Width(string width) => new LayoutBench().Build(LayoutBench.Parse($"<!doctype html><html><body style=\"margin: 0\"><div style=\"width: {width}; {style}\">{text}</div>")) is { } root
            ? bench.Boxes.LayOut(root, LayoutBench.Page).Fragment.Children[0].Fragment.Children[0].Fragment.Width.Pixels : 0;
    }

    /// <summary>A text in a box just as wide as it is stays on one line, whatever its letters come to.</summary>
    [Theory]
    [InlineData("AVAVAV To. Te Wa fi ffl office")]
    [InlineData("a <b>b</b> <i style=\"font-size: 13.3px\">c d e</i> f")]
    [InlineData("one two\u00ADthree")]
    [InlineData("1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20")]
    public void A_text_fits_in_its_own_width(string text)
    {
        foreach (var size in Enumerable.Range(20, 60))
        {
            LineBench.Break($"<div style=\"width: max-content; font-size: {size / 4.0}px\">{text}</div>").Should().NotContain("|");
        }
    }

    [Theory]
    [InlineData("text-indent: 30px", "one two three", 30, 0)]
    [InlineData("text-indent: 10%", "one two three", 7, 0)]
    [InlineData("width: max-content; text-indent: 10%", "one<br>two", 2.39, 0)]
    [InlineData("text-indent: -5px", "one two three", -5, 0)]
    [InlineData("text-indent: 30px hanging", "one two three", 0, 30)]
    [InlineData("text-indent: 30px", "one<br>two", 30, 0)]
    [InlineData("text-indent: 30px each-line", "one<br>two", 30, 30)]
    [InlineData("text-indent: 30px each-line hanging", "one<br>two", 0, 0)]
    public void The_first_line_is_set_in(string style, string text, double first, double second) =>
        LeftsOf($"<div style=\"width: 70px; {style}\">{text}</div>").Should().Equal(first, second);

    [Fact]
    public void A_text_after_a_block_is_no_first_line() => LeftsOf("<div style=\"text-indent: 30px\">one<p>two</p>three</div>").Should().Equal(30, 30, 0);

    [Theory]
    [InlineData("text-align: left", 0, 0)]
    [InlineData("text-align: -webkit-left", 0, 0)]
    [InlineData("text-align: start", 0, 0)]
    [InlineData("text-align: justify", 0, 0)]
    [InlineData("text-align: right", 14.28, 40)]
    [InlineData("text-align: end", 14.28, 40)]
    [InlineData("text-align: center", 7.14, 20)]
    [InlineData("text-align: -webkit-center", 7.14, 20)]
    [InlineData("text-align: -webkit-right", 14.28, 40)]
    [InlineData("text-align: end; direction: rtl", 0, 0)]
    [InlineData("direction: rtl", 14.28, 40)]
    [InlineData("text-align: left; text-align-last: right", 0, 40)]
    public void Lines_go_to_the_side_their_block_says(string style, double first, double second)
    {
        var lefts = LeftsOf($"<div style=\"width: 64px; {style}\">aaaaaaa two</div>");

        lefts.Should().HaveCount(2);
        lefts[0].Should().BeApproximately(first, 0.05);
        lefts[1].Should().BeApproximately(second, 0.05);
    }

    /// <summary>One that is longer than its block goes out at its end.</summary>
    [Theory]
    [InlineData("text-align: right", 0)]
    [InlineData("text-align: center", 0)]
    [InlineData("direction: rtl", -45.52)]
    public void A_line_too_long_starts_where_its_block_does(string style, double left) =>
        LeftsOf($"<div style=\"width: 30px; {style}\">abcdefghijk</div>").Single().Should().BeApproximately(left, 0.05);

    /// <summary>A space that is kept at the end of a line is not counted past the edge.</summary>
    [Fact]
    public void A_space_that_hangs_does_not_move_its_line() => LeftsOf("<div style=\"width: 32px; white-space: pre-wrap; text-align: right\">aaaa     b</div>")[0].Should().BeApproximately(32 - 28.42, 0.05);

    [Theory]
    [InlineData("tab-size: 4", "a\tb", 16)]
    [InlineData("", "a\tb", 32)]
    [InlineData("tab-size: 30px", "a\tb", 30)]
    [InlineData("tab-size: 0", "a\tb", 7.1)]
    [InlineData("tab-size: 8px", "a\tb", 16)]
    public void A_tab_goes_to_the_next_stop(string style, string text, double left)
    {
        using var bench = new LineBench();

        var line = bench.LinesIn($"<div style=\"white-space: pre; {style}\">{text}</div>").Single().Fragment;

        line.Children[^1].Left.Pixels.Should().BeApproximately(left, 0.05);
        LineBench.TextOf(line).Should().Be("a b");
    }

    /// <summary>What is kept of each style is let go past a thousand of them, and made again.</summary>
    [Fact]
    public void A_text_may_be_in_any_number_of_sizes()
    {
        var text = string.Concat(Enumerable.Range(0, 1100).Select(static i => $"<span style=\"font-size: {10 + (i / 100.0)}px\">a\t</span>"));

        LineBench.Break($"<div style=\"white-space: pre\">{text}</div>").Should().Be(string.Concat(Enumerable.Repeat("a ", 1100)));
    }

    [Theory]
    [InlineData("wrap", "one two three four|five")]
    [InlineData("balance", "one two three|four five")]
    public void The_lines_of_a_heading_may_be_about_as_long(string wrap, string lines) => LineBench.Break($"<div style=\"width: 120px; text-wrap: {wrap}\">one two three four five</div>").Should().Be(lines);

    /// <summary>A paragraph is not measured over and over.</summary>
    [Fact]
    public void A_text_of_many_lines_is_not_balanced()
    {
        var text = string.Join(' ', Enumerable.Repeat("one two three four five", 12));

        LineBench.Break($"<div style=\"width: 120px; text-wrap: balance\">{text}</div>").Should().Be(LineBench.Break($"<div style=\"width: 120px\">{text}</div>"));
        LineBench.Break("<div style=\"width: 20px; text-wrap: balance\">unbreakable a b</div>").Should().Be("unbreakable|a b");
        LineBench.Break("<div style=\"width: 200px; text-wrap: balance\">one</div>").Should().Be("one");
    }

    /// <summary>Ten lines are balanced at most, of a text whose glyphs are all kept.</summary>
    [Theory]
    [InlineData(10, 2, true)]
    [InlineData(11, 2, false)]
    [InlineData(3, 150, true)]
    [InlineData(3, 250, false)]
    public void A_text_of_few_lines_is_balanced(int lines, int letters, bool isBalanced)
    {
        // Each line has room for twenty words, and the last has one: where they are balanced, none has as many. A letter takes 8 pixels, and a space 4.
        var body = $"width: {20 * ((8 * letters) + 4)}px\">{string.Concat(Enumerable.Repeat(new string('n', letters) + " ", (20 * (lines - 1)) + 1))}</div>";

        var balanced = LineBench.Break($"<div style=\"text-wrap: balance; {body}");

        balanced.Split('|').Should().HaveCount(lines);
        (balanced != LineBench.Break($"<div style=\"{body}")).Should().Be(isBalanced);
    }

    [Theory]
    [InlineData("width: 60px; text-overflow: ellipsis; overflow: hidden; white-space: nowrap", "one two three", "one tw…")]
    [InlineData("width: 60px; text-overflow: clip; overflow: hidden; white-space: nowrap", "one two three", "one two three")]
    [InlineData("width: 60px; text-overflow: ellipsis; white-space: nowrap", "one two three", "one two three")]
    [InlineData("width: 60px; text-overflow: '--'; overflow: hidden; white-space: nowrap", "one two three", "one tw--")]
    [InlineData("font: 11px 'Liberation Mono'; width: 52.8px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap", "INV-2026", "INV-2026")]
    [InlineData("font: 13px 'Liberation Mono'; width: 78px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap", "0123456789", "0123456789")]
    [InlineData("width: 60px; text-overflow: clip ellipsis; overflow: hidden; white-space: nowrap", "one two three", "one tw…")]
    [InlineData("width: 60px; text-overflow: ''; overflow: hidden; white-space: nowrap", "one two three", "one two three")]
    [InlineData("width: 60px; text-overflow: '--------------------------------'; overflow: hidden; white-space: nowrap", "one two three", "o--------------------------------")]
    [InlineData("width: 60px; text-overflow: '---------------------------------'; overflow: hidden; white-space: nowrap", "one two three", "one tw…")]
    [InlineData("width: 20px; text-overflow: ellipsis; overflow: hidden; white-space: nowrap", "<b>one</b><i>two</i>", "o…")]
    [InlineData("width: 20px; text-overflow: ellipsis; overflow: hidden; white-space: nowrap", "<b><img style=\"width: 90px\"></b>", "#…")]
    [InlineData("width: 1px; text-overflow: ellipsis; overflow: hidden; white-space: nowrap", "one two three", "o…")]
    [InlineData("width: 200px; text-overflow: ellipsis; overflow: hidden; white-space: nowrap", "one two three", "one two three")]
    [InlineData("width: 20px; text-overflow: ellipsis; overflow: hidden", "a unbreakable b", "a|u…|b")]
    [InlineData("width: 60px; text-overflow: ellipsis; overflow: hidden; white-space: nowrap", "a<img style=\"width: 90px\">b", "a…")]
    public void A_line_cut_at_the_edge_says_so(string style, string text, string lines) => LineBench.Break($"<div style=\"{style}\">{text}</div>").Should().Be(lines);

    [Theory]
    [InlineData(1, "one tw…")]
    [InlineData(2, "one two|three…")]
    [InlineData(3, "one two|three|four five")]
    [InlineData(9, "one two|three|four five")]
    public void A_block_of_so_many_lines_says_what_it_leaves_out(int most, string lines) => LineBench.Break($"<div style=\"width: 62px; line-clamp: {most}\">one two three four five</div>").Should().Be(lines);

    /// <summary>An end of a line that ends the text leaves out nothing, and a line of a box without a text has no letter to keep.</summary>
    [Theory]
    [InlineData("line-clamp: 1", "a<br>", "a")]
    [InlineData("line-clamp: 1", "a<br><span></span>", "a")]
    [InlineData("line-clamp: 1", "a<br>b", "a\u2026")]
    [InlineData("width: 20px; text-overflow: ellipsis; overflow: hidden", "a<br><i style=\"padding: 20px\"></i>", "a|\u2026")]
    public void A_line_without_a_letter_is_cut_as_others_are(string style, string text, string lines) => LineBench.Break($"<div style=\"{style}\">{text}</div>").Should().Be(lines);

    private static List<double> LeftsOf(string body)
    {
        using var bench = new LineBench();

        return [.. bench.LinesIn(body).Select(static line => Math.Round((line.Left + (line.Fragment.Children is [var first, ..] ? first.Left : LayoutUnit.Zero)).Pixels, 2))];
    }
}
