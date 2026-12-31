using AdCodicem.Pdf.Annotations;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfReplyBuilderTests() : OptionsBuilderTests<PdfReply, PdfReplyBuilder>(
    new("Saying", builder => builder.Saying("Agreed"), reply => reply with { Contents = "Agreed" }),
    new("WithoutContents", builder => builder.WithoutContents(), reply => reply with { Contents = null }),
    new("By", builder => builder.By("Me Durand"), reply => reply with { Author = "Me Durand" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), reply => reply with { Author = null }),
    new("About", builder => builder.About("Clause 4"), reply => reply with { Subject = "Clause 4" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), reply => reply with { Subject = null }),
    new("At", builder => builder.At(Noon), reply => reply with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), reply => reply with { Date = null }),
    new("KnownAs", builder => builder.KnownAs("a"), reply => reply with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), reply => reply with { Name = null }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));

    protected override PdfReplyBuilder Create() => PdfReply.CreateBuilder();

    protected override PdfReply Defaults => new();

    protected override PdfReplyBuilder ToBuilder(PdfReply options) => options.ToBuilder();

    protected override PdfReply Build(PdfReplyBuilder builder) => builder.Build();
}
