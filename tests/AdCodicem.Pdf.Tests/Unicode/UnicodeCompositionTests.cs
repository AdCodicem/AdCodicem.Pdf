using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Unicode;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Unicode;

/// <summary>What characters compose into is what Unicode's normalization form C says, as the runtime has it.</summary>
public class UnicodeCompositionTests
{
    /// <summary>Letters, syllables and marks that compose, that order one another, that block one another, and that are never made again.</summary>
    private static readonly int[] Parts =
    [
        'a', 'e', 'o', 'U', 'c', '=', 0xEA, 0x1A1, 0x212B, 0x2126, 0x438, 0x3B1, 0x3B7, 0x915, 0x958, 0x9C7, 0x9BE, 0x1025, 0x102E, 0x304B, 0x3099, 0x309A,
        0x1112, 0x1161, 0x11AB, 0x11A7, 0xD55C, 0xD558, 0xF900, 0x2F800, 0x1D15E, 0x11099, 0x110BA, 0x300, 0x301, 0x302, 0x306, 0x308, 0x30B, 0x30C, 0x31B, 0x323, 0x327, 0x338,
        0x340, 0x344, 0x345, 0x34E,
    ];

    [Fact]
    public void Every_character_is_composed_as_unicode_says_and_so_is_what_it_is_made_of()
    {
        var others = new List<string>();

        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (!Rune.IsValid(codePoint) || IsNoCharacter(codePoint) || UnicodeText.IsIgnorable(codePoint))
            {
                continue;
            }

            var alone = char.ConvertFromUtf32(codePoint);
            Hold(alone);
            Hold(alone.Normalize(NormalizationForm.FormD));
        }

        others.Should().BeEmpty();

        void Hold(string text)
        {
            if (Compose(text) != text.Normalize(NormalizationForm.FormC))
            {
                others.Add(CodePoints(text));
            }
        }
    }

    [Fact]
    public void Any_letters_and_marks_are_ordered_and_composed_as_unicode_says()
    {
        var texts = Gen.Elements(Parts).ArrayOf().Resize(7).Where(parts => parts.Length > 0).Select(parts => string.Concat(parts.Select(char.ConvertFromUtf32)));

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(20_000), Prop.ForAll(texts.ToArbitrary(), text =>
            (Compose(text) == text.Normalize(NormalizationForm.FormC)).Label(CodePoints(text))));
    }

    [Fact]
    public void What_shows_nothing_is_left_out_and_counts_for_nothing()
    {
        var composed = new int[UnicodeComposition.Room];

        Compose("e\u200D\u0301\uFE0F").Should().Be("\u00E9");
        UnicodeComposition.Compose("\u200D\uFE0F", composed).Should().Be(0);
        UnicodeComposition.Compose("e" + new string('\u200D', 100) + "\u0301", composed).Should().Be(1);
    }

    [Fact]
    public void More_marks_than_any_writing_has_are_not_composed()
    {
        var composed = new int[UnicodeComposition.Room];

        // The character made of the most, as many times as it is taken.
        UnicodeComposition.Compose(new string('\u1F82', UnicodeComposition.MaxCharacters), composed).Should().Be(UnicodeComposition.MaxCharacters);
        UnicodeComposition.Compose(new string('\u1F82', UnicodeComposition.MaxCharacters + 1), composed).Should().Be(-1);
    }

    private static string Compose(string text)
    {
        var composed = new int[UnicodeComposition.Room];
        var count = UnicodeComposition.Compose(text, composed);
        return string.Concat(composed.Take(count).Select(char.ConvertFromUtf32));
    }

    // The runtime's normalization refuses the noncharacters.
    private static bool IsNoCharacter(int codePoint) => (codePoint & 0xFFFE) == 0xFFFE || codePoint is >= 0xFDD0 and <= 0xFDEF;

    private static string CodePoints(string text) => string.Join(' ', text.EnumerateRunes().Select(rune => rune.Value.ToString("X4", CultureInfo.InvariantCulture)));
}
