using System.Buffers;
using AdCodicem.Pdf.Html.Text;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>The order the parts of a line are drawn in.</summary>
public class BidiLineTests
{
    [Fact]
    public void Any_levels_give_the_order_that_reversing_them_level_by_level_does()
    {
        var levels = Gen.OneOf(Gen.Choose(0, 3), Gen.Choose(0, 126)).Select(level => (byte)level).ArrayOf();
        using var line = new BidiLine();

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(20_000), Prop.ForAll(levels.ToArbitrary(), row => Draw(line, new string('a', row.Length), row, 0).SequenceEqual(BidiTexts.Reverse(row))));
    }

    [Fact]
    public void Every_level_at_once_is_put_in_order()
    {
        byte[] up = [.. Enumerable.Range(0, 127).Select(level => (byte)level)];
        byte[] down = [.. up.Reverse()];
        using var line = new BidiLine();

        foreach (var levels in (byte[][])[up, down, [.. up, .. down], [.. down, .. up], [.. up, .. up]])
        {
            Draw(line, new string('a', levels.Length), levels, 0).Should().Equal(BidiTexts.Reverse(levels));
        }
    }

    [Theory]
    [InlineData("אב  ", "1 1 0 0")]
    [InlineData("אב \u2067\u2069\u200D ", "1 1 0 0 0 0 0")]
    [InlineData("אב\U000E0001", "1 1 0 0")]
    [InlineData("a  ", "0 0 0")]
    [InlineData("  ", "0 0")]
    [InlineData(" א", "0 1")]
    public void The_white_space_a_line_ends_with_is_at_the_level_of_its_paragraph(string text, string levels)
    {
        // As a longer text has it, whose line this is a part of.
        var whole = text + "ג";
        var found = new byte[whole.Length];
        BidiLevels.Resolve(whole, BidiDirection.LeftToRight, found, out var paragraph);
        byte[] before = [.. found];
        using var line = new BidiLine();

        var shown = new byte[text.Length];

        foreach (var run in line.Order(text, found.AsSpan(0, text.Length), paragraph))
        {
            shown.AsSpan(run.Start, run.Length).Fill(run.Level);
        }

        string.Join(' ', shown).Should().Be(levels);
        found.Should().Equal(before, "another line may be tried");
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\U000E0001")]
    [InlineData(" \u2067 ")]
    public void A_line_of_white_space_alone_is_at_the_level_of_its_paragraph(string text)
    {
        using var line = new BidiLine();

        line.Order(text, Enumerable.Repeat((byte)1, text.Length).ToArray(), 0).ToArray().Should().Equal(new BidiRun(0, text.Length, 0));
    }

    [Fact]
    public void An_empty_line_has_nothing_to_draw()
    {
        // What the line rents was used, and says that the first run is drawn after itself.
        var used = ArrayPool<int>.Shared.Rent(16);
        used.AsSpan().Clear();
        ArrayPool<int>.Shared.Return(used);
        using var line = new BidiLine();

        line.Order([], [], 0).Length.Should().Be(0);
    }

    [Fact]
    public void Each_line_of_a_paragraph_is_put_in_order_apart()
    {
        const string Text = "car MEANS CAR.";
        var text = string.Concat(Text.Select(letter => char.IsAsciiLetterUpper(letter) ? (char)('א' + letter - 'A') : letter));
        var levels = new byte[text.Length];
        BidiLevels.Resolve(text, BidiDirection.LeftToRight, levels, out var paragraph);
        using var line = new BidiLine();

        line.Order(text.AsSpan(0, 10), levels.AsSpan(0, 10), paragraph).ToArray().Should().Equal(new BidiRun(0, 4, 0), new BidiRun(4, 5, 1), new BidiRun(9, 1, 0));
        line.Order(text.AsSpan(10), levels.AsSpan(10), paragraph).ToArray().Should().Equal(new BidiRun(0, 3, 1), new BidiRun(3, 1, 0));
        line.Order([], [], paragraph).Length.Should().Be(0);
        line.Order(text, levels, paragraph).ToArray().Should().Equal(new BidiRun(0, 4, 0), new BidiRun(4, 9, 1), new BidiRun(13, 1, 0));
        new BidiRun(0, 1, 1).IsRightToLeft.Should().BeTrue();
    }

    [Fact]
    public void The_arrays_of_a_line_serve_the_next_and_are_given_back()
    {
        byte[] levels = [.. Enumerable.Range(0, 100_000).Select(i => (byte)(i & 1))];
        var text = new string('a', levels.Length);

        for (var i = 0; i < 3; i++)
        {
            new BidiLine().Dispose();
            using var warm = new BidiLine();
            warm.Order(text, levels, 0);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 20; i++)
        {
            using var line = new BidiLine();
            line.Order(text, levels, 0).Length.Should().Be(levels.Length);
        }

        // The arrays of one line are 2.8 MB.
        (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(8 << 20);
    }

    [Fact]
    public void A_line_given_back_says_so()
    {
        var line = new BidiLine();
        line.Dispose();
        line.Dispose();

        line.Invoking(given => given.Order("a", [0], 0).Length).Should().Throw<ObjectDisposedException>();
    }

    [Theory]
    [InlineData('(', ')')]
    [InlineData('«', '»')]
    [InlineData('a', 'a')]
    [InlineData(0x2264, 0x2265)]
    [InlineData(0x10FFFF, 0x10FFFF)]
    public void A_sign_has_a_mirror_image_where_unicode_gives_it_one(int codePoint, int mirror)
    {
        BidiPairs.MirrorOf(codePoint).Should().Be(mirror);
        BidiPairs.MirrorOf(mirror).Should().Be(codePoint);
    }

    [Fact]
    public void A_bracket_knows_its_pair()
    {
        BidiPairs.PairOf('(').Should().BePositive().And.Be(-BidiPairs.PairOf(')'));
        BidiPairs.PairOf(0x2329).Should().Be(BidiPairs.PairOf(0x3008)).And.Be(-BidiPairs.PairOf(0x3009));
        BidiPairs.PairOf('<').Should().Be(0);
    }

    private static int[] Draw(BidiLine line, string text, byte[] levels, byte paragraph)
    {
        var order = new List<int>();

        foreach (var run in line.Order(text, levels, paragraph))
        {
            var places = Enumerable.Range(run.Start, run.Length);
            order.AddRange(run.IsRightToLeft ? places.Reverse() : places);
        }

        return [.. order];
    }
}
