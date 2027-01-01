using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation;
using AdCodicem.Pdf.Hyphenation.Patterns;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Hyphenation;

/// <summary>
/// The patterns an application gives are read as TeX reads them, or refused with the line that is wrong; and whatever they are, a word is cut where Liang's algorithm,
/// written plainly, cuts it.
/// </summary>
public class HyphenationPatternsTests
{
    private static readonly PdfLanguage Language = (PdfLanguage)"zz";

    [Theory]
    [InlineData(@"\patterns{a1b}")]
    [InlineData("\\patterns {\r\n a1b\r\n}\r\n")]
    [InlineData("% \\patterns{b1a}\n\\patterns% here\n  { % here too\n a1b % and here\n}")]
    [InlineData("\\patterns{a1%\n  \tb}")]
    [InlineData("\\patterns{%\na%}\n1b}")]
    [InlineData("\\patterns{a% one\n % two\n% three\n1b}")]
    [InlineData(@"\message{x \{ {y} } \lccode`\'=`\' \patterns{a1b} \endinput }}} { % \patterns{")]
    [InlineData(@"{\patterns{a1b}}")]
    [InlineData(@"\patterns{a0b} \patterns{0a1b0c} \patterns{}")]
    [InlineData(@"\patterns{A1B}")]
    [InlineData(@"\patterns{1b b2a 2c2c .b5a c5b.}")]
    [InlineData(@"\patterns{a1b} \hyphenation{ccc cac-cac}")]
    [InlineData(@"\patterns{a1b}\")]
    [InlineData("\\patterns{a1b} % no end of line")]
    public void Patterns_are_read_as_tex_reads_them(string text)
    {
        Cut(text, "ccaabcc").Should().Be("ccaa-bcc");
        Cut(text, "ccddbdd").Should().Be(text.Contains("{1b", StringComparison.Ordinal) ? "ccdd-bdd" : "ccddbdd", "a comment joins what is on each side of it");
    }

    [Theory]
    [InlineData("", 1, "the text has no \\patterns{…}.")]
    [InlineData("a1b\n", 2, "the text has no \\patterns{…}.")]
    [InlineData("\n\\hyphenation{a-b}", 2, "the text has no \\patterns{…}.")]
    [InlineData("\n% \\patterns{a1b}", 2, "the text has no \\patterns{…}.")]
    [InlineData("\n\\patternsx{a1b}", 2, "the text has no \\patterns{…}.")]
    [InlineData("\n\\endinput\\patterns{a1b}", 2, "patterns or exceptions follow \\endinput, after which TeX reads nothing: put them before it.")]
    [InlineData("\\patterns{a1b}\\endinput\n\\hyphenation{ab}", 2, "patterns or exceptions follow \\endinput, after which TeX reads nothing: put them before it.")]
    [InlineData("\n\\endinput", 2, "the text has no \\patterns{…}.")]
    [InlineData("\n\\patterns\na1b", 2, "a brace is expected after \\patterns and \\hyphenation.")]
    [InlineData("\n\\patterns", 2, "a brace is expected after \\patterns and \\hyphenation.")]
    [InlineData("\n\\patterns{a1b\n\n", 2, "a brace is not closed.")]
    [InlineData("\n{\\patterns{a1b}\n", 3, "a brace is not closed.")]
    [InlineData("\n\\patterns{a1b}\n}", 3, "a brace closes nothing.")]
    [InlineData("\\patterns{a1b\na12b}", 2, "two digits follow each other in a pattern.")]
    [InlineData("\\patterns{a1b\na.b}", 2, "a period is inside a pattern: it stands for an edge of the word.")]
    [InlineData("\\patterns{a1b\na..}", 2, "a period is inside a pattern: it stands for an edge of the word.")]
    [InlineData("\\patterns{a1b\n1}", 2, "a pattern has no letter.")]
    [InlineData("\\patterns{a1b\n..}", 2, "a pattern has no letter.")]
    [InlineData("\\patterns{a1b\na3b}", 2, "a pattern is given twice, with other digits.")]
    [InlineData("\\patterns{a1b}\n\\patterns{A2B}", 2, "a pattern is given twice, with other digits.")]
    [InlineData("\\patterns{ab\na1b}", 2, "a pattern is given twice, with other digits.")]
    [InlineData("\\patterns{b'1b\nb\u20192b}", 2, "a pattern is given twice, with other digits.")]
    [InlineData("\\patterns{\u00e91b\ne\u03012b}", 2, "a pattern is given twice, with other digits.")]
    [InlineData("\\patterns{a1b\n\\'e1b}", 2, "'\\' is a command of TeX, which is not run: give a file that holds its characters as they are, such as those of hyph-utf8.")]
    [InlineData("\\patterns{a1b\n^^e91b}", 2, "'^' is a command of TeX, which is not run: give a file that holds its characters as they are, such as those of hyph-utf8.")]
    [InlineData("\\patterns{a1b\n{a}}", 2, "'{' is a command of TeX, which is not run: give a file that holds its characters as they are, such as those of hyph-utf8.")]
    [InlineData("\\patterns{a1b\na\0b}", 2, "U+0000 is no letter of a pattern.")]
    [InlineData("\\patterns{a1b\n\U00010428}", 2, "U+D801 is no letter of a pattern.")]
    [InlineData("\\patterns{a1b}\\hyphenation{a-b\na1b}", 2, "an exception is a word, and holds no '1'.")]
    [InlineData("\\patterns{a1b}\\hyphenation{a-b\n.ab}", 2, "an exception is a word, and holds no '.'.")]
    [InlineData("\\patterns{a1b}\\hyphenation{a-b\n--}", 2, "an exception has no letter.")]
    public void A_text_that_is_not_patterns_is_refused_with_its_line(string text, int line, string fault)
    {
        var refused = FluentActions.Invoking(() => new PdfHyphenationPatterns(Language, text)).Should().Throw<PdfHyphenationPatternsException>().Which;

        refused.Line.Should().Be(line);
        refused.Message.Should().Be($"The hyphenation patterns are wrong at line {line}: {fault}");
    }

    [Fact]
    public void Half_a_surrogate_pair_is_refused()
    {
        // Not in an attribute, which cannot hold it.
        var refused = Refused("\\patterns{a\na" + '\ud801' + "}");
        (refused.Line, refused.Message).Should().Be((2, "The hyphenation patterns are wrong at line 2: U+D801 is no letter of a pattern."));
    }

    [Fact]
    public void A_pattern_and_an_exception_have_63_letters_at_most()
    {
        var letters = new string('a', 63);

        Cut($@"\patterns{{.{letters[1..]}1b.}}", letters[1..] + "b", 1).Should().Be(letters[1..] + "-b");
        Cut($@"\patterns{{.1a}} \hyphenation{{{letters[1..]}-b}}", letters[1..] + "b", 1).Should().Be(letters[1..] + "-b");
        Refused($@"\patterns{{.{letters}ab.}}").Message.Should().Contain("more than 63 letters");
        Refused($@"\patterns{{{letters}a}}").Message.Should().Contain("a pattern has more than 63 letters");
        Refused($@"\patterns{{a}}\hyphenation{{{letters}a}}").Message.Should().Contain("an exception has more than 63 letters");
    }

    [Fact]
    public void A_text_is_bounded_in_its_length_and_in_what_differs_in_it()
    {
        const string Start = @"\patterns{a1b}";

        new PdfHyphenationPatterns(Language, Start.PadRight(TeXPatternReader.MaxLength)).Language.Should().Be(Language);
        Refused(Start.PadRight(TeXPatternReader.MaxLength + 1)).Message.Should().Contain("4194305 characters, and 4194304 at most");

        // Each pattern of six letters with levels of its own: 65,534 sequences of digits, and one more.
        var patterns = Enumerable.Range(0, 100_000)
            .Select(number => $"{number:D5}")
            .Where(digits => digits[0] != '0' && digits[4] != '0')
            .Select((digits, index) => $"{(char)(0x4e00 + (index % 20_000))}{(char)('a' + (index / 20_000))}{digits[0]}a{digits[1]}a{digits[2]}a{digits[3]}a{digits[4]}a")
            .ToArray();
        new PdfHyphenationPatterns(Language, $@"\patterns{{{string.Join('\n', patterns.Take(65_534))}}}").Language.Should().Be(Language);
        new PdfHyphenationPatterns(Language, $@"\patterns{{{string.Join('\n', patterns.Take(65_534))} zz {patterns[0]}}}").Language.Should().Be(Language, "no sequence is new");
        var refused = Refused($@"\patterns{{{string.Join('\n', patterns.Take(65_535))}}}");
        refused.Message.Should().Contain("more than 65534 sequences of digits");
        refused.Line.Should().Be(65_535);
    }

    [Fact]
    public void An_exception_answers_for_its_word_alone_and_the_last_given_wins()
    {
        const string Text = @"\patterns{1b 1c .abcb1.} \hyphenation{abcb ab-cb bcb Abc-b}";

        Cut(Text, "abcb", 1).Should().Be("abc-b");
        Cut(Text, "ABCB", 1).Should().Be("ABC-B");
        Cut(@"\patterns{.a1b}\hyphenation{abb-b}", "abbb", 1).Should().Be("abb-b", "no level a pattern raised before is left");
        Cut(Text, "bcb", 1).Should().Be("bcb");
        Cut(Text, "abcbb", 1).Should().Be("a-b-c-b-b");
        Cut(Text, "aabcb", 1).Should().Be("aa-b-c-b");
    }

    [Fact]
    public void A_sign_of_the_patterns_is_part_of_a_word_and_any_other_ends_it()
    {
        Cut(@"\patterns{'1a .a1b}", "b'ab'ab", 1).Should().Be("b'-ab'-ab");
        Cut(@"\patterns{'1a .a1b}", "b\u2019ab'ab", 1).Should().Be("b\u2019-ab'-ab");
        Cut("\\patterns{\u20191a .a1b}", "b\u2019ab'ab", 1).Should().Be("b\u2019-ab'-ab");
        Cut("\\patterns{\u20191a '1a .a1b}", "b\u2019ab'ab", 1).Should().Be("b\u2019-ab'-ab");
        Cut("\\patterns{1- a1b 1\u2010}", "aab-aab\u2010aab", 1).Should().Be("aa-b-aa-b\u2010aa-b", "a hyphen ends a word");
        Cut(@"\patterns{.a1b}", "ab'ab\u2019ab", 1).Should().Be("a-b'a-b\u2019a-b");
        Cut("\\patterns{a\u200d1b}", "cca\u200dbcc", 1).Should().Be("cca\u200d-bcc");
    }

    [Fact]
    public void What_is_given_is_kept_and_what_is_out_of_range_refused()
    {
        var patterns = new PdfHyphenationPatterns((PdfLanguage)"sv-FI", @"\patterns{a1b}", 3, 4);

        (patterns.Language, patterns.MinimumBefore, patterns.MinimumAfter).Should().Be(((PdfLanguage)"sv-FI", 3, 4));
        new PdfHyphenationPatterns(Language, @"\patterns{a1b}").Should().Match<PdfHyphenationPatterns>(given => given.MinimumBefore == 2 && given.MinimumAfter == 2);
        FluentActions.Invoking(() => new PdfHyphenationPatterns(Language, null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => new PdfHyphenationPatterns(Language, @"\patterns{a}", 0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("minimumBefore");
        FluentActions.Invoking(() => new PdfHyphenationPatterns(Language, @"\patterns{a}", 1, 0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("minimumAfter");
    }

    [Theory]
    [InlineData("\u1f71")]
    [InlineData("\u0958")]
    public void A_letter_that_normalizes_to_another_is_kept_as_it_is_written(string letter)
    {
        // Files of polytonic Greek list both forms.
        var other = letter == "\u1f71" ? "\u03ac" : "\u0959";

        Cut($@"\patterns{{a1{letter} a1{other}}}", $"aa{letter}aa{other}", 1).Should().Be($"aa-{letter}aa-{other}");
    }

    [Theory]
    [InlineData("fr", "hyph-fr", "prud\u2019homme", "l\u2019habitude aujourd\u2019hui prud\u2019homme", "l\u2019ha-bi-tude au-jour-d\u2019hui prud\u2019homme")]
    [InlineData("de", "hyph-de-1996", "Silbentrennung", "Silbentrennung Silbentrennungen", "Silbentrennung Sil-ben-tren-nun-gen")]
    public void A_correction_before_a_file_changes_its_word_alone(string language, string file, string correction, string text, string expected)
    {
        var hyphenator = new PdfHyphenator(options => options.AddPatterns(language, $@"\hyphenation{{{correction}}}" + File.ReadAllText(HyphenationWords.PathOf(file))));
        var positions = new int[text.Length];

        Cut(text, positions.AsSpan(0, hyphenator.Hyphenate(text, PdfLanguage.Create(language), positions))).Should().Be(expected);
    }

    [Fact]
    public void A_long_run_of_accents_is_read_at_the_cost_of_its_length()
    {
        // Normalized, this run alone takes minutes: each accent is moved past those of a higher class before it.
        var run = string.Concat(Enumerable.Repeat("\u0301\u0323", 1_000_000));

        new PdfHyphenationPatterns(Language, $"\\patterns{{a1b}}%{run}").Language.Should().Be(Language);
        Refused($"\\patterns{{a{run}}}").Message.Should().Contain("more than 63 letters");
    }

    [Theory]
    [InlineData('~')]
    [InlineData('#')]
    [InlineData('$')]
    [InlineData('&')]
    [InlineData('_')]
    public void A_sign_tex_keeps_for_itself_is_refused(char sign) =>
        Refused($"\\patterns{{a{sign}1b}}").Message.Should().Contain($"'{sign}' is a command of TeX");

    [Fact]
    public void An_accent_apart_is_put_on_its_letter_and_no_digit_or_hyphen_is_moved()
    {
        const string Accented = "àâäçèéêëîïôöùûü";
        var patterns = $@"\patterns{{{string.Join(' ', Accented.Select(letter => $"1{letter}"))}}}";

        foreach (var letter in Accented.Select(letter => letter.ToString()))
        {
            var apart = letter.Normalize(NormalizationForm.FormD);
            Cut(patterns, $"xx{apart}xx").Should().Be($"xx-{apart}xx");
            Cut($@"\patterns{{1{apart}}}", $"xx{letter}xx").Should().Be($"xx-{letter}xx");
        }

        // The place is between the letter and its accent, where no word is cut.
        Cut("\\patterns{e1\u0301x}", "xxe\u0301xx").Should().Be("xxe\u0301xx");
        Cut("\\patterns{x}\\hyphenation{e-\u0301xx}", "e\u0301xx", 1).Should().Be("e\u0301xx");

        // U+1F71 is written in one character alone: a letter and an accent are U+03AC.
        Cut("\\patterns{1\u1f71}", "xx\u03b1\u0301xx").Should().Be("xx\u03b1\u0301xx");
    }

    [Fact]
    public void Any_character_is_read_or_refused()
    {
        var refused = 0;

        for (var number = 0; number <= char.MaxValue; number++)
        {
            foreach (var text in new[] { $@"\patterns{{a1{(char)number}}}", $"\\patterns{{a1b {(char)number}\u0301}}", $@"\patterns{{a1b}}\hyphenation{{a{(char)number}}}" })
            {
                try
                {
                    _ = TeXPatternReader.Read(text);
                }
                catch (PdfHyphenationPatternsException)
                {
                    refused++;
                }
            }
        }

        refused.Should().BeInRange(3 * 2_048, 3 * 2_200, "surrogates, controls, the signs TeX keeps for itself, and two that are no characters");
    }

    [Fact]
    public void Any_patterns_cut_any_word_where_liangs_algorithm_does()
    {
        var pattern =
            from start in Gen.Elements("", ".")
            from first in Gen.Elements("", "1", "2", "3")
            from letters in Gen.Elements("a", "b", "c", "a1", "b1", "a2", "b2", "c3", "c4", "é1", "d1", "e", "f", "g1", "h", "i", "j1", "k").NonEmptyListOf().Resize(5)
            from end in Gen.Elements("", ".")
            select start + first + string.Concat(letters) + end;
        var word = Gen.Elements("abcdefghijké".ToCharArray()).NonEmptyListOf().Resize(20).Select(letters => string.Concat(letters));
        var given =
            from patterns in pattern.NonEmptyListOf().Resize(120)
            from words in word.NonEmptyListOf().Resize(20)
            select (Patterns: patterns.DistinctBy(Letters).ToArray(), Words: words);

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(300).WithReplay(0x4C1A_1539UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true), Prop.ForAll(given.ToArbitrary(), input =>
        {
            var text = $@"\patterns{{{string.Join(' ', input.Patterns)}}}";

            foreach (var each in input.Words)
            {
                Cut(text, each, 1).Should().Be(Plainly(input.Patterns, each), $"{each}, by {text}");
            }
        }));
    }

    [Fact]
    public void Any_text_gives_patterns_or_is_refused()
    {
        var text = Gen.Elements("\\patterns{", "\\hyphenation{", "}", "{", "\\", "%", "\n", " ", ".", "-", "1", "2", "a", "b", "é", "\u0301", "'", "\\endinput", "^", "\u2019", "\U00010428", "\ud801")
            .ListOf().Resize(60).Select(parts => string.Concat(parts));

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(2_000).WithReplay(0x4C1A_1539UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true), Prop.ForAll(text.ToArbitrary(), each =>
        {
            foreach (var patterns in new[] { each, $@"\patterns{{{each}" })
            {
                try
                {
                    Cut(patterns, "ab'a\u0301b-é\u2019ba", 1);
                }
                catch (PdfHyphenationPatternsException refused)
                {
                    refused.Line.Should().BeInRange(1, 1 + patterns.Count(character => character == '\n'));
                }
            }
        }));
    }

    /// <summary>Liang's algorithm, as Frank Liang's thesis describes it: every pattern at every place of the word.</summary>
    private static string Plainly(IEnumerable<string> patterns, string word)
    {
        var bounded = $".{word}.";
        var levels = new int[bounded.Length + 1];

        foreach (var pattern in patterns)
        {
            var letters = Letters(pattern);

            for (var at = bounded.IndexOf(letters, StringComparison.Ordinal); at >= 0; at = bounded.IndexOf(letters, at + 1, StringComparison.Ordinal))
            {
                var place = at;

                foreach (var character in pattern)
                {
                    if (char.IsAsciiDigit(character))
                    {
                        levels[place] = int.Max(levels[place], character - '0');
                    }
                    else
                    {
                        place++;
                    }
                }
            }
        }

        return string.Concat(word.Select((letter, index) => index > 0 && levels[index + 1] % 2 != 0 ? $"-{letter}" : $"{letter}"));
    }

    private static string Letters(string pattern) => string.Concat(pattern.Where(character => !char.IsAsciiDigit(character)));

    private static PdfHyphenationPatternsException Refused(string text) =>
        FluentActions.Invoking(() => new PdfHyphenationPatterns(Language, text)).Should().Throw<PdfHyphenationPatternsException>().Which;

    private static string Cut(string patterns, string word, int minimum = 2)
    {
        var trie = new PdfHyphenationPatterns(Language, patterns).Trie;
        var positions = new int[word.Length];
        var count = trie.Hyphenate(word, minimum, minimum, positions);
        return Cut(word, positions.AsSpan(0, count));
    }

    private static string Cut(string word, ReadOnlySpan<int> positions)
    {
        var cut = new StringBuilder(word);

        for (var i = positions.Length - 1; i >= 0; i--)
        {
            cut.Insert(positions[i], '-');
        }

        return cut.ToString();
    }
}
