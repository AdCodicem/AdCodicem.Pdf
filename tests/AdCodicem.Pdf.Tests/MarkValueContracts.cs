using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a mark's identifier owes as a value object.</summary>
public sealed class PdfMarkIdContract : ValueObjectContract<PdfMarkId, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["stamp", " Draft ", "Pièce n° 2", "é", "}"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "  ", "a\nb", "a\0", "a\u0085b"];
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
