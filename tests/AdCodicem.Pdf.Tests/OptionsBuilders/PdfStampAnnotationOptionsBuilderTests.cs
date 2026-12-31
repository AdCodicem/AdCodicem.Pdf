using AdCodicem.Pdf.Annotations;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfStampAnnotationOptionsBuilderTests() : OptionsBuilderTests<PdfStampAnnotationOptions, PdfStampAnnotationOptionsBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), options => options with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), options => options with { Name = null }),
    new("Meaning", builder => builder.Meaning(PdfStampName.Approved), options => options with { Meaning = PdfStampName.Approved }),
    new("WithoutMeaning", builder => builder.WithoutMeaning(), options => options with { Meaning = null }),
    new("Saying", builder => builder.Saying("Signed"), options => options with { Contents = "Signed" }),
    new("WithoutContents", builder => builder.WithoutContents(), options => options with { Contents = null }),
    new("At", builder => builder.At(Noon), options => options with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), options => options with { Date = null }),
    new("By", builder => builder.By("Me Martin"), options => options with { Author = "Me Martin" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), options => options with { Author = null }),
    new("About", builder => builder.About("Clause 4"), options => options with { Subject = "Clause 4" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), options => options with { Subject = null }),
    new("Unlocked", builder => builder.Unlocked(), options => options with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), options => options with { IsLocked = true }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));

    protected override PdfStampAnnotationOptionsBuilder Create() => PdfStampAnnotationOptions.CreateBuilder();

    protected override PdfStampAnnotationOptions Defaults => PdfStampAnnotationOptions.Default;

    protected override PdfStampAnnotationOptionsBuilder ToBuilder(PdfStampAnnotationOptions options) => options.ToBuilder();

    protected override PdfStampAnnotationOptions Build(PdfStampAnnotationOptionsBuilder builder) => builder.Build();

    /// <summary>The names are an open set, as a layer's are: one verb takes any of them.</summary>
    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord =>
        [.. PdfStampName.KnownValues.Select(static name => (nameof(PdfStampAnnotationOptions.Meaning), (object)name))];
}
