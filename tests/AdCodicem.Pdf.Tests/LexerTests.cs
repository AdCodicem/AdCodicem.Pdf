using System.Text;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

public class LexerTests
{
    [Fact]
    public void Reads_the_structural_delimiters()
    {
        var kinds = Tokenize("[ ] << >> { }");

        kinds.Should().Equal(
        [
            PdfTokenKind.ArrayStart,
            PdfTokenKind.ArrayEnd,
            PdfTokenKind.DictionaryStart,
            PdfTokenKind.DictionaryEnd,
            PdfTokenKind.BraceOpen,
            PdfTokenKind.BraceClose,
        ]);
    }

    [Fact]
    public void Treats_a_comment_as_whitespace()
    {
        var kinds = Tokenize("% a comment\n42");

        kinds.Should().Equal(PdfTokenKind.Integer);
    }

    [Fact]
    public void Ends_the_input_at_a_comment_no_line_end_closes()
    {
        var input = "42 % runs to the end, as %%EOF often does"u8.ToArray();
        var lexer = new PdfLexer(input);

        lexer.Read().Kind.Should().Be(PdfTokenKind.Integer);
        var end = lexer.Read();
        end.Kind.Should().Be(PdfTokenKind.EndOfInput);
        end.Start.Should().Be(input.Length);
        lexer.IsAtEnd.Should().BeTrue();
    }

    [Fact]
    public void Separates_tokens_by_every_white_space_byte_and_either_end_of_line()
    {
        // NUL, tab, form feed, a lone carriage return, CR LF, and a comment that a lone carriage return ends.
        var lexer = new PdfLexer("1\u00002\t3\f4\r5\r\n6 % a comment\r7"u8.ToArray());
        var integers = new List<long>();

        for (var token = lexer.Read(); token.Kind != PdfTokenKind.EndOfInput; token = lexer.Read())
        {
            token.Kind.Should().Be(PdfTokenKind.Integer);
            integers.Add(token.Integer);
        }

        integers.Should().Equal(1, 2, 3, 4, 5, 6, 7);
    }

    [Theory]
    [InlineData("0", 0L)]
    [InlineData("42", 42L)]
    [InlineData("-17", -17L)]
    [InlineData("+17", 17L)]
    [InlineData("--17", -17L)]
    [InlineData("+-17", 17L)]
    [InlineData("0000000016", 16L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-9223372036854775807", -long.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    public void Reads_integers(string text, long expected)
    {
        var lexer = new PdfLexer(Encoding.ASCII.GetBytes(text));
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.Integer);
        token.Integer.Should().Be(expected);
    }

    [Theory]
    [InlineData("34.5", 34.5)]
    [InlineData("-3.62", -3.62)]
    [InlineData("4.", 4.0)]
    [InlineData("-.002", -0.002)]
    [InlineData(".5", 0.5)]
    [InlineData("-0.0", -0.0)]
    [InlineData("0.3", 0.3)]
    [InlineData("0.0123457", 0.0123457)]
    [InlineData("--0.7071", -0.7071)]
    [InlineData("+-841.920044", 841.920044)]
    [InlineData("0.9007199254740992", 0.9007199254740992)]
    [InlineData("0.9007199254740993", 0.9007199254740993)]
    [InlineData("9007199254740993.0", 9007199254740992.0)]
    [InlineData("0.0000000000000000000001", 1e-22)]
    [InlineData("0.00000000000000000000001", 1e-23)]
    public void Reads_a_real_as_the_double_nearest_to_its_decimal(string text, double expected)
    {
        // Either side of 2^53 and of 22 decimals, where the parser's exact division gives way to the framework's parse.
        // Equal bit for bit: -0.0 is not 0.0.
        var lexer = new PdfLexer(Encoding.ASCII.GetBytes(text));
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.Real);
        BitConverter.DoubleToInt64Bits(token.Real).Should().Be(BitConverter.DoubleToInt64Bits(expected));
    }

    [Theory]
    [InlineData("9223372036854775808", 9223372036854775808d)]
    [InlineData("-9223372036854775809", -9223372036854775809d)]
    [InlineData("92233720368547758085", 92233720368547758085d)]
    [InlineData("18446744073709551616", 18446744073709551616d)]
    [InlineData("123456789012345678901234", 1.23456789012345678901234e23)]
    [InlineData("-99999999999999999999.5", -99999999999999999999.5)]
    public void Reads_an_integer_too_large_for_a_long_as_a_real(string text, double expected)
    {
        // Never wrapped: 92233720368547758085 once read as 5, and named object 5 in "92233720368547758085 0 R".
        var lexer = new PdfLexer(Encoding.ASCII.GetBytes(text));
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.Real);
        token.Real.Should().Be(expected);
    }

    [Theory]
    [InlineData("", double.PositiveInfinity)]
    [InlineData("-", double.NegativeInfinity)]
    public void Reads_a_number_past_the_largest_double_as_an_infinity_its_reader_can_tell(string sign, double expected)
    {
        var lexer = new PdfLexer(Encoding.ASCII.GetBytes(sign + "1" + new string('0', 309)));
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.Real);
        token.Real.Should().Be(expected);
    }

    [Fact]
    public void Reads_a_real_below_the_smallest_double_as_zero()
    {
        var lexer = new PdfLexer(Encoding.ASCII.GetBytes("0." + new string('0', 400) + "5"));
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.Real);
        BitConverter.DoubleToInt64Bits(token.Real).Should().Be(0);
    }

    [Fact]
    public void Reads_no_number_in_nothing()
    {
        PdfNumberParser.TryParse([], out _, out _, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(".")]
    [InlineData("-")]
    [InlineData("+-")]
    [InlineData("-.")]
    [InlineData("1.2.3")]
    [InlineData("1..2")]
    [InlineData("5-")]
    [InlineData("1e5")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void Reads_no_number_in_a_run_that_is_not_digits_around_at_most_one_period(string text)
    {
        // The framework would read NaN and Infinity, whatever its style: the parser checks the shape before asking it.
        PdfNumberParser.TryParse(Encoding.ASCII.GetBytes(text), out _, out _, out var isReal).Should().BeFalse();
        isReal.Should().BeFalse();
    }

    [Fact]
    public void Parsing_a_number_allocates_nothing_however_long_it_is()
    {
        // A million digits, read once as an integer past a long and once as a real, both through the framework's parse.
        // The least of a few runs, after a first one: the framework's first parse in a process allocates once, 1,344
        // bytes, as the runtime can on this thread outside the parse. Of runs no collection paused: a collection another
        // test triggers falls in a run often enough, and can have it count bytes the thread never used (#253).
        var integer = Encoding.ASCII.GetBytes(new string('7', 1_000_000));
        var real = Encoding.ASCII.GetBytes("0." + new string('7', 1_000_000));

        var least = Allocations.Least(
            () =>
            {
                var parsed = PdfNumberParser.TryParse(integer, out _, out var large, out _) &
                    PdfNumberParser.TryParse(real, out _, out var small, out _);
                return (Parsed: parsed, Large: large, Small: small);
            },
            out var read);

        read.Parsed.Should().BeTrue();
        read.Large.Should().Be(double.PositiveInfinity);
        read.Small.Should().Be(0.7777777777777778);
        least.Should().Be(0);
    }

    [Fact]
    public void Reads_a_run_that_is_not_a_number_as_a_keyword()
    {
        var lexer = new PdfLexer("12abc"u8.ToArray());
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.Keyword);
    }

    [Fact]
    public void Reads_a_name_with_its_escapes_intact()
    {
        var lexer = new PdfLexer("/Name#20With#20Spaces"u8.ToArray());
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.Name);
        PdfStringDecoder.DecodeName(token.Text, out _).Should().Be("Name With Spaces");
    }

    [Fact]
    public void Reads_an_empty_name()
    {
        var lexer = new PdfLexer("/ 1"u8.ToArray());
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.Name);
        token.Text.Length.Should().Be(0);
    }

    [Fact]
    public void Reads_a_literal_string_with_balanced_parentheses()
    {
        var lexer = new PdfLexer("(outer (inner) still outer)"u8.ToArray());
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.LiteralString);
        Encoding.ASCII.GetString(PdfStringDecoder.DecodeLiteral(token.Text))
            .Should().Be("outer (inner) still outer");
    }

    [Fact]
    public void Reads_a_literal_string_whose_parenthesis_is_escaped()
    {
        var lexer = new PdfLexer(@"(a \) b)"u8.ToArray());
        var token = lexer.Read();

        Encoding.ASCII.GetString(PdfStringDecoder.DecodeLiteral(token.Text)).Should().Be("a ) b");
    }

    [Fact]
    public void Recovers_from_an_unterminated_literal_string()
    {
        var lexer = new PdfLexer("(never closed"u8.ToArray());
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.LiteralString);
        lexer.IsAtEnd.Should().BeTrue();
    }

    [Fact]
    public void Pads_an_odd_hexadecimal_string_with_a_trailing_zero()
    {
        var lexer = new PdfLexer("<901FA>"u8.ToArray());
        var token = lexer.Read();

        token.Kind.Should().Be(PdfTokenKind.HexString);
        PdfStringDecoder.DecodeHex(token.Text, out _, out _).Should().Equal((byte)0x90, 0x1F, 0xA0);
    }

    [Theory]
    [InlineData("FFxyz00GG1", "FF0010", 2, 5)]
    [InlineData("4142-43", "414243", 4, 1)]
    [InlineData("41%42", "4142", 2, 1)]
    [InlineData("41 42\n43\r\t\f\0", "414243", -1, 0)]
    [InlineData("414", "4140", -1, 0)]
    [InlineData("", "", -1, 0)]
    public void Skips_and_counts_the_bytes_of_a_hexadecimal_string_that_are_neither_digits_nor_white_space(
        string raw, string decoded, int firstStray, int strays)
    {
        // ISO 32000-1 (7.3.4.3) lets a hexadecimal string hold white space besides its digits — NUL and form feed among it
        // — and nothing else, a percent sign included: what else it holds is skipped, and counted for the parser to report.
        var bytes = PdfStringDecoder.DecodeHex(Encoding.ASCII.GetBytes(raw), out var first, out var count);

        Convert.ToHexString(bytes).Should().Be(decoded);
        first.Should().Be(firstStray);
        count.Should().Be(strays);
    }

    [Theory]
    [InlineData("A#zzB#4", "A#zzB#4", 1)]
    [InlineData("A#4", "A#4", 1)]
    [InlineData("A#", "A#", 1)]
    [InlineData("A#2", "A#2", 1)]
    [InlineData("#41#zz", "A#zz", 3)]
    [InlineData("A#20B", "A B", -1)]
    [InlineData("A#2f#2F", "A//", -1)]
    [InlineData("A#00B", "A\0B", -1)]
    public void Keeps_a_number_sign_two_hexadecimal_digits_do_not_follow_and_says_where_the_first_lies(string raw, string name, int badEscape)
    {
        // A #00 is an escape, of a byte no name may hold, which the validator reports; it is no escape gone wrong.
        PdfStringDecoder.DecodeName(Encoding.ASCII.GetBytes(raw), out var first).Should().Be(name);
        first.Should().Be(badEscape);
    }

    [Fact]
    public void Ignores_whitespace_inside_a_hexadecimal_string()
    {
        var lexer = new PdfLexer("<48 65\n6C>"u8.ToArray());
        var token = lexer.Read();

        PdfStringDecoder.DecodeHex(token.Text, out _, out _).Should().Equal((byte)0x48, 0x65, 0x6C);
    }

    [Fact]
    public void Decodes_the_octal_and_control_escapes_of_a_literal_string()
    {
        var lexer = new PdfLexer(@"(tab:\t octal:\101 continued:\
end)"u8.ToArray());
        var token = lexer.Read();

        Encoding.ASCII.GetString(PdfStringDecoder.DecodeLiteral(token.Text))
            .Should().Be("tab:\t octal:A continued:end");
    }

    [Fact]
    public void Decodes_a_backspace_and_a_line_continuation_at_either_end_of_line()
    {
        var lexer = new PdfLexer("(back\\bspace cr:\\\rcrlf:\\\r\nend)"u8.ToArray());
        var token = lexer.Read();

        Encoding.ASCII.GetString(PdfStringDecoder.DecodeLiteral(token.Text)).Should().Be("back\bspace cr:crlf:end");
    }

    [Theory]
    [InlineData("<", "FEFF0041004200430044", 1, "", "FEFF0041004200430044", "")]
    [InlineData("<", "48 65\n6C zz 6", 1, "", "48656C60", "")]
    [InlineData("<", "4A", 255, "6", "4A", "60")]
    [InlineData("<", "4A", 256, "6", "4A", "60")]
    [InlineData("<", "4A", 512, "6", "4A", "60")]
    [InlineData("<", "4A", 65_535, "6", "4A", "60")]
    [InlineData("<", "4A", 65_536, "6", "4A", "60")]
    [InlineData("(", @"Total \(net\) 100", 1, "", "546F74616C20286E65742920313030", "")]
    [InlineData("(", "cr:\r\nlf", 1, "", "63723A0A6C66", "")]
    [InlineData("(", "a", 255, "\r", "61", "0A")]
    [InlineData("(", "a", 256, "\r", "61", "0A")]
    [InlineData("(", @"a\(", 300, "", "6128", "")]
    [InlineData("(", "a", 65_535, "\r", "61", "0A")]
    [InlineData("(", "a", 65_536, "\r", "61", "0A")]
    public void Decodes_an_escaped_or_hexadecimal_string_into_one_array_its_exact_length(
        string opening, string written, int times, string ending, string bytes, string endingBytes)
    {
        // A string decodes into a working buffer — on the stack up to 256 bytes, rented up to 64 KB, an array of its own past
        // that — and its bytes are copied out once: the result is the one array the string allocates, but past 64 KB. The
        // rows written several times sit on each side of those sizes, a hexadecimal string's buffer holding half its bytes
        // and one more. Each measure follows a decode, so that a rented buffer the pool did not get back is measured anew.
        var raw = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(written, times)) + ending);
        var expected = Enumerable.Repeat(Convert.FromHexString(bytes), times).SelectMany(unit => unit).Concat(Convert.FromHexString(endingBytes)).ToArray();
        var hexadecimal = opening == "<";
        var buffer = hexadecimal ? (raw.Length / 2) + 1 : raw.Length;
        Func<byte[]> decode = hexadecimal ? () => PdfStringDecoder.DecodeHex(raw, out _, out _) : () => PdfStringDecoder.DecodeLiteral(raw);

        var allocated = Allocations.Least(decode, _ => decode(), out _, out var decoded);

        decoded.Should().Equal(expected);
        allocated.Should().Be(Allocations.Least(Arrays, out _));

        byte[] Arrays()
        {
            if (buffer > 64 * 1024)
            {
                GC.KeepAlive(new byte[buffer]);
            }

            return new byte[expected.Length];
        }
    }

    [Fact]
    public void Decodes_an_escaped_string_of_256_bytes_on_the_stack_and_borrows_nothing_from_the_pool()
    {
        // Before each measure the shared pool's arrays of 256 bytes are taken until it allocates one more, so that a decode
        // renting such an array would allocate it: one of 256 bytes allocates its result alone.
        var raw = Encoding.ASCII.GetBytes(new string('a', 255) + "\r");
        var taken = new List<byte[]>(100_000);

        try
        {
            var allocated = Allocations.Least(() => TakePooledArrays(taken), _ => PdfStringDecoder.DecodeLiteral(raw), out _, out var decoded);

            decoded.Length.Should().Be(256);
            allocated.Should().Be(Allocations.Least(() => new byte[256], out _));
        }
        finally
        {
            foreach (var array in taken)
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(array);
            }
        }
    }

    [Fact]
    public void Drops_a_backslash_that_ends_a_literal_string()
    {
        // An unterminated string can end in the middle of an escape.
        Encoding.ASCII.GetString(PdfStringDecoder.DecodeLiteral("cut\\"u8)).Should().Be("cut");
    }

    [Fact]
    public void Never_loops_on_a_stray_delimiter()
    {
        var kinds = Tokenize(")))");

        kinds.Should().Equal(PdfTokenKind.Unknown, PdfTokenKind.Unknown, PdfTokenKind.Unknown);
    }

    private static List<PdfTokenKind> Tokenize(string text)
    {
        var lexer = new PdfLexer(Encoding.ASCII.GetBytes(text));
        var kinds = new List<PdfTokenKind>();

        while (true)
        {
            var token = lexer.Read();
            if (token.Kind == PdfTokenKind.EndOfInput)
            {
                return kinds;
            }

            kinds.Add(token.Kind);
        }
    }

    /// <summary>Takes arrays of 256 bytes from the shared pool, into <paramref name="taken"/>, until it allocates one.</summary>
    private static int TakePooledArrays(List<byte[]> taken)
    {
        for (var i = 0; i < 10_000; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            taken.Add(System.Buffers.ArrayPool<byte>.Shared.Rent(256));

            if (GC.GetAllocatedBytesForCurrentThread() != before)
            {
                break;
            }
        }

        return taken.Count;
    }
}
