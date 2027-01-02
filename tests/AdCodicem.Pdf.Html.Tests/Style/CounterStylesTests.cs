using System.Diagnostics;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;

namespace AdCodicem.Pdf.Html.Tests.Style;

public class CounterStylesTests
{
    private const string Abc = "symbols: a b c";

    /// <summary>What each style of the specification writes for some of its numbers, at the ends of its range above all.</summary>
    [Theory]
    [InlineData("decimal", "-2147483648 -1 0 2147483647", "-2147483648 -1 0 2147483647")]
    [InlineData("decimal-leading-zero", "-10 -1 0 9 10", "-10 -1 00 09 10")]
    [InlineData("lower-roman", "0 1 4 9 1994 3999 4000", "0 i iv ix mcmxciv mmmcmxcix 4000")]
    [InlineData("upper-roman", "-1 40 90 400 500", "-1 XL XC CD D")]
    [InlineData("lower-alpha", "0 1 26 27 702 703", "0 a z aa zz aaa")]
    [InlineData("lower-latin", "28", "ab")]
    [InlineData("upper-alpha", "26 2147483647", "Z FXSHRXW")]
    [InlineData("upper-latin", "52", "AZ")]
    [InlineData("lower-greek", "1 18 24 25", "α σ ω αα")]
    [InlineData("armenian", "0 1 9999 10000", "0 Ա ՔՋՂԹ 10000")]
    [InlineData("upper-armenian", "1994", "ՌՋՂԴ")]
    [InlineData("lower-armenian", "1994", "ռջղդ")]
    [InlineData("georgian", "1 19999 20000", "ა ჵჰშჟთ 20000")]
    [InlineData("hebrew", "1 15 16 17 19 115 999 10999 11000", "א טו טז יז יט קטו תתקצט י׳תתקצט 11000")]
    [InlineData("arabic-indic", "-10 907", "-١٠ ٩٠٧")]
    [InlineData("thai", "120", "๑๒๐")]
    [InlineData("khmer", "19", "១៩")]
    [InlineData("cambodian", "19", "១៩")]
    [InlineData("cjk-decimal", "-1 0 205", "-1 〇 二〇五")]
    [InlineData("cjk-earthly-branch", "0 1 12 13", "0 子 亥 13")]
    [InlineData("cjk-heavenly-stem", "1 10 11", "甲 癸 11")]
    [InlineData("hiragana", "1 48 49", "あ ん ああ")]
    [InlineData("hiragana-iroha", "1 47 48", "い す いい")]
    [InlineData("katakana", "1 48", "ア ン")]
    [InlineData("katakana-iroha", "1 47", "イ ス")]
    [InlineData("disc", "-3 1 2", "• • •")]
    [InlineData("circle", "1", "◦")]
    [InlineData("square", "1", "▪")]
    [InlineData("disclosure-open", "1", "▾")]
    [InlineData("disclosure-closed", "1", "▸")]
    [InlineData("japanese-informal", "0 10 101 1111 6001 9999 -3 10000", "〇 十 百一 千百十一 六千一 九千九百九十九 マイナス三 一〇〇〇〇")]
    [InlineData("japanese-formal", "0 10 1111", "零 壱拾 壱阡壱百壱拾壱")]
    [InlineData("korean-hangul-formal", "0 1111 10000", "영 일천일백일십일 10000")]
    [InlineData("korean-hanja-informal", "0 1111", "零 千百十一")]
    [InlineData("korean-hanja-formal", "1111", "壹仟壹百壹拾壹")]
    [InlineData("simp-chinese-informal", "0 10 19 20 100 101 110 111 1001 1010 6000 10000", "零 十 十九 二十 一百 一百零一 一百一十 一百一十一 一千零一 一千零一十 六千 一〇〇〇〇")]
    [InlineData("simp-chinese-formal", "-9999 11", "负玖仟玖佰玖拾玖 壹拾壹")]
    [InlineData("trad-chinese-informal", "-12 6001", "負十二 六千零一")]
    [InlineData("trad-chinese-formal", "6001", "陸仟零壹")]
    [InlineData("cjk-ideographic", "6001", "六千零一")]
    [InlineData("ethiopic-numeric", "0 1 2 10 11 100 101 200 1000 10000 10100 20000 78010092", "0 ፩ ፪ ፲ ፲፩ ፻ ፻፩ ፪፻ ፲፻ ፼ ፼፻ ፪፼ ፸፰፻፩፼፺፪")]
    public void Predefined_styles_write_numbers(string name, string values, string expected) => Write(string.Empty, name, values).Should().Be(expected);

    [Theory]
    [InlineData("system: cyclic; " + Abc, "-3 -2 -1 0 1 2 3 4", "c a b c a b c a")]
    [InlineData("system: fixed; " + Abc, "0 1 3 4", "0 a c 4")]
    [InlineData("system: fixed -1; " + Abc, "-2 -1 0 1 2", "-2 a b c 2")]
    [InlineData("system: symbolic; range: infinite infinite; " + Abc, "-4 0", "-aa 0")]
    [InlineData("system: alphabetic; range: infinite infinite; " + Abc, "-1 0", "-a 0")]
    [InlineData("system: fixed 2147483647; " + Abc, "2147483646 2147483647 -2147483648", "2147483646 a -2147483648")]
    [InlineData("system: symbolic; " + Abc, "-1 0 1 3 4 7", "-1 0 a c aa aaa")]
    [InlineData(Abc, "4", "aa")]
    [InlineData("system: alphabetic; " + Abc, "0 1 3 4 12 13", "0 a c aa cc aaa")]
    [InlineData("system: numeric; " + Abc, "0 1 2 3 9 -3", "a b c ba baa -ba")]
    [InlineData("system: additive; additive-symbols: 5 v, 1 i", "0 1 6 9", "0 i vi viiii")]
    [InlineData("system: additive; additive-symbols: v 5, i 1, z 0", "0 6", "z vi")]
    [InlineData("system: additive; additive-symbols: 3 c, 2 b", "1 2 3 4 5", "1 b c 4 cb")]
    [InlineData("system: additive; additive-symbols: 7 \"\", 1 i", "7 8 9", " i ii")]
    [InlineData("system: additive; additive-symbols: 1 x; range: infinite infinite", "-2 2", "-xx xx")]
    public void Each_system_writes_numbers(string declarations, string values, string expected) => Write($"@counter-style mine {{ {declarations} }}", "mine", values).Should().Be(expected);

    [Theory]
    [InlineData("negative: '(' ')'; range: infinite infinite", "-4 4", "(aa) aa")]
    [InlineData("negative: m; range: infinite infinite", "-1", "ma")]
    [InlineData("negative: '(' ')' ']'; range: infinite infinite", "-1", "-a")]
    [InlineData("range: 2 3, 5 infinite", "1 2 3 4 5", "1 b c 4 bb")]
    [InlineData("range: 5 infinite, infinite -2, 2 3, 3 4", "-3 -2 -1 2 4 5", "-c -b -1 b aa bb")]
    [InlineData("range: 1 10, 2 3, 12 12", "5 11 12", "bb 11 cccc")]
    [InlineData("range: 3 2", "1", "a")]
    [InlineData("range: 3 2; range: 2 2; range: wrong", "1 2", "1 b")]
    [InlineData("range: auto", "0 1", "0 a")]
    [InlineData("pad: 3 '0'; range: infinite infinite", "1 4 -1 10", "00a 0aa -0a aaaa")]
    [InlineData("pad: '0' 3; negative: '((' '))'; range: infinite infinite", "-1 1", "((a)) 00a")]
    [InlineData("pad: 5 '0'; negative: '(' '))'; range: infinite infinite", "-1", "(0a))")]
    [InlineData("pad: 3 'xy'", "1", "xyxya")]
    [InlineData("pad: 3 ''", "1", "a")]
    [InlineData("pad: -1 '0'", "1", "a")]
    [InlineData("pad: 0 '0'", "1", "a")]
    [InlineData("fallback: lower-roman; range: 1 1", "2", "ii")]
    [InlineData("fallback: none; range: 1 1", "2", "2")]
    [InlineData("fallback: other; range: 1 1", "2", "2")]
    public void Descriptors_change_what_is_written(string declarations, string values, string expected) =>
        Write($"@counter-style mine {{ system: symbolic; {Abc}; {declarations} }}", "mine", values).Should().Be(expected);

    /// <summary>A letter with its accents is one character to a reader, and so is a letter of two code units.</summary>
    [Fact]
    public void What_a_number_is_made_longer_with_counts_characters() =>
        Write("@counter-style mine { system: numeric; symbols: 'e\u0301' '\U0001D7CF'; pad: 3 '.' }", "mine", "0 1 2").Should().Be("..e\u0301 ..\U0001D7CF .\U0001D7CFe\u0301");

    [Theory]
    [InlineData("system: extends lower-roman; suffix: ')'", "4 4000", "iv 4000", "", ")")]
    [InlineData("system: extends Lower-Roman; prefix: '('; range: 1 3", "3 4", "iii 4", "(", ". ")]
    [InlineData("system: extends decimal-leading-zero; negative: '−'", "-1 5", "−1 05", "", ". ")]
    [InlineData("system: extends cjk-decimal; fallback: upper-roman", "-5 5", "-5 五", "", "、")]
    [InlineData("system: extends trad-chinese-formal; range: auto", "-9999 10000", "負玖仟玖佰玖拾玖 一〇〇〇〇", "", "、")]
    [InlineData("system: extends trad-chinese-formal; range: infinite infinite; fallback: decimal", "0 10000", "零 10000", "", "、")]
    [InlineData("system: extends nothing-of-that-name", "5", "5", "", ". ")]
    [InlineData("system: extends mine", "5", "5", "", ". ")]
    [InlineData("system: extends japanese-formal; range: auto", "10000", "九阡壱阡", "", "、")]
    public void A_style_has_what_it_does_not_say_from_the_one_it_extends(string declarations, string values, string expected, string prefix, string suffix)
    {
        var css = $"@counter-style mine {{ {declarations} }}";
        var style = Of(css).Of("mine");

        // The additive system of a longhand style goes on past its range: what it writes then is of no use, and is what was asked for.
        Write(css, "mine", values).Should().Be(expected);
        (style.Prefix, style.Suffix).Should().Be((prefix, suffix));
    }

    /// <summary>Those in the circle are taken to extend decimal, and keep what they say; one that leads to it extends the one it names.</summary>
    [Fact]
    public void Styles_that_extend_each_other_in_a_circle_extend_decimal()
    {
        var styles = Of("""
            @counter-style a { system: extends b; prefix: 'a' }
            @counter-style b { system: extends c; suffix: 'b' }
            @counter-style c { system: extends a; negative: 'c' }
            @counter-style d { system: extends b; prefix: 'd' }
            """);

        Say("d").Should().Be("d|b|-5");
        Say("a").Should().Be("a|. |-5");
        Say("b").Should().Be("|b|-5");
        Say("c").Should().Be("|. |c5");

        string Say(string name) => styles.Of(name) is var style ? $"{style.Prefix}|{style.Suffix}|{styles.Write(style, -5, out _)}" : "";
    }

    [Fact]
    public void Styles_that_fall_back_to_each_other_in_a_circle_end_at_decimal()
    {
        var styles = Of("""
            @counter-style a { system: fixed; symbols: x; fallback: b }
            @counter-style b { system: fixed 2; symbols: y; fallback: c }
            @counter-style c { system: fixed 3; symbols: z; fallback: a }
            """);
        int[] values = [1, 2, 3, 4];

        values.Select(value => $"{styles.Write(styles.Of("a"), value, out var tried)} {tried}").Should().Equal("x 1", "y 2", "z 3", "4 4");
    }

    [Theory]
    [InlineData("@counter-style decimal { symbols: a }", "decimal")]
    [InlineData("@counter-style Disc { symbols: a }", "disc")]
    [InlineData("@counter-style none { symbols: a }", "none")]
    [InlineData("@counter-style initial { symbols: a }", "initial")]
    [InlineData("@counter-style a b { symbols: a }", "a")]
    [InlineData("@counter-style 'a' { symbols: a }", "a")]
    [InlineData("@counter-style a { }", "a")]
    [InlineData("@counter-style a { system: cyclic }", "a")]
    [InlineData("@counter-style a { system: fixed; additive-symbols: 1 a }", "a")]
    [InlineData("@counter-style a { system: numeric; symbols: a }", "a")]
    [InlineData("@counter-style a { system: alphabetic; symbols: a }", "a")]
    [InlineData("@counter-style a { system: additive; symbols: a b }", "a")]
    [InlineData("@counter-style a { system: additive; additive-symbols: 1 a, 2 b }", "a")]
    [InlineData("@counter-style a { system: additive; additive-symbols: 1 a, 1 b }", "a")]
    [InlineData("@counter-style a { system: additive; additive-symbols: -1 a }", "a")]
    [InlineData("@counter-style a { system: extends b; symbols: a }", "a")]
    [InlineData("@counter-style a { system: extends b; additive-symbols: 1 a }", "a")]
    [InlineData("@counter-style a { system: extends none; additive-symbols: 1 a }", "a")]
    public void A_rule_that_is_not_valid_defines_nothing_and_is_reported(string css, string name)
    {
        var findings = new CssFindings();
        var styles = Of(css, findings);

        styles.Write(styles.Of(name), 1, out _).Should().Be(name == "disc" ? "•" : "1");
        findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssAtRuleUnsupported);
        findings.All[0].Message.Should().StartWith("An @counter-style was dropped: ");
    }

    [Theory]
    [InlineData("@counter-style a { system: fixed; system: wrong; symbols: x; symbols: 1 }", "x")]
    [InlineData("@counter-style a { symbols: x } @counter-style a { symbols: y }", "y")]
    [InlineData("@counter-style a { symbols: y } @counter-style a { symbols: }", "y")]
    [InlineData("@layer one { @counter-style a { symbols: x } } @layer two { @counter-style a { symbols: y } }", "y")]
    [InlineData("@layer two, one; @layer one { @counter-style a { symbols: y } } @layer two { @counter-style a { symbols: x } }", "y")]
    [InlineData("@counter-style a { symbols: y } @layer one { @counter-style a { symbols: x } }", "y")]
    [InlineData("@property --x { syntax: '*'; inherits: false } @counter-style a { symbols: y; unknown: 1; p { color: red } }", "y")]
    [InlineData("@counter-style a { system: fixed calc(2 - 1); symbols: y }", "y")]
    [InlineData("@counter-style a { system: fixed 2; system: fixed calc(1 * sign(1em)); symbols: x; range: 0 9; fallback: disc }", "•")]
    public void Of_what_is_said_twice_the_last_that_is_valid_and_the_strongest_is_the_one(string css, string expected) => Write(css, "a", "1").Should().Be(expected);

    [Fact]
    public void Names_of_the_specification_are_read_in_any_case_and_others_in_their_own()
    {
        var styles = Of("@counter-style Mine { symbols: x } @counter-style LOWER-roman { symbols: y }");

        string[] names = ["Mine", "mine", "lower-ROMAN", "UPPER-Roman", "ſquare"];
        names.Select(name => styles.Write(styles.Of(name), 1, out _)).Should().Equal("x", "1", "y", "I", "1");
    }

    [Theory]
    [InlineData("symbols('a' 'b')", "3", "aa")]
    [InlineData("symbols(cyclic 'a' 'b')", "3", "a")]
    [InlineData("symbols(numeric 'a' 'b')", "3", "bb")]
    [InlineData("symbols(alphabetic 'a' 'b')", "3", "aa")]
    [InlineData("symbols(symbolic 'a')", "3", "aaa")]
    [InlineData("symbols(fixed 'a' 'b')", "2 3", "b 3")]
    public void Symbols_makes_a_style_with_no_name(string value, string values, string expected)
    {
        var styles = Of(string.Empty);
        var asked = new StyleBench().Resolve($"list-style-type: {value}").List.ListStyleType;
        var style = styles.Of(asked);

        string.Join(' ', values.Split(' ').Select(number => styles.Write(style, int.Parse(number, null), out _))).Should().Be(expected);
        (style.Prefix, style.Suffix).Should().Be(("", " "));
        styles.Of(asked).Should().BeSameAs(style);
    }

    /// <summary>One symbol may be of any length, as the text of a stylesheet may; several come to 120 code units at most.</summary>
    [Theory]
    [InlineData("system: symbolic; symbols: x", "120 121", "120 x; 121")]
    [InlineData("system: symbolic; symbols: 'xxx'", "40 41", "120 x; 41")]
    [InlineData("system: symbolic; symbols: ''", "2147483647", "0 x")]
    [InlineData("system: symbolic; symbols: ''; range: infinite infinite; negative: ''", "-2147483648", "0 x")]
    [InlineData("system: additive; additive-symbols: 1 ''", "2147483647", "0 x")]
    [InlineData("system: additive; additive-symbols: 1 x", "120 121 2147483647", "120 x; 121; 2147483647")]
    [InlineData("system: additive; additive-symbols: 100 'xxxxxxxxxxxx', 1 'xx'", "342 343", "120 x; 343")]
    [InlineData("system: additive; additive-symbols: 100 'xxxxxxxxxxxx', 1 'xx'; fallback: disc", "906 907", "120 x; •")]
    [InlineData("system: additive; additive-symbols: 1000 '', 1 x", "2147483120 2147483121", "120 x; 2147483121")]
    [InlineData("system: fixed; symbols: x; pad: 120 x", "1", "120 x")]
    [InlineData("system: fixed; symbols: x; pad: 121 x", "1", "121 x")]
    [InlineData("system: fixed; symbols: x; pad: 122 x", "1", "1")]
    [InlineData("system: fixed; symbols: x; pad: 100 'xx'", "1", "1")]
    [InlineData("system: symbolic; symbols: x; pad: 121 x", "120", "121 x")]
    [InlineData("system: fixed; symbols: x; pad: 2147483647 'xx'", "1", "1")]
    public void A_text_that_grows_with_the_number_is_left_to_the_style_after(string declarations, string values, string expected)
    {
        var texts = Write($"@counter-style mine {{ {declarations} }}", "mine", values).Split(' ');

        string.Join("; ", texts.Select(text => text.All(letter => letter == 'x') ? $"{text.Length} x" : text)).Should().Be(expected);
    }

    [Fact]
    public void A_symbol_longer_than_that_is_written_alone()
    {
        var symbol = new string('x', 200);

        Write($"@counter-style mine {{ symbols: {symbol} y; pad: 300 z }}", "mine", "1 2 3").Should().StartWith($"{symbol} ").And.EndWith(" 3");
        Write($"@counter-style mine {{ system: alphabetic; symbols: {symbol} y }}", "mine", "1 2 3").Should().Be("1 y 3");
        Write($"@counter-style mine {{ system: numeric; symbols: y {symbol} }}", "mine", "0 1 2").Should().Be("y 1 2");
    }

    /// <summary>A stylesheet can have each style extend the next, or fall back to it, and as many ranges and weights as it has characters.</summary>
    [Fact]
    public void Long_rows_of_styles_and_of_ranges_take_time_in_proportion()
    {
        const int Count = 50_000;
        var clock = Stopwatch.StartNew();
        var styles = Of(string.Concat(Enumerable.Range(0, Count).Select(index => $"@counter-style a{index} {{ system: extends a{index + 1}; range: {index} {index}; fallback: a{index + 1} }}")));

        styles.Write(styles.Of("a0"), Count - 1, out var tried).Should().Be($"{Count - 1}");
        tried.Should().Be(Count);

        // The sign of the last is that of all: its length is not found again for each.
        var sign = Of($"@counter-style a{Count} {{ symbols: x; pad: 2 y; negative: '{new string('a', 1_000_000)}' }}"
            + string.Concat(Enumerable.Range(0, Count).Select(index => $"@counter-style a{index} {{ system: extends a{index + 1} }}")));
        sign.Write(sign.Of("a0"), 1, out _).Should().Be("yx");

        var ranges = Of($"@counter-style a {{ system: cyclic; symbols: x; range: {string.Join(',', Enumerable.Range(1, Count).Select(index => $"{2 * index} {2 * index}"))}; fallback: disc }}"
            + $"@counter-style b {{ system: additive; additive-symbols: {string.Join(',', Enumerable.Range(1, Count).Reverse().Select(index => $"{index} x"))} }}");

        for (var value = 1; value < Count; value++)
        {
            ranges.Write(ranges.Of("a"), 2 * value, out tried).Should().NotBe("•");
            ranges.Write(ranges.Of("b"), value, out _).Should().Be("x");
        }

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20));
    }

    /// <summary>A document asks for a number for each of its elements.</summary>
    [Theory]
    [InlineData("system: additive; additive-symbols: 1 x")]
    [InlineData("system: fixed; symbols: x; fallback: NAME")]
    public void Numbers_a_style_does_not_write_are_left_at_once(string declarations)
    {
        var styles = Of($"@counter-style a {{ {declarations.Replace("NAME", new string('y', 1_000_000), StringComparison.Ordinal)} }}");
        var style = styles.Of("a");
        var clock = Stopwatch.StartNew();

        for (var times = 0; times < 20_000; times++)
        {
            styles.Write(style, int.MaxValue, out _).Should().Be("2147483647");
        }

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Rules_are_read_no_further_once_the_render_is_canceled() =>
        FluentActions.Invoking(() => Of("@counter-style a { symbols: a }", cancellationToken: new CancellationToken(canceled: true))).Should().Throw<OperationCanceledException>();

    private static CounterStyles Of(string css, CssFindings? findings = null, CancellationToken? cancellationToken = null)
    {
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet(css, new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);
        new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, SilentCssReport.Instance).ReadOn(TestContext.Current.CancellationToken).Should().BeNull();
        rules.Layers.Rank();

        return new CounterStyles(CounterStyles.Read(rules, known: 0, findings ?? new CssFindings(), cancellationToken ?? TestContext.Current.CancellationToken));
    }

    private static string Write(string css, string name, string values)
    {
        var styles = Of(css);
        var style = styles.Of(name);

        return string.Join(' ', values.Split(' ').Select(value => styles.Write(style, int.Parse(value, null), out _)));
    }
}
