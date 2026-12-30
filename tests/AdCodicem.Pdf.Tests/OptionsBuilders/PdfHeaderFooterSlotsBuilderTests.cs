using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfHeaderFooterSlotsBuilderTests() : OptionsBuilderTests<PdfHeaderFooterSlots, PdfHeaderFooterSlotsBuilder>(
    new("Left", builder => builder.Left("{title}"), slots => slots with { Left = (PdfStampText)"{title}" }),
    new("Center", builder => builder.Center("DRAFT"), slots => slots with { Center = (PdfStampText)"DRAFT" }),
    new("Right", builder => builder.Right("{page} / {pages}"), slots => slots with { Right = (PdfStampText)"{page} / {pages}" }),
    new("WithoutLeft", builder => builder.WithoutLeft(), slots => slots with { Left = null }),
    new("WithoutCenter", builder => builder.WithoutCenter(), slots => slots with { Center = null }),
    new("WithoutRight", builder => builder.WithoutRight(), slots => slots with { Right = null }))
{
    protected override PdfHeaderFooterSlotsBuilder Create() => PdfHeaderFooterSlots.CreateBuilder();

    protected override PdfHeaderFooterSlots Defaults => PdfHeaderFooterSlots.Empty;

    protected override PdfHeaderFooterSlotsBuilder ToBuilder(PdfHeaderFooterSlots options) => options.ToBuilder();

    protected override PdfHeaderFooterSlots Build(PdfHeaderFooterSlotsBuilder builder) => builder.Build();

    /// <summary>A slot of an instance is taken back without building the two others again.</summary>
    [Fact]
    public void A_slot_is_taken_back_alone()
    {
        var slots = Create().Left("a").Center("b").Right("c").Build();
        slots.ToBuilder().WithoutLeft().Build().Should().Be(slots with { Left = null });
        slots.ToBuilder().WithoutCenter().Build().Should().Be(slots with { Center = null });
        slots.ToBuilder().WithoutRight().Build().Should().Be(slots with { Right = null });
        slots.ToBuilder().WithoutLeft().WithoutCenter().WithoutRight().Build().Should().Be(Defaults);
    }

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
