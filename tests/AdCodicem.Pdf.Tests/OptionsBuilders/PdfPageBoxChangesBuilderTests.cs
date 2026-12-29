using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfPageBoxChangesBuilderTests() : OptionsBuilderTests<PdfPageBoxChanges, PdfPageBoxChangesBuilder>(
    new("KeepMedia", builder => builder.KeepMedia(), options => options with { Media = PdfBoxChange.Keep }),
    new("Media", builder => builder.Media(PdfRectangle.A4), options => options with { Media = PdfBoxChange.Set(PdfRectangle.A4) }),
    new("KeepCrop", builder => builder.KeepCrop(), options => options with { Crop = PdfBoxChange.Keep }),
    new("Crop", builder => builder.Crop(PdfRectangle.A4), options => options with { Crop = PdfBoxChange.Set(PdfRectangle.A4) }),
    new("RemoveCrop", builder => builder.RemoveCrop(), options => options with { Crop = PdfBoxChange.Remove }),
    new("KeepBleed", builder => builder.KeepBleed(), options => options with { Bleed = PdfBoxChange.Keep }),
    new("Bleed", builder => builder.Bleed(PdfRectangle.A4), options => options with { Bleed = PdfBoxChange.Set(PdfRectangle.A4) }),
    new("RemoveBleed", builder => builder.RemoveBleed(), options => options with { Bleed = PdfBoxChange.Remove }),
    new("KeepTrim", builder => builder.KeepTrim(), options => options with { Trim = PdfBoxChange.Keep }),
    new("Trim", builder => builder.Trim(PdfRectangle.A4), options => options with { Trim = PdfBoxChange.Set(PdfRectangle.A4) }),
    new("RemoveTrim", builder => builder.RemoveTrim(), options => options with { Trim = PdfBoxChange.Remove }),
    new("KeepArt", builder => builder.KeepArt(), options => options with { Art = PdfBoxChange.Keep }),
    new("Art", builder => builder.Art(PdfRectangle.A4), options => options with { Art = PdfBoxChange.Set(PdfRectangle.A4) }),
    new("RemoveArt", builder => builder.RemoveArt(), options => options with { Art = PdfBoxChange.Remove }))
{
    /// <summary>The record refuses it: a page has a media box.</summary>
    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfPageBoxChanges.Media), PdfBoxChange.Remove)];

    protected override PdfPageBoxChangesBuilder Create() => PdfPageBoxChanges.CreateBuilder();

    protected override PdfPageBoxChanges Defaults => PdfPageBoxChanges.Default;

    protected override PdfPageBoxChangesBuilder ToBuilder(PdfPageBoxChanges options) => options.ToBuilder();

    protected override PdfPageBoxChanges Build(PdfPageBoxChangesBuilder builder) => builder.Build();
}
