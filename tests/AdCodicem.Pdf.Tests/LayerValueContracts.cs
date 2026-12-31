using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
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

/// <summary>What every value object owes its callers, on what a layer we write is named.</summary>
public sealed class PdfLayerNameContract : ValueObjectContract<PdfLayerName, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["Review", " ", "a\nb", "Pièce n° 2", "\ud83d\ude00"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => [""];

    /// <summary>The kit writes what it rejects in JSON, which has no lone surrogate to give back.</summary>
    [Fact]
    public void A_lone_surrogate_is_in_no_name()
    {
        foreach (var value in (string[])["\ud800", "a\udc00", "\ude00\ud83d"])
        {
            PdfLayerName.TryCreate(value, out _, out var validation).Should().BeFalse();
            validation.ErrorMessage.Should().Be("A layer's name holds no lone surrogate, which UTF-16 does not encode.");
        }
    }

    [Fact]
    public void A_name_that_was_not_made_is_refused_where_it_is_given()
    {
#pragma warning disable VO0010 // What a caller without the analyzer may write is what is tested.
        PdfLayerName none = default;
#pragma warning restore VO0010

        FluentActions.Invoking(() => PdfStamp.Watermark("COPY") with { Layer = none }).Should().Throw<ArgumentException>().WithParameterName("Layer");
        FluentActions.Invoking(() => PdfHighlight.Over(new PdfRectangle(0, 0, 9, 9)) with { Layer = none }).Should().Throw<ArgumentException>().WithParameterName("Layer");
    }
}
