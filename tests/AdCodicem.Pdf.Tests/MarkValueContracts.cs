using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a mark's identifier owes as a value object.</summary>
public sealed class PdfMarkIdContract : ValueObjectContract<PdfMarkId, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["stamp", " Draft ", "Pièce n° 2", "é", "}", "\ud83d\ude00"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "  ", "a\nb", "a\0", "a\u0085b"];

    /// <summary>The kit writes what it rejects in JSON, which has no lone surrogate to give back; nor has an attribute's text.</summary>
    [Fact]
    public void A_lone_surrogate_is_in_no_identifier()
    {
        foreach (var value in (string[])["\ud800", "a\udc00", "\ude00\ud83d"])
        {
            PdfMarkId.TryCreate(value, out _, out var validation).Should().BeFalse();
            validation.ErrorMessage.Should().Be("A mark's identifier holds no lone surrogate, which UTF-16 does not encode.");
        }
    }
}

/// <summary>What a Bates number owes as a value object.</summary>
public sealed class PdfBatesNumberContract : ValueObjectContract<PdfBatesNumber, long>
{
    /// <inheritdoc/>
    protected override bool DerivesRejectedValues => true;

    /// <inheritdoc/>
    protected override IEnumerable<long> AcceptedValues => [1, 2, 1_000_000, long.MaxValue];

    /// <inheritdoc/>
    protected override IEnumerable<long> RejectedValues => [0, -1, long.MinValue];
}

/// <summary>What an opacity owes as a value object.</summary>
public sealed class PdfOpacityContract : ValueObjectContract<PdfOpacity, double>
{
    /// <inheritdoc/>
    protected override bool DerivesRejectedValues => true;

    /// <inheritdoc/>
    protected override IEnumerable<double> AcceptedValues => [0, 0.3, 1, double.Epsilon];

    /// <inheritdoc/>
    protected override IEnumerable<double> RejectedValues => [-0.1, 1.0000001, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
}

/// <summary>What a magnification owes as a value object.</summary>
public sealed class PdfMagnificationContract : ValueObjectContract<PdfMagnification, double>
{
    /// <inheritdoc/>
    protected override IEnumerable<double> AcceptedValues => [0.5, 1, 64, double.Epsilon, double.MaxValue];

    /// <inheritdoc/>
    protected override IEnumerable<double> RejectedValues => [0, -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
}

/// <summary>What a length owes as a value object.</summary>
public sealed class PdfLengthContract : ValueObjectContract<PdfLength, double>
{
    /// <inheritdoc/>
    protected override IEnumerable<double> AcceptedValues => [0.00005, 0.5, 72, 1e9];

    /// <inheritdoc/>
    protected override IEnumerable<double> RejectedValues =>
        [0, 0.00004, double.Epsilon, -1, Math.BitIncrement(1e9), double.MaxValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
}

/// <summary>What takes a length refuses the one made without a number, which no check saw.</summary>
public sealed class DefaultLengthTests
{
    [Fact]
    public void A_length_that_was_not_made_is_refused_where_it_is_given()
    {
#pragma warning disable VO0010 // What a caller without the analyzer may write is what is tested.
        PdfLength none = default;
#pragma warning restore VO0010

        FluentActions.Invoking(() => PdfSquare.In(new PdfRectangle(0, 0, 9, 9)) with { LineWidth = none }).Should().Throw<ArgumentException>().WithParameterName("LineWidth");
        FluentActions.Invoking(() => PdfCaret.At(0, 0) with { Height = none }).Should().Throw<ArgumentException>().WithParameterName("Height");
        FluentActions.Invoking(() => new PdfLinkFrame(none, PdfColor.Black)).Should().Throw<ArgumentException>().WithParameterName("width");
        FluentActions.Invoking(() => PdfTextStyle.Default with { Size = none }).Should().Throw<ArgumentException>().WithParameterName("Size");
    }
}

/// <summary>What a mark's angle owes as a value object.</summary>
public sealed class PdfMarkAngleContract : ValueObjectContract<PdfMarkAngle, double>
{
    /// <inheritdoc/>
    protected override IEnumerable<double> AcceptedValues => [0, 45, -45, 360, 359.999, 1e300];

    /// <inheritdoc/>
    protected override IEnumerable<double> RejectedValues => [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
}

/// <summary>What a mark's text owes as a value object. The kit takes a brace in JSON for an object's, so <see cref="StampTextTests"/> has the fields.</summary>
public sealed class PdfStampTextContract : ValueObjectContract<PdfStampText, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["COPIE", " ", "Pièce n° 2"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "{", "}", "{}", "{Page}", "{ page }", "{bates}", "{page", "{page}}", "{{page}"];
}
