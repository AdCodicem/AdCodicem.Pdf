using System.Globalization;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>The table of line breaks is of the version of Unicode the runtime has.</summary>
public class LineBreakDataTests
{
    [Fact]
    public void Every_character_is_of_the_category_the_runtime_gives_it()
    {
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(codePoint);
            var traits = (LineBreakTraits)LineBreakData.Properties[LineBreakData.Values[(LineBreakData.Blocks[codePoint >> 8] << 8) | (codePoint & 0xFF)]];

            if (traits.HasFlag(LineBreakTraits.Letter) != category <= UnicodeCategory.OtherLetter
                || traits.HasFlag(LineBreakTraits.Digit) != (category == UnicodeCategory.DecimalDigitNumber)
                || (traits.HasFlag(LineBreakTraits.FuturePictograph) && category != UnicodeCategory.OtherNotAssigned))
            {
                Assert.Fail($"U+{codePoint:X4} is {category}, and has the traits {traits}.");
            }
        }
    }
}
