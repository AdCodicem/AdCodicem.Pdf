using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The character classes the lexer and the writer ask about every byte they handle, read from a table (#1072): each byte's
/// classes are the ones ISO 32000-1, 7.2.3 and 7.3.5, give it.
/// </summary>
public class PdfCharactersTests
{
    private static readonly byte[] WhiteSpace = [0x00, 0x09, 0x0A, 0x0C, 0x0D, 0x20];

    private static readonly byte[] Delimiters = "()<>[]{}/%"u8.ToArray();

    [Fact]
    public void Every_byte_has_the_classes_the_specification_gives_it()
    {
        for (var value = 0; value <= byte.MaxValue; value++)
        {
            var character = (byte)value;
            var whiteSpace = Array.IndexOf(WhiteSpace, character) >= 0;
            var delimiter = Array.IndexOf(Delimiters, character) >= 0;

            PdfCharacters.IsWhitespace(character).Should().Be(whiteSpace, "0x{0:X2} is white space only if it is one of the six", value);
            PdfCharacters.IsRegular(character).Should().Be(!whiteSpace && !delimiter, "0x{0:X2} is regular unless it is white space or a delimiter", value);
            PdfCharacters.IsNameVerbatim(character).Should().Be(
                value is > 0x20 and < 0x7F && character != (byte)'#' && !delimiter,
                "a name holds 0x{0:X2} as itself only if it is printable ASCII, not the number sign and not a delimiter",
                value);
        }
    }

    [Fact]
    public void The_white_space_a_span_is_searched_for_is_the_white_space_of_a_byte()
    {
        for (var value = 0; value <= byte.MaxValue; value++)
        {
            var character = (byte)value;

            PdfCharacters.Whitespace.Contains(character).Should().Be(PdfCharacters.IsWhitespace(character), "for 0x{0:X2}", value);
        }
    }
}
