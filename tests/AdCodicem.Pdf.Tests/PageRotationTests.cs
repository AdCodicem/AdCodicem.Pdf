using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// <see cref="PdfPageRotation"/>, the value of a page's <c>/Rotate</c> (ADR 65): a multiple of 90 brought into 0 to 270,
/// anything else refused, upright by default.
/// </summary>
public class PageRotationTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(90, 90)]
    [InlineData(270, 270)]
    [InlineData(360, 0)]
    [InlineData(450, 90)]
    [InlineData(-90, 270)]
    [InlineData(-540, 180)]
    [InlineData(int.MaxValue - (int.MaxValue % 90), 90)]
    [InlineData(int.MinValue - (int.MinValue % 90), 270)]
    public void A_multiple_of_ninety_is_the_same_turn_within_a_full_one(int degrees, int expected)
    {
        PdfPageRotation.Create(degrees).Value.Should().Be(expected);
    }

    [Theory]
    [InlineData(45)]
    [InlineData(-1)]
    [InlineData(91)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void Any_other_number_is_refused(int degrees)
    {
        FluentActions.Invoking(() => PdfPageRotation.Create(degrees)).Should().Throw<ValueObjectException>();
        PdfPageRotation.TryCreate(degrees, out _).Should().BeFalse();
    }

    [Fact]
    public void The_named_rotations_are_the_four_quarter_turns_and_the_default_is_upright()
    {
        PdfPageRotation[] named = [PdfPageRotation.None, PdfPageRotation.Clockwise90, PdfPageRotation.Clockwise180, PdfPageRotation.Clockwise270];

        named.Select(rotation => rotation.Value).Should().Equal(0, 90, 180, 270);
        default(PdfPageRotation).Should().Be(PdfPageRotation.None);
    }

    [Theory]
    [InlineData(0, 90, 90)]
    [InlineData(90, 270, 0)]
    [InlineData(270, 270, 180)]
    [InlineData(180, -90, 90)]
    public void A_turn_adds_to_a_rotation_within_a_full_one(int rotation, int turn, int expected)
    {
        PdfPageRotation.Create(rotation).Then(PdfPageRotation.Create(turn)).Value.Should().Be(expected);
    }
}
