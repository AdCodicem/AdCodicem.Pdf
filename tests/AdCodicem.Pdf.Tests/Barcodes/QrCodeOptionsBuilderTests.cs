using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Tests.OptionsBuilders;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests.Barcodes;

public sealed class QrCodeOptionsBuilderTests() : OptionsBuilderTests<QrCodeOptions, QrCodeOptionsBuilder>(
    new("CorrectLow", builder => builder.CorrectLow(), options => options with { Correction = QrCodeCorrection.Low }),
    new("CorrectMedium", builder => builder.CorrectMedium(), options => options with { Correction = QrCodeCorrection.Medium }),
    new("CorrectQuartile", builder => builder.CorrectQuartile(), options => options with { Correction = QrCodeCorrection.Quartile }),
    new("CorrectHigh", builder => builder.CorrectHigh(), options => options with { Correction = QrCodeCorrection.High }),
    new("AtLeastVersion", builder => builder.AtLeastVersion(10), options => options with { MinimumVersion = (QrCodeVersion)10 }),
    new("DeclareEncoding", builder => builder.DeclareEncoding(), options => options with { DeclareEncoding = true }),
    new("LeaveEncodingUndeclared", builder => builder.LeaveEncodingUndeclared(), options => options with { DeclareEncoding = false }))
{
    protected override QrCodeOptionsBuilder Create() => QrCodeOptions.CreateBuilder();

    protected override QrCodeOptions Defaults => QrCodeOptions.Default;

    protected override QrCodeOptionsBuilder ToBuilder(QrCodeOptions options) => options.ToBuilder();

    protected override QrCodeOptions Build(QrCodeOptionsBuilder builder) => builder.Build();

    [Fact]
    public void Options_refuse_what_is_none()
    {
        FluentActions.Invoking(() => Defaults with { Correction = (QrCodeCorrection)4 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Correction");
#pragma warning disable VO0010 // The default is what the option has to refuse.
        FluentActions.Invoking(() => Defaults with { MinimumVersion = default }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("MinimumVersion");
#pragma warning restore VO0010
        FluentActions.Invoking(() => Defaults with { MinimumVersion = QrCodeVersion.CreateUnchecked(41) }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("MinimumVersion");
        FluentActions.Invoking(() => QrCodeOptions.CreateBuilder().AtLeastVersion(0)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => QrCodeOptions.CreateBuilder().AtLeastVersion(41)).Should().Throw<ValueObjectException>();
        (Defaults.Correction, (int)Defaults.MinimumVersion, Defaults.DeclareEncoding).Should().Be((QrCodeCorrection.Medium, 1, true));
    }
}
