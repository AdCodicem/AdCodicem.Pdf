using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A default appearance string is a fragment of a content stream: a merge that renames a font of the form's default resources
/// changes the operand of its <c>Tf</c> and nothing else, whatever the spacing, the comments and the strings around it.
/// </summary>
public class DefaultAppearanceTests
{
    private static readonly Dictionary<PdfName, PdfName> HelvRenamed = new() { [PdfName.Get("Helv")] = PdfName.Get("Helv_2") };

    [Theory]
    [InlineData("/Helv 0 Tf 0 g", "/Helv_2 0 Tf 0 g")]
    [InlineData("/Helv  0 Tf 0 g", "/Helv_2  0 Tf 0 g")]
    [InlineData("0 g\n/Helv\t9\rTf", "0 g\n/Helv_2\t9\rTf")]
    [InlineData("/Helv 9 Tf 0 g /Helv 12 Tf", "/Helv_2 9 Tf 0 g /Helv_2 12 Tf")]
    [InlineData("% a comment /Helv 9 Tf\n/Helv 9 Tf", "% a comment /Helv 9 Tf\n/Helv_2 9 Tf")]
    [InlineData("/He#6Cv 10 Tf", "/Helv_2 10 Tf")]
    [InlineData("[/Helv] 0 d /Helv 1.5 Tf", "[/Helv] 0 d /Helv_2 1.5 Tf")]
    [InlineData("<< /Helv 1 >> BDC /Helv 8 Tf EMC", "<< /Helv 1 >> BDC /Helv_2 8 Tf EMC")]
    [InlineData("<48656C76> Tj /Helv 8 Tf", "<48656C76> Tj /Helv_2 8 Tf")]
    [InlineData("/Helv 8 Tf % a comment the string ends in", "/Helv_2 8 Tf % a comment the string ends in")]
    [InlineData("/Helv 8 Tf <", "/Helv_2 8 Tf <")]
    [InlineData("/Helv 8 Tf >", "/Helv_2 8 Tf >")]
    [InlineData("/Helv 8 Tf (a\\", "/Helv_2 8 Tf (a\\")]
    [InlineData("{ } ) > /Helv 8 Tf", "{ } ) > /Helv_2 8 Tf")]
    public void Only_the_font_operand_of_Tf_changes(string written, string expected)
    {
        var rewritten = DefaultAppearance.Rewrite(new PdfString(Encoding.ASCII.GetBytes(written)), HelvRenamed);

        rewritten.Should().NotBeNull();
        Encoding.ASCII.GetString(rewritten!.Bytes.Span).Should().Be(expected);
    }

    [Theory]
    [InlineData("/ZaDb 0 Tf 0 g")]
    [InlineData("(/Helv 0 Tf) Tj")]
    [InlineData("(a \\) /Helv 0 Tf (b)) Tj")]
    [InlineData("/Helv Tf")]
    [InlineData("/Helv 0 /F Tf")]
    [InlineData("/Helv 0 Tff")]
    [InlineData("/Helv 0 Tf0 g")]
    [InlineData("")]
    [InlineData("(/Helv 0 Tf")]
    [InlineData("<48656C76")]
    public void A_string_that_names_no_renamed_font_in_a_Tf_is_left_alone(string written) =>
        DefaultAppearance.Rewrite(new PdfString(Encoding.ASCII.GetBytes(written)), HelvRenamed).Should().BeNull();

    [Fact]
    public void A_long_name_is_read_whole()
    {
        var name = new string('F', 300);
        var renamed = new Dictionary<PdfName, PdfName> { [PdfName.Get(name)] = PdfName.Get("G") };

        var rewritten = DefaultAppearance.Rewrite(new PdfString(Encoding.ASCII.GetBytes($"/{name} 7 Tf")), renamed);

        Encoding.ASCII.GetString(rewritten!.Bytes.Span).Should().Be("/G 7 Tf");
    }

    [Fact]
    public void A_new_name_is_written_with_its_escapes()
    {
        var renamed = new Dictionary<PdfName, PdfName> { [PdfName.Get("F 1")] = PdfName.Get("F 1#_2") };

        var rewritten = DefaultAppearance.Rewrite(new PdfString("/F#201 7 Tf"u8.ToArray()), renamed);

        Encoding.ASCII.GetString(rewritten!.Bytes.Span).Should().Be("/F#201#23_2 7 Tf");
    }

    [Fact]
    public void No_rename_leaves_every_string_alone() =>
        DefaultAppearance.Rewrite(new PdfString("/Helv 0 Tf"u8.ToArray()), new Dictionary<PdfName, PdfName>()).Should().BeNull();

    [Fact]
    public void A_name_escape_cut_short_is_read_as_written()
    {
        var renamed = new Dictionary<PdfName, PdfName> { [PdfName.Get("F#4")] = PdfName.Get("G") };

        var rewritten = DefaultAppearance.Rewrite(new PdfString("/F#4 7 Tf"u8.ToArray()), renamed);

        Encoding.ASCII.GetString(rewritten!.Bytes.Span).Should().Be("/G 7 Tf");
    }
}
