using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfHeaderFooterSlotsBuilderTests() : OptionsBuilderTests<PdfHeaderFooterSlots, PdfHeaderFooterSlotsBuilder>(
    new("Left", builder => builder.Left("{title}"), slots => slots with { Left = (PdfStampText)"{title}" }),
    new("Center", builder => builder.Center("DRAFT"), slots => slots with { Center = (PdfStampText)"DRAFT" }),
    new("Right", builder => builder.Right("{page} / {pages}"), slots => slots with { Right = (PdfStampText)"{page} / {pages}" }))
{
    protected override PdfHeaderFooterSlotsBuilder Create() => PdfHeaderFooterSlots.CreateBuilder();

    protected override PdfHeaderFooterSlots Defaults => PdfHeaderFooterSlots.Empty;

    protected override PdfHeaderFooterSlotsBuilder ToBuilder(PdfHeaderFooterSlots options) => options.ToBuilder();

    protected override PdfHeaderFooterSlots Build(PdfHeaderFooterSlotsBuilder builder) => builder.Build();

    [Fact]
    public void A_slot_says_something_a_header_or_a_footer_can_say()
    {
        FluentActions.Invoking(() => Defaults with { Left = default(PdfStampText) }).Should().Throw<ArgumentException>().WithMessage("*says something*");
        FluentActions.Invoking(() => Defaults with { Center = (PdfStampText)" " }).Should().Throw<ArgumentException>().WithMessage("*says something*");
        FluentActions.Invoking(() => Defaults with { Right = (PdfStampText)"p. {piece-page}" }).Should().Throw<ArgumentException>().WithMessage("*position 3*exhibit*");
        FluentActions.Invoking(() => Create().Left(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Center(" ")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Create().Right("{piece}")).Should().Throw<ArgumentException>().WithMessage("*exhibit*");
        FluentActions.Invoking(() => Create().Right("{date}")).Should().Throw<ValueObjectException>();
        (Create().Left("a").Build() with { Left = null }).IsEmpty.Should().BeTrue();
        Create().Center("a").Build().IsEmpty.Should().BeFalse();
        Create().Right("a").Build().IsEmpty.Should().BeFalse();
    }
}
