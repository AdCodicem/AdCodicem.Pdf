using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Text.Lines;
using AdCodicem.Pdf.Hyphenation;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>Where the words of a text that asks for it are cut, in lines some letters wide: a hyphen that the lines write is there as <c>~</c>. A letter is 8 pixels wide, and so is the hyphen.</summary>
public sealed class HyphenatedLineTests
{
    private static ListedHyphenator Known => new("en", "hy-phen-ation", "ab-bot", "ab-botx", "over-flow-ing", "be-e\u0301-be", "tr-uth", "aa-aa-aa-aa-aa-aa", "l'ab-bot", "l\u2019ab-bot", "l'a-b");

    [Theory]
    [InlineData("width: 64px", "ab hyphenation", "ab hy~|phen~|ation")]
    [InlineData("width: 72px", "ab hyphenation", "ab hy~|phenation")]
    [InlineData("width: 90px", "ab hyphenation ab", "ab hyphen~|ation ab")]
    [InlineData("width: 100px", "hyphenation xxxxxxxx", "hyphenation|xxxxxxxx")]
    [InlineData("width: 30px; overflow-wrap: anywhere", "hyphenation", "hy~|phe|n~|ati|on")]
    [InlineData("width: 400px", "ab hyphenation ab", "ab hyphenation ab")]
    [InlineData("width: 70px", "hyphenation", "hyphen~|ation")]
    [InlineData("width: 70px", "«hyphenation», ab", "«hyphen~|ation»,|ab")]
    [InlineData("width: 70px", "ab hyphenation\u00A0ab", "ab hy~|phen~|ation\u00A0ab")]
    [InlineData("width: 70px", "HYPHENATION", "HYPHEN~|ATION")]
    [InlineData("width: 70px; text-transform: uppercase", "hyphenation", "HYPHEN~|ATION")]
    [InlineData("width: 60px", "ab abbot", "ab ab~|bot")]
    [InlineData("width: 40px", "l'abbot", "l'ab~|bot")]
    [InlineData("width: 40px", "l\u2019abbot", "l\u2019ab~|bot")]
    [InlineData("width: 40px", "'abbot'", "'ab~|bot'")]
    [InlineData("width: 40px", "''abbotx''", "''ab~|botx''")]
    [InlineData("width: 40px; hyphenate-limit-chars: 1 4 1", "l'abbot", "l'abbot")]
    [InlineData("width: 40px; hyphenate-limit-chars: 1 3 1", "l'abbot", "l'ab~|bot")]
    [InlineData("width: 40px; hyphenate-limit-chars: 7 1 1", "l'abbot", "l'abbot")]
    [InlineData("width: 24px", "abbot", "ab~|bot")]
    [InlineData("width: 23px", "abbot", "abbot")]
    public void A_word_is_cut_where_the_line_has_room_for_no_more_of_it(string style, string text, string lines) => Break(style, text).Should().Be(lines);

    /// <summary>What a word may be cut by is as the style has it, or the words around it.</summary>
    [Theory]
    [InlineData("hyphens: manual", "hyphenation", "hyphenation")]
    [InlineData("hyphens: none", "hyphenation", "hyphenation")]
    [InlineData("white-space: nowrap", "hyphenation", "hyphenation")]
    [InlineData("hyphens: auto", "hyphen\u00ADation", "hyphen~|ation")]
    [InlineData("width: 30px", "hyphena\u00ADtion", "hyphena~|tion")]
    [InlineData("width: 30px", "hy\u00ADphenation", "hy~|phenation")]
    [InlineData("hyphenate-character: '='", "hyphenation", "hyphen~|ation")]
    [InlineData("overflow-wrap: anywhere", "hyphenation", "hyphen~|ation")]
    [InlineData("overflow-wrap: anywhere", "hyphenations", "hyphenat|ions")]
    [InlineData("hyphenate-limit-chars: 12", "hyphenation", "hyphenation")]
    [InlineData("hyphenate-limit-chars: 11", "hyphenation", "hyphen~|ation")]
    [InlineData("hyphenate-limit-chars: auto 3", "hyphenation", "hyphen~|ation")]
    [InlineData("hyphenate-limit-chars: auto 7", "hyphenation", "hyphenation")]
    [InlineData("hyphenate-limit-chars: auto auto 6", "hyphenation", "hy~|phenation")]
    [InlineData("hyphenate-limit-chars: auto 2 5", "hyphenation", "hyphen~|ation")]
    [InlineData("width: 20px", "be\u0301be", "be\u0301be")]
    [InlineData("width: 24px; hyphenate-limit-chars: 4", "bee\u0301be", "be~|e\u0301be")]
    [InlineData("width: 32px; hyphenate-limit-chars: 1 3 2", "bee\u0301be", "bee\u0301~|be")]
    public void The_style_says_which_words_are_cut(string style, string text, string lines) => Break("width: 70px; " + style, text).Should().Be(lines);

    [Theory]
    [InlineData("no-limit", "hy~|phen~|ation|ab~|botx")]
    [InlineData("2", "hy~|phen~|ation|ab~|botx")]
    [InlineData("1", "hy~|phenation|ab~|botx")]
    [InlineData("0", "hyphenation|abbotx")]
    public void Lines_one_after_the_other_end_with_a_hyphen_no_more_than_the_style_says(string most, string lines)
    {
        Break($"width: 47px; hyphenate-limit-lines: {most}", "hyphenation abbotx").Should().Be(lines);

        // The soft hyphens that are not drawn are in the text all the same.
        Break($"width: 47px; hyphenate-limit-lines: {most}", "hy\u00ADphen\u00ADation ab\u00ADbotx").Replace("~", string.Empty, StringComparison.Ordinal).Should().Be(lines.Replace("~", string.Empty, StringComparison.Ordinal));
    }

    /// <summary>A word goes through the inline boxes it is in, each of which says what it is cut by.</summary>
    [Theory]
    [InlineData("hy<b>phen</b>ation", "hyphen~|ation")]
    [InlineData("hy<b id=a style='padding: 0 10px'>phen</b>ation", "hy~|phen~|ation")]
    [InlineData("hyphe<b>nation</b>", "hyphen~|ation")]
    [InlineData("hy<b style='hyphens: manual'>phenation</b>", "hy~|phenation")]
    [InlineData("hy<b style='white-space: nowrap'>phen</b>ation", "hyphen~|ation")]
    [InlineData("<b style='hyphens: manual'>hy<i style='hyphens: auto'>phen</i>ation</b>", "hyphenation")]
    [InlineData("<b style='hyphens: manual'>hyphen</b><i style='hyphens: manual'>ation</i>", "hyphen~|ation")]
    [InlineData("hyphen<b></b><i></i>ation", "hyphen~|ation")]
    [InlineData("hyphen<img style='width: 1px'>ation", "hyphen#|ation")]
    public void A_word_in_several_boxes_is_one(string text, string lines) => Break("width: 70px", text).Should().Be(lines);

    /// <summary>What a line before was ended by is not taken for what the next is: neither the word, where a character that is none of it comes after, nor the hyphen.</summary>
    [Theory]
    [InlineData("width: 40px", "hyphenation<b lang=xx>\u00A0</b>", "hy~|phen~|ation\u00A0")]
    [InlineData("width: 60px", "hyphenation <b style=\"hyphenate-character: '=='\">hyphenation</b>", "hyphen~|ation|hy~|phen~|ation")]
    public void Each_line_is_cut_by_what_is_on_it(string style, string text, string lines) => Break(style, text).Should().Be(lines);

    /// <summary>The shortest line counts each part of a word, and the longest the whole of it.</summary>
    [Theory]
    [InlineData("", 40)]
    [InlineData("hyphens: manual", 88)]
    [InlineData("hyphenate-limit-lines: 1", 72)]
    [InlineData("overflow-wrap: anywhere", 8)]
    [InlineData("overflow-wrap: anywhere; hyphenate-limit-chars: 1 1 1", 8)]
    public void The_least_width_is_that_of_the_widest_part(string style, double width)
    {
        using var bench = new LineBench(hyphenator: Known);
        var content = ContentOf($"<div lang=en style=\"font-family: 'Liberation Mono'; font-size: 13.33px; hyphens: auto; {style}\">hyphenation</div>");

        var sizes = bench.Lines.Measure(content, null, bench.Boxes);

        sizes.Least.Pixels.Should().BeApproximately(width, 0.5);
        sizes.Most.Pixels.Should().BeApproximately(88, 0.5);
    }

    /// <summary>A place where a line ends with no hyphen is none for a word to be cut at, however many times it is answered.</summary>
    [Fact]
    public void A_letter_on_its_own_takes_no_hyphen()
    {
        using var bench = new LineBench(hyphenator: new GivenHyphenator(1, 1, 1));

        bench.Lines.Measure(ContentOf(BodyOf("overflow-wrap: anywhere; hyphenate-limit-chars: 1 1 1", "ab")), null, bench.Boxes).Least.Pixels.Should().BeApproximately(8, 0.5);
    }

    /// <summary>A line starts within a word on a page that goes on from another, and its lines before it count.</summary>
    [Fact]
    public void A_page_goes_on_within_a_word()
    {
        using var bench = new LineBench(hyphenator: Known);
        var content = ContentOf(BodyOf("width: 50px; hyphenate-limit-lines: 2", "hyphenation aaaaaaaaaaaa"));
        var around = new ContainingBlock(LayoutUnit.Of(50), null);
        var lines = bench.Lines.LayOut(content, default, around, bench.Boxes).ToList();

        for (var line = 0; line < lines.Count - 1; line++)
        {
            bench.Lines.LayOut(content, ((LineFragment)lines[line].Line).Next, around, bench.Boxes).Select(Written).Should().Equal(lines.Skip(line + 1).Select(Written));
        }

        lines.Select(Written).Should().Equal("hy~", "phen~", "ation", "aaaa~", "aaaa~", "aaaa");

        static string Written(PlacedLine line) => LineBench.TextOf(line.Line).TrimEnd(' ').Replace('\u00AD', '~');
    }

    /// <summary>A ligature that the end of a line parts is two letters there, and the part of a word with its hyphen is no wider than the line.</summary>
    [Fact]
    public void A_line_cut_within_a_word_is_no_wider_than_it_may_be()
    {
        using var bench = new LineBench(hyphenator: new ListedHyphenator("en", "AV-AV-AV-AV", "of-f-ice"));

        foreach (var word in (string[])["AVAVAVAV", "office"])
        {
            for (var width = 30d; width < 90; width += 0.25)
            {
                foreach (var line in bench.LinesIn(FormattableString.Invariant($"<div lang=en style=\"hyphens: auto; width: {width}px\">{word} {word} {word}</div>")))
                {
                    if (LineBench.TextOf(line.Fragment).Contains('\u00AD', StringComparison.Ordinal))
                    {
                        line.Fragment.Width.Pixels.Should().BeLessThanOrEqualTo(width + (2d / 64));
                    }
                }
            }
        }
    }

    /// <summary>A soft hyphen that may not be used is between two letters as any others are.</summary>
    [Theory]
    [InlineData("anywhere", "abcde|fghij|k")]
    [InlineData("break-word", "abcde|fghij|k")]
    [InlineData("normal", "abcdefghijk")]
    public void A_line_too_long_is_cut_where_its_hyphen_is_refused(string wrap, string lines) =>
        Break($"width: 40px; overflow-wrap: {wrap}; hyphenate-limit-lines: 0", "abcde\u00ADfghijk").Replace("~", string.Empty, StringComparison.Ordinal).Should().Be(lines);

    [Fact]
    public void A_balanced_text_is_cut_as_its_lines_are() =>
        Break("width: 90px; text-wrap: balance", "ab hyphenation ab").Should().Be("ab hyphen~|ation ab");

    /// <summary>A text balanced has as many lines as it would else, those that may not end with a hyphen counted as they are.</summary>
    [Fact]
    public void A_balanced_text_has_no_more_lines_for_the_hyphens_it_is_refused()
    {
        for (var width = 40; width < 240; width += 4)
        {
            string LinesOf(string wrap) => Break($"width: {width}px; hyphenate-limit-lines: 1; text-wrap: {wrap}", "hyphenation abbotx overflowing hyphenation overflowing abbotx");

            LinesOf("balance").Split('|').Should().HaveSameCount(LinesOf("wrap").Split('|'), "the width is {0}", width);
        }
    }

    /// <summary>A word is found from any of its characters, and is not one where a soft hyphen is beside it, or it is too long.</summary>
    [Theory]
    [InlineData("ab cde f", 4, 3, 6, true)]
    [InlineData("ab cde f", 5, 3, 6, true)]
    [InlineData("ab cde f", 2, 2, 2, false)]
    [InlineData("ab\u00ADcde", 4, 3, 6, false)]
    [InlineData("cde\u00ADab", 1, 0, 3, false)]
    [InlineData("a\U0001D400b", 2, 0, 4, true)]
    [InlineData("l'ab", 1, 0, 4, true)]
    [InlineData("'ab'", 1, 1, 3, true)]
    public void A_word_is_letters_side_by_side(string text, int at, int start, int end, bool isWord) =>
        (WordHyphens.TryFind(text, at, out var from, out var to), from, to).Should().Be((isWord, start, end));

    /// <summary>Half of a character is none, and has nothing before it to be read with; an attribute cannot write it.</summary>
    [Fact]
    public void A_word_is_not_looked_for_before_the_text() => WordHyphens.TryFind("\uDC00ab", 0, out _, out _).Should().BeFalse();

    [Fact]
    public void A_word_has_128_characters_at_most()
    {
        for (var at = 0; at < 129; at++)
        {
            WordHyphens.TryFind(new string('a', 129), at, out _, out _).Should().BeFalse();
            WordHyphens.TryFind(new string('a', 128), Math.Min(at, 127), out _, out _).Should().BeTrue();
        }
    }

    /// <summary>A word is looked for over 256 characters.</summary>
    [Theory]
    [InlineData(150, 2)]
    [InlineData(245, 2)]
    [InlineData(246, 1)]
    public void A_word_far_behind_is_not_looked_for(int before, int lines) =>
        Break($"width: {(before * 8) + 70}px", new string('1', before) + "hyphenation").Split('|').Should().HaveCount(lines);

    /// <summary>A word is asked for once however many places of it are tried, and one that is too long never.</summary>
    [Fact]
    public void A_word_too_long_to_be_one_is_not_cut()
    {
        var hyphenator = Known;
        using var bench = new LineBench(hyphenator: hyphenator);
        string[] words = [new('a', WordHyphens.LongestWord + 1), $"ab{new string('\u0301', 2 * WordHyphens.LongestWord)}bot", new('a', 5000), string.Join('\u00A0', Enumerable.Repeat("hyphenation", 200))];

        foreach (var word in words)
        {
            bench.LinesIn(BodyOf("width: 70px", word)).Should().HaveCount(1);
        }

        hyphenator.Asked.Should().BeEmpty();
        bench.LinesIn(BodyOf("width: 70px", new string('a', WordHyphens.LongestWord))).Should().HaveCount(1);
        bench.LinesIn(BodyOf("width: 50px", "hyphenation")).Should().HaveCount(3);
        hyphenator.Asked.Should().Equal(new string('a', WordHyphens.LongestWord), "hyphenation");
    }

    /// <summary>Whatever a hyphenator answers, a line goes on, and ends between two characters.</summary>
    [Theory]
    [InlineData(-1, -1)]
    [InlineData(-2, 1)]
    [InlineData(0, 1)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 3)]
    [InlineData(7, 1)]
    [InlineData(8, 1)]
    [InlineData(int.MinValue, 1)]
    [InlineData(int.MaxValue, 1)]
    [InlineData(1, int.MaxValue)]
    [InlineData(6, int.MinValue)]
    public void A_hyphenator_that_answers_wrong_harms_nothing(int place, int count)
    {
        using var bench = new LineBench(hyphenator: new WrongHyphenator(place, count));

        foreach (var (width, limits) in (ReadOnlySpan<(int, string)>)[(20, "1 1 1"), (50, "0 0 0"), (70, "auto"), (90, "0 0 0"), (112, "0 0 0"), (120, "0 0 0")])
        {
            foreach (var text in (string[])["e\u0301a\U0001D400bcd", "abcd\u00A0hyphenat\u00A0abcd", "ab\u00A0hyphenat"])
            {
                var lines = bench.TextsIn(BodyOf($"width: {width}px; hyphenate-limit-chars: {limits}", text));
                string.Concat(lines).Replace("\u00AD", string.Empty, StringComparison.Ordinal).Should().Be(text);
                lines.Should().NotContain(static line => line.EndsWith("\u00A0\u00AD", StringComparison.Ordinal) || line.StartsWith('\u00A0'));
            }
        }
    }

    [Theory]
    [InlineData(new[] { 6, 2 }, new[] { 2, 6 })]
    [InlineData(new[] { 11, 10, 1, 0 }, new[] { 1, 10 })]
    [InlineData(new[] { int.MaxValue, -1, 3, int.MinValue, 12 }, new[] { 3 })]
    [InlineData(new[] { 0, 11 }, new int[0])]
    [InlineData(new[] { 11, 12 }, new int[0])]
    [InlineData(new int[0], new int[0])]
    public void What_a_hyphenator_answers_is_put_in_order_and_held_to_the_word(int[] answered, int[] kept)
    {
        var hyphens = new WordHyphens(new GivenHyphenator(answered), new Rendering.RenderFindings(1));

        hyphens.PlacesIn("hyphenation", "en").ToArray().Should().Equal(kept);
        hyphens.PlacesIn("hyphenation", "en").ToArray().Should().Equal(kept, "it is the word asked for last");
    }

    [Theory]
    [InlineData(70, "hyphen~|ation")]
    [InlineData(50, "hy~|phen~|ation")]
    public void A_word_is_cut_as_late_as_there_is_room_for_in_whatever_order_its_places_are_answered(int width, string expected)
    {
        using var bench = new LineBench(hyphenator: new GivenHyphenator(6, 2));

        string.Join("|", bench.TextsIn(BodyOf($"width: {width}px", "hyphenation"))).Replace('\u00AD', '~').Should().Be(expected);
    }

    [Theory]
    [InlineData("fr", "The hyphenator does not know the language fr*")]
    [InlineData("", "*does not say what language*")]
    [InlineData("not a tag", "*does not say what language*")]
    [InlineData("aaaaaaaa-aaaaaaaa-aaaaaaaa-aaaaa-bc", "*aaaaa-bc: its words*")]
    [InlineData("aaaaaaaa-aaaaaaaa-aaaaaaaa-aaaaaa-bc", "*does not say what language*")]
    [InlineData("aaaaaaaa-aaaaaaaa-aaaaaaaa-aaaaaaaa-a", "*does not say what language*")]
    public void A_language_that_is_not_known_is_said_once(string language, string message)
    {
        using var bench = new LineBench(hyphenator: Known);
        var body = BodyOf("width: 70px", "hyphenation hyphenation").Replace("lang=en", $"lang='{language}'", StringComparison.Ordinal);

        bench.TextsIn(body + body + BodyOf("width: 70px", "hyphenation")).Should().HaveCount(6);

        bench.Findings.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Code = PdfDiagnosticCode.TextHyphenationUnavailable, Severity = PdfDiagnosticSeverity.Information, Count = 1 });
        bench.Findings[0].Message.Should().Match(message);
    }

    /// <summary>A language is said as soon as a word of it does not fit, were it the first letter of the line.</summary>
    [Fact]
    public void A_language_is_said_for_a_word_of_one_letter()
    {
        using var bench = new LineBench(hyphenator: Known);

        bench.TextsIn(BodyOf("width: 1px", "a b").Replace("lang=en", "lang=xx", StringComparison.Ordinal)).Should().HaveCount(2);

        bench.Findings.Should().ContainSingle();
    }

    [Fact]
    public void A_region_of_a_language_is_cut_as_it_is_and_a_text_that_fits_asks_nothing()
    {
        using var bench = new LineBench(hyphenator: Known);

        bench.TextsIn(BodyOf("width: 70px", "hyphenation").Replace("lang=en", "lang=en-GB", StringComparison.Ordinal)).Should().HaveCount(2);
        bench.TextsIn(BodyOf("width: 200px", "hyphenation").Replace("lang=en", "lang=fr", StringComparison.Ordinal)).Should().HaveCount(1);
        bench.Findings.Should().BeEmpty();
    }

    [Fact]
    public void Options_with_no_hyphenator_are_said_and_those_that_want_none_are_not()
    {
        using var none = new LineBench();
        using var nothing = new LineBench(hyphenator: PdfRenderOptions.CreateBuilder().HyphenateNothing().Build().Hyphenator);

        none.TextsIn(BodyOf("width: 70px", "hyphenation hyphen\u00ADation")).Should().HaveCount(3);
        nothing.TextsIn(BodyOf("width: 70px", "hyphenation hyphen\u00ADation")).Should().HaveCount(3);

        none.Findings.Should().ContainSingle().Which.Message.Should().Contain("name no hyphenator");
        nothing.Findings.Should().BeEmpty();
    }

    [Fact]
    public void What_is_kept_of_languages_is_bounded()
    {
        var findings = new Rendering.RenderFindings(1);
        var hyphens = new WordHyphens(Known, findings);

        for (var language = 0; language <= WordHyphens.MostKept; language++)
        {
            hyphens.PlacesIn("hyphenation", FormattableString.Invariant($"fr-{language}")).IsEmpty.Should().BeTrue();
        }

        hyphens.Kept.Should().Be(1);
        hyphens.PlacesIn("hyphenation", "en").ToArray().Should().Equal(2, 6);
    }

    public static TheoryData<string, string, string> Hostile => new()
    {
        { "words without end", "width: 20px", new string('a', 200_000) },
        { "words as long as they may be", "width: 20px", string.Concat(Enumerable.Repeat(new string('a', WordHyphens.LongestWord) + " ", 1_500)) },
        { "words as long as they may be with no space", "width: 20px; overflow-wrap: anywhere", string.Concat(Enumerable.Repeat(new string('a', WordHyphens.LongestWord) + "\u00A0", 1_500)) },
        { "no word at all", "width: 20px; overflow-wrap: anywhere", new string('1', 200_000) },
        { "apostrophes", "width: 20px; overflow-wrap: anywhere", string.Concat(Enumerable.Repeat("a'", 100_000)) },
        { "letters that take no room", "width: 20px; letter-spacing: -8px", string.Concat(Enumerable.Repeat("abcdef ", 30_000)) },
        { "boxes around each letter", "width: 40px", string.Concat(Enumerable.Repeat("<i>a</i>", 30_000)) },
        { "letters to spread on one line", "width: 9000000px; text-align-last: justify; text-justify: inter-character", string.Concat(Enumerable.Repeat("ab ", 70_000)) },
        { "letters to spread on many", "width: 50px; text-align: justify; text-justify: inter-character", string.Concat(Enumerable.Repeat("ab ", 70_000)) },
    };

    [Theory]
    [MemberData(nameof(Hostile))]
    public void A_text_made_to_be_slow_is_cut_and_spread_in_time(string what, string style, string text)
    {
        using var bench = new LineBench(hyphenator: new EverywhereHyphenator());
        var content = ContentOf(BodyOf(style, text));
        var width = LayoutUnit.Of(double.Parse(style.Split("width: ")[1].Split("px")[0], System.Globalization.CultureInfo.InvariantCulture));
        var before = ThreadCpuTime.Used;

        bench.Lines.LayOut(content, default, new ContainingBlock(width, null), bench.Boxes).Count().Should().BePositive();
        bench.Lines.Measure(content, null, bench.Boxes);

        (ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(10), what);
    }

    private static string BodyOf(string style, string text) => $"<div lang=en style=\"font-family: 'Liberation Mono'; font-size: 13.33px; hyphens: auto; {style}\">{text}</div>";

    private static string Break(string style, string text)
    {
        using var bench = new LineBench(hyphenator: Known);

        return string.Join("|", bench.TextsIn(BodyOf(style, text))).Replace('\u00AD', '~');
    }

    private static InlineContent ContentOf(string body)
    {
        var box = new LayoutBench().Build(LayoutBench.Parse("<!doctype html>" + body))!;

        while (((BlockBox)box).Content.Value is BlockChildren children)
        {
            box = children.Single();
        }

        return (InlineContent)((BlockBox)box).Content.Value!;
    }

    private sealed class EverywhereHyphenator : IPdfHyphenator
    {
        public bool Supports(Content.PdfLanguage language) => true;

        public int Hyphenate(ReadOnlySpan<char> word, Content.PdfLanguage language, Span<int> positions)
        {
            for (var place = 1; place < word.Length; place++)
            {
                positions[place - 1] = place;
            }

            return word.Length - 1;
        }
    }

    private sealed class GivenHyphenator(params int[] places) : IPdfHyphenator
    {
        public bool Supports(Content.PdfLanguage language) => true;

        public int Hyphenate(ReadOnlySpan<char> word, Content.PdfLanguage language, Span<int> positions)
        {
            places.CopyTo(positions);

            return places.Length;
        }
    }

    private sealed class WrongHyphenator(int place, int count) : IPdfHyphenator
    {
        public bool Supports(Content.PdfLanguage language) => true;

        public int Hyphenate(ReadOnlySpan<char> word, Content.PdfLanguage language, Span<int> positions)
        {
            positions.Fill(place);

            return count;
        }
    }
}
