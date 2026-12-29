using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfStampBuilderTests() : OptionsBuilderTests<PdfStamp, PdfStampBuilder>(
    new("Line", builder => builder.Line("DRAFT"), stamp => stamp with { Elements = [.. stamp.Elements, new PdfStampLine("DRAFT")] }),
    new("Line", builder => builder.Line("DRAFT", Large), stamp => stamp with { Elements = [.. stamp.Elements, new PdfStampLine("DRAFT", Large)] }),
    new("OnEveryPage", builder => builder.OnEveryPage(), stamp => stamp with { Pages = PdfPageSelection.EveryPage }),
    new("OnPages", builder => builder.OnPages(0..3, 5), stamp => stamp with { Pages = PdfPageSelection.Create(0..3, 5) }),
    new("Over", builder => builder.Over(), stamp => stamp with { Depth = PdfMarkDepth.Over }),
    new("Under", builder => builder.Under(), stamp => stamp with { Depth = PdfMarkDepth.Under }))
{
    private static readonly PdfTextStyle Large = PdfTextStyle.CreateBuilder().OfSize(30).Build();

    protected override PdfStampBuilder Create() => PdfStamp.CreateBuilder().Line("COPY");

    protected override PdfStamp Defaults => new([new PdfStampLine("COPY")]);

    protected override PdfStampBuilder ToBuilder(PdfStamp options) => options.ToBuilder();

    protected override PdfStamp Build(PdfStampBuilder builder) => builder.Build();

    [Fact]
    public void A_stamp_with_nothing_on_it_or_on_no_page_is_not_built()
    {
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Build()).Should().Throw<InvalidOperationException>().WithMessage("*nothing on it*");
        FluentActions.Invoking(() => new PdfStamp([])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStamp([null!])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStamp(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Pages = PdfPageSelection.Create() }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Defaults with { Pages = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().OnPages()).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Defaults with { Depth = (PdfMarkDepth)2 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Line(" ")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Line("COPY", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfStampLine("COPY") { Style = null! }).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Two_stamps_that_hold_the_same_are_equal()
    {
        var stamp = PdfStamp.CreateBuilder().Line("COPY").Line("of the original").Under().Build();
        var same = PdfStamp.CreateBuilder().Line("COPY").Line("of the original").Under().Build();
        same.Should().Be(stamp);
        same.GetHashCode().Should().Be(stamp.GetHashCode());
        (stamp with { Depth = PdfMarkDepth.Over }).Should().NotBe(stamp);
        (stamp with { Pages = PdfPageSelection.Create(0) }).Should().NotBe(stamp);
        (stamp with { Elements = [stamp.Elements[0]] }).Should().NotBe(stamp);
        stamp.Equals(null).Should().BeFalse();
    }
}
