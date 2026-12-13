using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;
using AwesomeAssertions;
using Xunit;

namespace AdCodicem.Pdf.Tests;

/// <summary>A version of PDF as a value object (ADR 65): a digit, a period and a digit, the known versions named.</summary>
public sealed class PdfVersionTests
{
    [Theory]
    [InlineData("1.0")]
    [InlineData("1.7")]
    [InlineData("2.0")]
    [InlineData("9.9")]
    public void A_version_is_a_digit_a_period_and_a_digit(string value)
    {
        PdfVersion.Create(value).Value.Should().Be(value);
    }

    [Theory]
    [InlineData("x.7")]
    [InlineData("1x7")]
    [InlineData("1.x")]
    [InlineData("17")]
    [InlineData("1.70")]
    [InlineData("")]
    public void A_version_of_another_shape_is_refused(string value)
    {
        FluentActions.Invoking(() => PdfVersion.Create(value)).Should().Throw<ValueObjectException>();
        PdfVersion.TryCreate(value, out _).Should().BeFalse();
    }

    [Fact]
    public void The_known_versions_are_named()
    {
        PdfVersion.Create("1.7").Should().Be(PdfVersion.Pdf17);
        PdfVersion.Pdf20.ToString().Should().Be("2.0");
        PdfVersion.KnownValues.Should().HaveCount(9);
    }
}
