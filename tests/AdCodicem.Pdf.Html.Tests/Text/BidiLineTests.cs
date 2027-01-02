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

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(20_000), Prop.ForAll(levels.ToArbitrary(), row => line.Order(row).SequenceEqual(BidiTexts.Reverse(row))));
    }

    [Fact]
    public void Every_level_at_once_is_put_in_order()
    {
        byte[] up = [.. Enumerable.Range(0, 127).Select(level => (byte)level)];
        byte[] down = [.. up.Reverse()];
        using var line = new BidiLine();

        foreach (var levels in (byte[][])[up, down, [.. up, .. down], [.. down, .. up], [.. up, .. up]])
        {
            line.Order(levels).ToArray().Should().Equal(BidiTexts.Reverse(levels));
        }
    }

    [Theory]
    [InlineData("אב  ", 2)]
    [InlineData("אב \u2067\u2069\u200D ", 2)]
    [InlineData("אב\U000E0001", 2)]
    [InlineData("a  ", 1)]
    [InlineData(" א", 2)]
    [InlineData("  ", 0)]
    [InlineData("\U000E0001", 0)]
    [InlineData(" \u2067 ", 0)]
    [InlineData("", 0)]
    public void The_white_space_a_line_ends_with_is_set_apart(string text, int end) => BidiLine.EndOfText(text).Should().Be(end);

    [Fact]
    public void An_empty_line_has_nothing_to_draw()
    {
        using var line = new BidiLine();

        line.Order([]).Length.Should().Be(0);
    }

    [Fact]
    public void The_arrays_of_a_line_serve_the_next_and_are_given_back()
    {
        byte[] levels = [.. Enumerable.Range(0, 100_000).Select(i => (byte)(i & 1))];

        for (var i = 0; i < 3; i++)
        {
            new BidiLine().Dispose();
            using var warm = new BidiLine();
            warm.Order(levels);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 20; i++)
        {
            using var line = new BidiLine();
            line.Order(levels).Length.Should().Be(levels.Length);
        }

        // The arrays of one line are 1 MB.
        (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(4 << 20);
    }

    [Fact]
    public void A_line_given_back_says_so()
    {
        var line = new BidiLine();
        line.Dispose();
        line.Dispose();

        line.Invoking(given => given.Order([0]).Length).Should().Throw<ObjectDisposedException>();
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
}
