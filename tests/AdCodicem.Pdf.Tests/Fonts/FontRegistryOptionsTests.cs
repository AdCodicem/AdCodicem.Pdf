using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What the options of a font registry, and of a font of it, refuse to hold.</summary>
public class FontRegistryOptionsTests
{
    [Fact]
    public void A_font_of_no_byte_or_no_name_is_refused()
    {
        FluentActions.Invoking(() => new PdfFontData(ReadOnlyMemory<byte>.Empty)).Should().Throw<ArgumentException>().WithParameterName("bytes");
        FluentActions.Invoking(() => new PdfFontFile(string.Empty)).Should().Throw<ArgumentException>().WithParameterName("path");
        FluentActions.Invoking(() => new PdfFontFolder(string.Empty)).Should().Throw<ArgumentException>().WithParameterName("path");
        FluentActions.Invoking(() => new PdfFontRegistryOptions { Fonts = [null!] }).Should().Throw<ArgumentException>().WithParameterName("Fonts");
    }

    [Fact]
    public void What_a_font_is_taken_for_is_no_default_value()
    {
        var options = new PdfFontOptions { Family = null, Weight = null, Width = null, Slope = null };
        options.Should().Be(PdfFontOptions.Default);

        FluentActions.Invoking(() => options with { Family = default(PdfFontFamily) }).Should().Throw<ArgumentException>().WithParameterName("Family");
        FluentActions.Invoking(() => options with { Weight = default(PdfFontWeight) }).Should().Throw<ArgumentException>().WithParameterName("Weight");
        FluentActions.Invoking(() => options with { Width = default(PdfFontWidth) }).Should().Throw<ArgumentException>().WithParameterName("Width");
        FluentActions.Invoking(() => options with { Slope = (PdfFontSlope)9 }).Should().Throw<ArgumentException>().WithParameterName("Slope");
    }

    [Fact]
    public void A_generic_family_stands_for_families_of_fonts_alone_and_a_script_for_any()
    {
        var builder = PdfFontRegistryOptions.CreateBuilder();

        FluentActions.Invoking(() => builder.UseForSerif()).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => builder.UseForSerif(default(PdfFontFamily))).Should().Throw<ArgumentException>().WithMessage("*default value*");
        FluentActions.Invoking(() => builder.UseForSansSerif(PdfFontFamily.Serif)).Should().Throw<ArgumentException>().WithMessage("*generic*");
        FluentActions.Invoking(() => builder.UseForMonospace(PdfFontFamily.Monospace)).Should().Throw<ArgumentException>().WithMessage("*generic*");
        FluentActions.Invoking(() => builder.UseForScript(PdfScript.Han)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => builder.UseForScript((PdfScript)"Zyyy", PdfFontFamily.Serif)).Should().Throw<ArgumentException>().WithMessage("*Zyyy*");
        builder.UseForScript(PdfScript.Han, PdfFontFamily.Serif).Build().ScriptFamilies[PdfScript.Han].Should().Equal(PdfFontFamily.Serif);
    }

    [Fact]
    public void Nothing_missing_is_taken()
    {
        FluentActions.Invoking(() => new PdfFontRegistryOptions { Fonts = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfFontRegistryOptions { SerifFamilies = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfFontRegistryOptions { ScriptFamilies = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfFontRegistryOptions { Limits = null! }).Should().Throw<ArgumentNullException>();
    }
}
