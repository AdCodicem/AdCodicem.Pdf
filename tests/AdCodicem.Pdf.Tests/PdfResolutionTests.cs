using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a resolution owes as a value object.</summary>
public sealed class PdfResolutionContract : ValueObjectContract<PdfResolution, double>
{
    /// <inheritdoc/>
    protected override bool DerivesRejectedValues => true;

    /// <inheritdoc/>
    protected override IEnumerable<double> AcceptedValues => [double.Epsilon, 0.5, 72, 96, 150.5, 300, 1e6];

    /// <inheritdoc/>
    protected override IEnumerable<double> RejectedValues =>
        [0, -0.0, -1, Math.BitIncrement(1e6), double.MaxValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
}

/// <summary>A resolution, in points per inch (ADR 77).</summary>
public class PdfResolutionTests
{
    [Fact]
    public void A_resolution_is_written_as_a_cast_and_read_as_a_number()
    {
        double read = (PdfResolution)150.5;

        read.Should().Be(150.5);
    }

    [Fact]
    public void A_resolution_refused_says_what_one_is() =>
        FluentActions.Invoking(() => (PdfResolution)0).Should().Throw<ValueObjectException>().WithMessage("*points per inch above 0*");
}
