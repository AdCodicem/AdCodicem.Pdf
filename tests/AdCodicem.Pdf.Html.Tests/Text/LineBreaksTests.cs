using System.Text;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Tests;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>Where the lines of a text may end, as CSS Text 3 has it. What a middle dot marks was compared with what Chromium 159 does.</summary>
public class LineBreaksTests
{
    private static readonly LineBreakStyle Japanese = new(IsChineseOrJapanese: true);

    [Theory]
    [InlineData("23/Jan/2024 http://a.b/c?d=e&f=1", "23/Jan/2024 ·http://a.b/c?·d=e&f=1")]
    [InlineData("!important a!b a|b", "!important ·a!b ·a|b")]
    [InlineData("/&!(|漢", "/·&!·(|·漢")]
    [InlineData("-13 x-13 3-4 2024-01-15 (0)1-2", "-13 ·x-·13 ·3-·4 ·2024-·01-·15 ·(0)1-·2")]
    [InlineData("(a)-1 a\u0301-1 --1", "(a)-1 ·a\u0301-·1 ·--1")]
    [InlineData("FR76 3000-6000 1,234 n° 12 €5 5€ 5 €", "FR76 ·3000-·6000 ·1,234 ·n° ·12 ·€5 ·5€ ·5 ·€")]
    [InlineData("l’eau «\u202Fbonjour\u202F» “a” b", "l’eau ·«\u202Fbonjour\u202F» ·“a” ·b")]
    [InlineData("a\u00A0b a\u202Fb a\u2011b a\u2060-\u2060b", "a\u00A0b ·a\u202Fb ·a\u2011b ·a\u2060-\u2060b")]
    [InlineData("漢字、仮名。ー々あっ", "漢·字、·仮·名。ー々·あっ")]
    [InlineData("한국어 말", "한·국·어 ·말")]
    [InlineData("a\nb\r\nc\u2028d\u0085e\vf\r", "a\n¶b\r\n¶c\u2028¶d\u0085¶e\v¶f\r")]
    [InlineData("🇫🇷🇧🇪 👩‍👩‍👧👍🏽", "🇫🇷·🇧🇪 ·👩‍👩‍👧·👍🏽")]
    public void A_line_ends_as_it_does_in_a_browser(string text, string expected) => Breaks.Show(text).Should().Be(expected);

    /// <summary>LB13 to LB17: Chromium ends a line after any space, these too.</summary>
    [Theory]
    [InlineData("( |漢", "( |·漢")]
    [InlineData("a ! b )", "a ! ·b )")]
    [InlineData("(\u00AB \u00AB a", "(\u00AB \u00AB a")]
    public void A_space_ends_no_line_beside_the_sign_that_goes_with_what_is_past_it(string text, string expected) => Breaks.Show(text).Should().Be(expected);

    [Theory]
    [InlineData("a\uFFFCb (\uFFFC).", "a·\uFFFC·b ·(·\uFFFC·).")]
    [InlineData("a\u00A0\uFFFC\u00A0b", "a\u00A0·\uFFFC·\u00A0b")]
    [InlineData("a\u202F\uFFFC\u202Fb \u2060\uFFFC\u2060b", "a\u202F\uFFFC\u202Fb \u2060\uFFFC\u2060b")]
    [InlineData("\uFFFC\uFFFC \uFFFC\n", "\uFFFC·\uFFFC ·\uFFFC\n")]
    [InlineData("\u200D\uFFFC\u200Da", "\u200D\uFFFC\u200Da")]
    public void A_line_may_end_on_each_side_of_a_box_but_beside_what_keeps_it(string text, string expected) => Breaks.Show(text).Should().Be(expected);

    [Theory]
    [InlineData("漢\u200B字ab\u200Bcd", "漢\u200B·字ab\u200B·cd")]
    [InlineData("(\u200B)a \u200B b", "(\u200B·)a \u200B ·b")]
    public void A_line_may_end_at_a_wbr_whatever_keeps_the_letters(string text, string expected) =>
        Breaks.Show(text, new LineBreakStyle(WordBreak.KeepAll)).Should().Be(expected);

    [Theory]
    [InlineData(nameof(WordBreak.Normal), false, "ex\u00AD⁃am\u00AD⁃ple")]
    [InlineData(nameof(WordBreak.KeepAll), false, "ex\u00AD⁃am\u00AD⁃ple")]
    [InlineData(nameof(WordBreak.Normal), true, "ex\u00ADam\u00ADple")]
    [InlineData(nameof(WordBreak.BreakAll), false, "e·x\u00AD⁃a·m\u00AD⁃p·l·e")]
    public void A_word_is_cut_at_its_soft_hyphens_unless_the_style_says_no(string word, bool ignoresSoftHyphens, string expected) =>
        Breaks.Show("ex\u00ADam\u00ADple", new LineBreakStyle(Enum.Parse<WordBreak>(word), IgnoresSoftHyphens: ignoresSoftHyphens)).Should().Be(expected);

    [Fact]
    public void A_soft_hyphen_ignored_leaves_what_is_around_it_as_it_is()
    {
        var style = new LineBreakStyle(IgnoresSoftHyphens: true);

        Breaks.Show("漢\u00AD字", style).Should().Be("漢\u00AD·字");
        Breaks.Show("\u00ADa", style).Should().Be("\u00ADa");
        Breaks.Show("a\u00AD b").Should().Be("a\u00AD ·b");
    }

    [Theory]
    [InlineData("ab12.5漢(ab)-c", "a·b·1·2.·5·漢·(a·b)-·c")]
    [InlineData("אב 'a' ก\u0301ข", "א·ב ·'a' ·ก\u0301·ข")]
    [InlineData("e\u0301e a/b", "e\u0301·e ·a/·b")]
    public void Break_all_parts_any_two_letters_and_leaves_signs(string text, string expected) => Breaks.Show(text, new LineBreakStyle(WordBreak.BreakAll)).Should().Be(expected);

    [Theory]
    [InlineData("漢字abc12かな、です人々は", "漢字abc12かな、·です人々は")]
    [InlineData("한국어 말", "한국어 ·말")]
    [InlineData("ᄀᆞ가👍漢a-漢 ?漢", "ᄀᆞ가👍漢a-·漢 ?·漢")]
    [InlineData("ไทย漢", "ไ·ท·ย漢")]
    [InlineData("漢\uFFFC字", "漢·\uFFFC·字")]
    public void Keep_all_parts_no_two_letters(string text, string expected) => Breaks.Show(text, new LineBreakStyle(WordBreak.KeepAll)).Should().Be(expected);

    [Theory]
    [InlineData("ไทย abcไ", "ไ·ท·ย ·abcไ")]
    [InlineData("ក្ក ကြက္က ក", "ក្ក ·ကြ·က္က ·ក")]
    public void A_script_whose_words_need_a_dictionary_is_parted_between_any_two_characters(string text, string expected)
    {
        Breaks.Show(text).Should().Be(expected);
        Breaks.Show(text, new LineBreakStyle(WordBreak.BreakAll)).Replace("a·b·c·", "abc", StringComparison.Ordinal).Should().Be(expected);
    }

    /// <summary>A tone of skin stays with a hand, with what may be an emoji one day, and with the sign of a currency (UAX #14, LB23a and LB30b).</summary>
    [Theory]
    [InlineData("\U0001F44B\U0001F3FB")]
    [InlineData("$\U0001F3FB")]
    [InlineData("\U0001F8FF\U0001F3FB")]
    public void A_tone_of_skin_stays_with_what_it_is_the_tone_of(string expected) => Breaks.Show(expected, new LineBreakStyle()).Should().Be(expected);

    [Theory]
    [InlineData(nameof(LineStrictness.Strict), false, "漢ー々あっ〜あ・い……漢％５％￥５！漢‐字–")]
    [InlineData(nameof(LineStrictness.Normal), false, "漢ー々·あっ〜·あ・·い……·漢％·５％·￥５！·漢‐·字–")]
    [InlineData(nameof(LineStrictness.Normal), true, "漢ー々·あっ·〜·あ・·い……·漢％·５％·￥５！·漢‐·字–")]
    [InlineData(nameof(LineStrictness.Loose), false, "漢·ー·々·あ·っ〜·あ・·い…·…·漢％·５％·￥５！·漢·‐·字·–")]
    [InlineData(nameof(LineStrictness.Loose), true, "漢·ー·々·あ·っ·〜·あ·・·い…·…·漢·％·５·％·￥·５·！·漢·‐·字·–")]
    public void The_strictness_says_which_signs_start_a_line(string strictness, bool isChineseOrJapanese, string expected)
    {
        var style = new LineBreakStyle(Strictness: Enum.Parse<LineStrictness>(strictness), IsChineseOrJapanese: isChineseOrJapanese);

        if (style.Strictness == LineStrictness.Strict)
        {
            // Strict is Unicode's own, and no writing system changes it.
            expected = Breaks.Show(expected);
            Breaks.Show("漢ー々あっ〜あ・い……漢％５％￥５！漢‐字–", style with { IsChineseOrJapanese = true }).Should().Be(expected);
        }

        Breaks.Show("漢ー々あっ〜あ・い……漢％５％￥５！漢‐字–", style).Should().Be(expected);
    }

    [Theory]
    [InlineData("\u3005\u303B\u309D\u309E\u30FD\u30FE", false, "漢·{0}")]
    [InlineData("\u30FB\uFF1A\uFF1B\uFF65\u203C\u2047\u2048\u2049\uFF01\uFF1F\u301C\u30A0\uFF05\uFFE0\u00B0\u2030", true, "漢·{0}")]
    [InlineData("\uFFE1\uFFE5\u00B1", true, "{0}·漢")]
    public void The_loosest_rules_let_each_of_these_end_or_start_a_line(string signs, bool isForChineseAndJapanese, string shape)
    {
        foreach (var sign in signs)
        {
            var text = shape.Replace("·", string.Empty, StringComparison.Ordinal).Replace("{0}", sign.ToString(), StringComparison.Ordinal);
            var parted = shape.Replace("{0}", sign.ToString(), StringComparison.Ordinal);

            Breaks.Show(text, Japanese with { Strictness = LineStrictness.Loose }).Should().Be(parted);
            Breaks.Show(text, new LineBreakStyle(Strictness: LineStrictness.Loose)).Should().Be(isForChineseAndJapanese ? text : parted);
            Breaks.Show(text, Japanese with { Strictness = LineStrictness.Strict }).Should().Be(text);
        }
    }

    [Fact]
    public void A_hyphen_starts_a_line_after_an_ideograph_alone_under_the_loosest_rules()
    {
        var loose = new LineBreakStyle(Strictness: LineStrictness.Loose);

        Breaks.Show("a‐b漢–", loose).Should().Be("a‐·b·漢·–");
        Breaks.Show("a‐b", loose with { Word = WordBreak.BreakAll }).Should().Be("a·‐·b");
        Breaks.Show("々–漢っ–漢", loose).Should().Be("々–·漢·っ–·漢", "a sign that the looser rules let start a line is no ideograph for all that");
        Breaks.Show("漢っ％漢々％", loose).Should().Be("漢·っ·％·漢·々·％");
        Breaks.Show("漢\u058A", loose).Should().Be("漢\u058A");
    }

    [Theory]
    [InlineData("20°C 100€ 5±1", "20·°C ·100€ ·5±·1")]
    [InlineData("漢％字 ￥漢 ￥(1 ￥、", "漢·％·字 ·￥·漢 ·￥·(1 ·￥、")]
    [InlineData("\u00B4％ (％) $5%", "\u00B4％ ·(％) ·$5%")]
    public void The_loosest_rules_part_a_sign_from_its_number_on_one_side(string text, string expected) =>
        Breaks.Show(text, Japanese with { Strictness = LineStrictness.Loose }).Should().Be(expected);

    [Fact]
    public void Break_all_takes_no_break_away()
    {
        Breaks.Show("a .5").Should().Be("a ·.5");
        Breaks.Show("a .5", new LineBreakStyle(WordBreak.BreakAll)).Should().Be("a ·.·5");
    }

    [Fact]
    public void A_line_may_end_after_any_character_where_the_style_says_anywhere()
    {
        var anywhere = new LineBreakStyle(Strictness: LineStrictness.Anywhere);

        Breaks.Show("a\u00A0b\u2060(e\u0301 \u00AD", anywhere).Should().Be("a·\u00A0·b·\u2060·(·e\u0301· ·\u00AD");
        Breaks.Show("a\r\nb\n\n", anywhere).Should().Be("a\r\n¶b\n¶\n");
        Breaks.Show("👩‍👩‍👧ab", anywhere).Should().Be("👩‍👩‍👧·a·b");
    }

    [Fact]
    public void Each_part_of_a_text_ends_lines_by_its_own_style()
    {
        LineBreakStyle[] styles = [default, new(WordBreak.BreakAll), new(Strictness: LineStrictness.Anywhere)];

        Breaks.Show("abcd\u00A0ef", new LineBreakRun(2, styles[0]), new LineBreakRun(2, styles[2]), new LineBreakRun(4, styles[1]), new LineBreakRun(7, styles[2]))
            .Should().Be("ab·c·d\u00A0·e·f");
        Breaks.Show("abcd", new LineBreakRun(1, styles[0]), new LineBreakRun(2, styles[1])).Should().Be("a·b·c·d");
        Breaks.Show("漢\u3099字", new LineBreakRun(1, styles[2]), new LineBreakRun(3, styles[0])).Should().Be("漢\u3099·字", "a mark has the style of its letter");
        Breaks.Show("漢字 a", []).Should().Be("漢·字 ·a");
    }

    [Fact]
    public void What_else_ends_a_line_is_said_apart()
    {
        Breaks.Find("e\u0301x -\n").Should().Equal(LineBreakKind.None, LineBreakKind.Emergency, LineBreakKind.Emergency, LineBreakKind.Opportunity, LineBreakKind.Emergency, LineBreakKind.Forced);
        Breaks.Find("😀\u00A0").Should().Equal(LineBreakKind.None, LineBreakKind.Emergency, LineBreakKind.Forced);
        Breaks.Find("\uD83D\uDE00\uD83D").Should().Equal(LineBreakKind.None, LineBreakKind.Opportunity, LineBreakKind.Forced);
        Breaks.Find(string.Empty).Should().BeEmpty();
    }

    [Fact]
    public void What_was_found_for_another_text_is_written_over_as_far_as_the_text_goes()
    {
        var breaks = new LineBreakKind[4];
        breaks.AsSpan().Fill(LineBreakKind.Hyphen);

        LineBreaks.Find("e\u0301a", [], breaks);

        breaks.Should().Equal(LineBreakKind.None, LineBreakKind.Emergency, LineBreakKind.Forced, LineBreakKind.Hyphen);
    }

    [Fact]
    public void Any_text_ends_its_lines_between_clusters_and_every_cluster_s_end_is_known()
    {
        string[] parts =
        [
            "a", "1", " ", "\n", "\r", "\u00A0", "\u200B", "\u200D", "\u0301", "\u00AD", "-", "/", "(", ")", "«", "»", "\"", ".", "漢", "、", "っ", "％", "$", "가", "ᄀ", "ᅡ", "ᆨ",
            "א", "ไ", "្", "ក", "😀", "🏽", "🇫", "\uFFFC", "\u2060", "क", "्", "ᬅ", "◌", "\uD83D", "\uDE00", "—", "…",
        ];
        var styles =
            from word in Gen.Elements(WordBreak.Normal, WordBreak.BreakAll, WordBreak.KeepAll)
            from strictness in Gen.Elements(LineStrictness.Normal, LineStrictness.Loose, LineStrictness.Strict, LineStrictness.Anywhere)
            from flags in Gen.Choose(0, 3)
            select new LineBreakStyle(word, strictness, (flags & 1) != 0, (flags & 2) != 0);
        var cases =
            from text in Gen.Elements(parts).ArrayOf()
            where text.Length > 0
            from style in styles
            select (Text: string.Concat(text), Style: style);

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(5_000), Prop.ForAll(cases.ToArbitrary(), row =>
        {
            var breaks = Breaks.Find(row.Text, row.Style);
            var boundaries = new GraphemeBoundaries();
            var at = 0;

            foreach (var rune in row.Text.EnumerateRunes())
            {
                // A lone surrogate is read as the character that stands for it, which ends a cluster as it does, unless a mark follows.
                var isStart = boundaries.StartsWith(rune == Rune.ReplacementChar ? row.Text[at] : rune.Value);

                if (at > 0 && isStart != (breaks[at - 1] != LineBreakKind.None))
                {
                    return false;
                }

                at += rune.Utf16SequenceLength;
            }

            return breaks[^1] == LineBreakKind.Forced;
        }));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("\u0301")]
    [InlineData(" ")]
    [InlineData("\"")]
    [InlineData("« ")]
    [InlineData("$(.")]
    [InlineData("\"\u0301\u0301\u0301")]
    [InlineData("🇫")]
    [InlineData("👩‍")]
    [InlineData("क्")]
    [InlineData("ᬅ᭄")]
    [InlineData("1.")]
    [InlineData("\n")]
    public void A_text_of_any_kind_costs_what_its_length_does_and_allocates_nothing_for_a_character(string part)
    {
        var text = new StringBuilder().Insert(0, part, 4_000_000 / part.Length).ToString();
        var breaks = new LineBreakKind[text.Length];
        ReadOnlySpan<LineBreakRun> runs = [new(text.Length, default)];
        LineBreaks.Find(part, runs, breaks);
        var (allocated, used) = (GC.GetAllocatedBytesForCurrentThread(), ThreadCpuTime.Used);

        LineBreaks.Find(text, runs, breaks);

        var (time, bytes) = (ThreadCpuTime.Used - used, GC.GetAllocatedBytesForCurrentThread() - allocated);
        // What the runtime counts besides, as it compiles the loop again while it runs, is a few kilobytes at most.
        bytes.Should().BeLessThan(64 << 10);
        time.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }
}
