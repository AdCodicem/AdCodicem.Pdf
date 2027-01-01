using AdCodicem.Pdf.Html.Layout;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Layout;

public class LayoutUnitTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 64)]
    [InlineData(-1.5, -96)]
    [InlineData(266.666666, 17066)]
    [InlineData(-0.999, -63)]
    [InlineData(0.99999999999, 64)]
    [InlineData(-0.99999999999, -64)]
    [InlineData(1e300, int.MaxValue)]
    [InlineData(double.NegativeInfinity, int.MinValue)]
    [InlineData(double.NaN, 0)]
    public void A_length_is_cut_to_a_64th_of_a_pixel_and_held_in_32_bits(double pixels, int count) => LayoutUnit.Of(pixels).Count.Should().Be(count);

    [Fact]
    public void Sums_stop_at_the_ends() => Prop.ForAll<int, int>((one, other) =>
        (new LayoutUnit(one) + new LayoutUnit(other)).Count == Math.Clamp((long)one + other, int.MinValue, int.MaxValue)
        && (new LayoutUnit(one) - new LayoutUnit(other)).Count == Math.Clamp((long)one - other, int.MinValue, int.MaxValue)).QuickCheckThrowOnFailure();

    [Fact]
    public void A_length_past_either_end_stays_there()
    {
        (LayoutUnit.Max + LayoutUnit.Of(1)).Should().Be(LayoutUnit.Max);
        (LayoutUnit.Max - LayoutUnit.Of(-1)).Should().Be(LayoutUnit.Max);
        (LayoutUnit.Zero - LayoutUnit.Max - LayoutUnit.Of(1)).Count.Should().Be(int.MinValue);
    }

    [Fact]
    public void Lengths_compare_as_their_counts_do() => Prop.ForAll<int, int>((one, other) =>
    {
        var (first, second) = (new LayoutUnit(one), new LayoutUnit(other));

        return first < second == one < other
            && first > second == one > other
            && first <= second == one <= other
            && first >= second == one >= other
            && first.CompareTo(second) == one.CompareTo(other)
            && LayoutUnit.Longer(first, second).Count == Math.Max(one, other)
            && LayoutUnit.Shorter(first, second).Count == Math.Min(one, other);
    }).QuickCheckThrowOnFailure();

    [Fact]
    public void Thirds_of_a_width_come_to_no_more_than_the_width() => Prop.ForAll<PositiveInt>(pixels => LayoutUnit.Of(pixels.Get / 3d).Count * 3L <= LayoutUnit.Of(pixels.Get).Count).QuickCheckThrowOnFailure();
}
