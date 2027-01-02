using System.Text;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>The levels of a text of two directions, past what Unicode's own tests ask.</summary>
public class BidiLevelsTests
{
    [Theory]
    [InlineData("a\nb", 2)]
    [InlineData("a\r\nb", 3)]
    [InlineData("a\r\n", 3)]
    [InlineData("a\r\r\n", 2)]
    [InlineData("\n\n", 1)]
    [InlineData("a\u2029b", 2)]
    [InlineData("a\u0085b", 2)]
    [InlineData("a\u001Cb\u001D", 2)]
    [InlineData("א\r\nב", 3)]
    [InlineData("a\u2028b\vc", 5)]
    [InlineData("a\r", 2)]
    [InlineData("", 0)]
    public void A_text_is_read_a_paragraph_at_a_time(string text, int length)
    {
        foreach (var direction in Enum.GetValues<BidiDirection>())
        {
            BidiLevels.Resolve(text, direction, new byte[text.Length], out _).Should().Be(length);
        }
    }

    [Fact]
    public void Each_paragraph_has_the_direction_of_its_own_first_letter()
    {
        const string Text = "1 אב\n2 ab\n3\n\u2067א\u2069 b\n\u2067b ";
        var levels = new byte[Text.Length];
        var paragraphs = new List<byte>();

        for (var at = 0; at < Text.Length;)
        {
            at += BidiLevels.Resolve(Text.AsSpan(at), BidiDirection.FromText, levels.AsSpan(at), out var paragraph);
            paragraphs.Add(paragraph);
        }

        paragraphs.Should().Equal(1, 0, 0, 0, 0);
        levels.AsSpan(0, 10).ToArray().Should().Equal(2, 1, 1, 1, 1, 0, 0, 0, 0, 0);
    }

    [Fact]
    public void What_was_in_the_levels_is_written_over()
    {
        foreach (var text in (string[])["ab1", "é—字", "אב1", "a\u2067\u2069"])
        {
            var levels = new byte[text.Length + 1];
            levels.AsSpan().Fill(77);

            BidiLevels.Resolve(text, BidiDirection.LeftToRight, levels, out _);

            levels.AsSpan(0, text.Length).ToArray().Should().OnlyContain(level => level <= 2);
            levels[^1].Should().Be(77);
        }
    }

    [Theory]
    [InlineData("\u2068\u2068א\u2069 b\u2069", "0 2 3 2 2 2 0", "An isolate has no say in the direction of the one around it.")]
    [InlineData("\u2068\u2068b\u2069 א\u2069", "0 1 2 1 1 1 0", "")]
    [InlineData("\u2068\u2067b\u2069 אa\u2069", "0 1 4 1 1 1 2 0", "The isolate left open last is the one a letter is of.")]
    [InlineData("\u2068 \u2069א", "0 2 0 1", "One with no letter is from left to right.")]
    [InlineData("\u2068א", "0 1", "One that nothing ends goes to the end of the paragraph.")]
    public void An_isolate_that_asks_its_text_has_the_direction_of_its_first_letter(string text, string levels, string because) =>
        string.Join(' ', BidiTexts.Read(text).Levels).Should().Be(levels, because);

    [Theory]
    [InlineData("א\u200Dב 1\u200D2", "1 1 1 1 2 2 2")]
    [InlineData("\u200Dא", "0 1")]
    [InlineData("א\uD83D\uDE00ב", "1 1 1 1")]
    public void What_the_rules_leave_out_has_the_level_of_what_is_before_it(string text, string levels) => string.Join(' ', BidiTexts.Read(text).Levels).Should().Be(levels);

    [Fact]
    public void A_surrogate_without_its_other_half_is_as_a_letter_from_left_to_right() => BidiTexts.Read("א\uD83D ב\uDE00").Levels.Should().Equal(1, 0, 0, 1, 0);

    [Theory]
    [InlineData("\u202B", "\u202C", 125)]
    [InlineData("\u2067", "\u2069", 125)]
    [InlineData("\u202A", "\u202C", 125)]
    [InlineData("\u202A\u2067", "\u2069\u202C", 125)]
    [InlineData("\u2066", "\u2069", 125)]
    [InlineData("\u2067\u2066", "\u2069\u2069", 125)]
    public void No_text_goes_deeper_than_the_deepest_level(string open, string close, int deepest)
    {
        var text = $"{new StringBuilder().Insert(0, open, 1_000)}א{new StringBuilder().Insert(0, close, 1_000)}a";
        var levels = new byte[text.Length];

        BidiLevels.Resolve(text, BidiDirection.LeftToRight, levels, out _);

        levels.Max().Should().Be((byte)deepest);
        levels[^1].Should().Be(0, "each that was too deep is ended by its own end");
    }

    [Theory]
    [InlineData("\u2066\u2067", "an isolate in one that is too deep is too deep, even if its own level is not")]
    [InlineData("\u202A\u2067", "so is an isolate in an embedding that is")]
    [InlineData("\u2066\u202B", "and an embedding in an isolate that is")]
    [InlineData("\u2066\u202C", "what ends an embedding ends none around the isolate it is in")]
    public void What_is_in_something_too_deep_stays_at_the_level_around_it(string text, string because)
    {
        // 62 embeddings from left to right reach level 124: one more is too deep, and one from right to left is not.
        var levels = BidiTexts.Read($"{new string('\u202A', 62)}{text}a").Levels;

        levels[^1].Should().Be(124, because);
    }

    [Theory]
    [InlineData(62, 0)]
    [InlineData(63, 0)]
    [InlineData(64, 1)]
    public void Brackets_go_in_pairs_unless_more_are_open_than_unicode_says(int open, byte level) =>
        BidiTexts.Read($"a(ב)ב{new string('[', open)}").Levels[3].Should().Be(level, "in a pair, it is as what is before the pair, and beside letters from right to left, as they are");

    [Theory]
    [InlineData("a\u2329א\u3009 b", "a\u3008א\u232A b")]
    public void A_bracket_goes_with_another_writing_of_its_pair(string text, string other) =>
        BidiTexts.Read(text, BidiDirection.RightToLeft).Levels.Should().Equal(BidiTexts.Read(other, BidiDirection.RightToLeft).Levels);

    [Theory]
    [InlineData("א1 (a)")]
    [InlineData("’")]
    public void The_buffers_of_a_text_are_given_back(string part)
    {
        var text = new StringBuilder().Insert(0, part, 300_000 / part.Length).ToString();
        var levels = new byte[text.Length];
        BidiLevels.Resolve(text, BidiDirection.FromText, levels, out _);
        var allocated = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 20; i++)
        {
            BidiLevels.Resolve(text, BidiDirection.FromText, levels, out _);
        }

        // A collection may empty the pool once; one buffer of a byte a character not given back would be 6 MB.
        (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(4 << 20);
    }

    [Fact]
    public void Text_from_left_to_right_rents_nothing()
    {
        var text = new string('\u058F', 1_000_000);
        var levels = new byte[text.Length];
        BidiLevels.Resolve("a", BidiDirection.FromText, levels, out _);
        var allocated = GC.GetAllocatedBytesForCurrentThread();

        BidiLevels.Resolve(text, BidiDirection.FromText, levels, out var paragraph).Should().Be(text.Length);

        (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(64 << 10);
        paragraph.Should().Be(0);
    }

    [Theory]
    [InlineData("א")]
    [InlineData("(")]
    [InlineData("(א[a{")]
    [InlineData("(a)[א]")]
    [InlineData(")")]
    [InlineData("\u2067")]
    [InlineData("\u2068")]
    [InlineData("\u2068\u2069")]
    [InlineData("א\u2067\u2069")]
    [InlineData("\u202B")]
    [InlineData("\u202Ba\u202C")]
    [InlineData("\u202B\u2067")]
    [InlineData("\u2069")]
    [InlineData("א%")]
    [InlineData("%")]
    [InlineData("א\u0301")]
    [InlineData("א \t")]
    [InlineData("א ")]
    [InlineData("\u0661,")]
    [InlineData("א1a")]
    [InlineData("א\u200D")]
    public void A_text_of_any_kind_costs_what_its_length_does(string part)
    {
        var text = new StringBuilder("א").Insert(1, part, 2_000_000 / part.Length).ToString();
        var levels = new byte[text.Length];
        using var line = new BidiLine();
        var used = ThreadCpuTime.Used;

        foreach (var direction in Enum.GetValues<BidiDirection>())
        {
            BidiLevels.Resolve(text, direction, levels, out var paragraph).Should().Be(text.Length);
            levels.AsSpan(BidiLine.EndOfText(text)).Fill(paragraph);
            line.Order(levels);
        }

        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(10));
    }
}
