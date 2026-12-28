using System.Globalization;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Tests.Unicode;

/// <summary>The scripts of Unicode, as a caller names them and as the library finds a character's.</summary>
public class UnicodeScriptTests
{
    [Theory]
    [InlineData("latn")]
    [InlineData("LATN")]
    [InlineData("Latn")]
    public void A_script_is_named_by_its_code_in_any_case(string code) => ((PdfScript)code).Should().Be(PdfScript.Latin);

    [Theory]
    [InlineData("")]
    [InlineData("Lat")]
    [InlineData("Latin")]
    [InlineData("L4tn")]
    [InlineData("Làtn")]
    public void A_script_s_code_is_four_letters(string code) => PdfScript.TryCreate(code, out _).Should().BeFalse();

    [Theory]
    [InlineData('a', "Latn")]
    [InlineData('é', "Latn")]
    [InlineData('ж', "Cyrl")]
    [InlineData('漢', "Hani")]
    [InlineData('あ', "Hira")]
    [InlineData(0x1F600, "Zyyy")]
    [InlineData(0x301, "Zinh")]
    [InlineData(0x10FFFF, "Zzzz")]
    [InlineData(0, "Zyyy")]
    [InlineData(0xD800, "Zzzz")]
    public void A_character_has_the_script_unicode_gives_it(int codePoint, string code) =>
        UnicodeScript.CodeOf(UnicodeScript.Of(codePoint)).Should().Be(code);

    [Fact]
    public void Every_character_the_runtime_knows_has_a_script_and_no_other()
    {
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            // A private-use or a surrogate code point has none, though it has a category.
            var isAssigned = CharUnicodeInfo.GetUnicodeCategory(codePoint)
                is not (UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate);

            if ((UnicodeScript.Of(codePoint) != UnicodeScript.Unknown) != isAssigned)
            {
                Assert.Fail($"U+{codePoint:X4} has the script {UnicodeScript.CodeOf(UnicodeScript.Of(codePoint))}, and is {CharUnicodeInfo.GetUnicodeCategory(codePoint)}.");
            }
        }
    }

    [Fact]
    public void Every_script_a_caller_names_is_one_of_unicode_s()
    {
        foreach (var script in PdfScript.KnownValues)
        {
            UnicodeScript.CodeOf(UnicodeScript.NumberOf(script.Value)).Should().Be(script.Value);
        }

        UnicodeScript.NumberOf("Qaaa").Should().Be(-1);
        PdfScript.KnownValues.Should().HaveCount(168);
    }

    [Fact]
    public void A_character_a_few_scripts_share_says_which()
    {
        Shared(0x30FC).Should().Equal("Hira", "Kana");
        Shared('a').Should().BeEmpty();
        Shared(' ').Should().BeEmpty();

        static string[] Shared(int codePoint)
        {
            var codes = new List<string>();

            foreach (var script in UnicodeScript.SharedBy(codePoint))
            {
                codes.Add(UnicodeScript.CodeOf(script));
            }

            return [.. codes];
        }
    }
}
