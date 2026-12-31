using AdCodicem.Pdf.Layers;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests;

/// <summary>What every value object owes its callers, on what a layer is meant for.</summary>
public sealed class PdfLayerIntentContract : ValueObjectContract<PdfLayerIntent, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["View", "Design", "All", "Other intent", "\u00ff"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0", "\u0100", new string('a', 128)];
}

/// <summary>What every value object owes its callers, on what a layer holds.</summary>
public sealed class PdfLayerContentKindContract : ValueObjectContract<PdfLayerContentKind, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["Artwork", "Technical", "Map"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0", "\u0100", new string('a', 128)];
}

/// <summary>What every value object owes its callers, on what a layer made for printing holds.</summary>
public sealed class PdfLayerPrintKindContract : ValueObjectContract<PdfLayerPrintKind, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["Trapping", "PrintersMarks", "Watermark", "Folds"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "a\0", "\u0100", new string('a', 128)];
}
