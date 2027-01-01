using System.Globalization;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Tests.Unicode;

/// <summary>The direction of Unicode's characters, as the library finds it.</summary>
public class UnicodeBidiTests
{
    [Theory]
    [InlineData('a', nameof(BidiClass.L))]
    [InlineData('א', nameof(BidiClass.R))]
    [InlineData('ش', nameof(BidiClass.AL))]
    [InlineData('1', nameof(BidiClass.EN))]
    [InlineData('\u0661', nameof(BidiClass.AN))]
    [InlineData('(', nameof(BidiClass.ON))]
    [InlineData('\n', nameof(BidiClass.B))]
    [InlineData(0x2067, nameof(BidiClass.RLI))]
    [InlineData(0x1E900, nameof(BidiClass.R))]
    [InlineData(0x1EE00, nameof(BidiClass.AL))]
    [InlineData(0x10FFFD, nameof(BidiClass.L))]
    public void A_character_has_the_direction_unicode_gives_it(int codePoint, string name) => UnicodeBidi.ClassOf(codePoint).ToString().Should().Be(name);

    [Theory]
    [InlineData(0x05FF, nameof(BidiClass.R))]
    [InlineData(0x1ECBF, nameof(BidiClass.AL))]
    [InlineData(0x20CF, nameof(BidiClass.ET))]
    [InlineData(0x10FFFF, nameof(BidiClass.BN))]
    [InlineData(0x0378, nameof(BidiClass.L))]
    public void A_code_point_no_character_has_yet_is_of_its_block_s_direction(int codePoint, string name) => UnicodeBidi.ClassOf(codePoint).ToString().Should().Be(name);

    [Fact]
    public void Every_letter_has_a_direction()
    {
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(codePoint) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.OtherLetter
                && UnicodeBidi.ClassOf(codePoint) is not (BidiClass.L or BidiClass.R or BidiClass.AL))
            {
                Assert.Fail($"U+{codePoint:X4} is a letter, and is {UnicodeBidi.ClassOf(codePoint)}.");
            }
        }
    }
}
