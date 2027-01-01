using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the names programs give the standard fonts say of them.</summary>
public sealed class StandardFamiliesTests
{
    [Theory]
    [InlineData("sans-serif Arial ArialMT Helvetica Helv", "sans-serif")]
    [InlineData("serif Times TimesNewRoman TimesNewRomanPSMT Times-Roman TiRo", "serif")]
    [InlineData("monospace Courier CourierNew CourierNewPSMT Cour", "monospace")]
    [InlineData("Helvetica-Bold Hell Tahoma Calibri Courie Timer", null)]
    public void A_family_is_known_by_the_names_of_the_standard_fonts(string names, string? generic)
    {
        foreach (var name in names.Split(' '))
        {
            StandardFamilies.Of((PdfFontFamily)name)?.Value.Should().Be(generic, name);
            (StandardFamilies.Of((PdfFontFamily)name) is null).Should().Be(generic is null, name);
        }
    }

    [Fact]
    public void A_family_of_several_words_is_known()
    {
        StandardFamilies.Of((PdfFontFamily)"times new roman").Should().Be(PdfFontFamily.Serif);
        StandardFamilies.Of((PdfFontFamily)"COURIER NEW").Should().Be(PdfFontFamily.Monospace);
    }
}
