using System.Text.Json;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the values of marks say beyond what the contract kit holds every value object to (ADR 74).</summary>
public class MarkValueTests
{
    private static readonly Config Properties =
        Config.QuickThrowOnFailure.WithMaxTest(1000).WithReplay(0x5EED_1315UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    [Fact]
    public void A_mark_s_identifier_leaves_out_the_space_around_it_and_keeps_its_case()
    {
        ((PdfMarkId)" Draft ").Value.Should().Be("Draft");
        PdfMarkId.Create("Draft").Should().NotBe(PdfMarkId.Create("draft"));
        PdfMarkId.KnownValues.Select(id => id.Value).Should().BeEquivalentTo("stamp", "header-footer", "exhibit", "bates");
    }

    [Fact]
    public void A_bates_number_converts_both_ways_and_starts_at_1()
    {
        long read = (PdfBatesNumber)long.MaxValue;

        read.Should().Be(long.MaxValue);
        PdfBatesNumber.First.Value.Should().Be(1);
        FluentActions.Invoking(() => (PdfBatesNumber)0).Should().Throw<ValueObjectException>();
    }

    [Fact]
    public void An_opacity_of_0_is_one_and_is_written()
    {
        JsonSerializer.Serialize(PdfOpacity.Create(0)).Should().Be("0");
        PdfOpacity.Opaque.Value.Should().Be(1);
        FluentActions.Invoking(() => (PdfOpacity)1.1).Should().Throw<ValueObjectException>();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(45, 45)]
    [InlineData(0.1, 0.1)]
    [InlineData(-45, 315)]
    [InlineData(360, 0)]
    [InlineData(-360, 0)]
    [InlineData(765, 45)]
    [InlineData(-1e-20, 0)]
    [InlineData(double.MaxValue, 128)]
    public void An_angle_is_the_same_turn_from_0_to_less_than_360(double degrees, double expected)
    {
        double angle = PdfMarkAngle.Create(degrees);

        angle.Should().Be(expected);
        double.IsNegative(angle).Should().BeFalse();
    }

    [Fact]
    public void Any_finite_angle_is_brought_into_the_range_and_stays_there()
    {
        Check.One(Properties, Prop.ForAll(ArbMap.Default.ArbFor<double>(), degrees =>
        {
            var accepted = PdfMarkAngle.TryCreate(degrees, out var angle);
            return accepted == double.IsFinite(degrees) && (!accepted || (angle.Value is >= 0 and < 360 && PdfMarkAngle.Create(angle.Value) == angle));
        }));
    }

    [Fact]
    public void The_default_angle_is_upright() => default(PdfMarkAngle).Should().Be(PdfMarkAngle.None);

    [Fact]
    public void A_selection_of_every_page_is_one_whatever_the_document()
    {
        PdfPageSelection whole = [0..];

        PdfPageSelection.EveryPage.Should().Be(whole);
    }
}
