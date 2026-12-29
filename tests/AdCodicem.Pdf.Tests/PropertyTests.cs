using System.Globalization;
using System.Numerics;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Statements that must hold for <em>every</em> input, checked against generated data rather than against
/// a table of examples someone thought of.
/// </summary>
/// <remarks>
/// A different instrument from <see cref="FuzzingTests"/>, not a duplicate of it. Mutation fuzzing starts
/// from real documents and damages them, so it explores the neighborhood of files that exist. A
/// generator starts from nothing and reaches shapes no producer writes: an empty buffer, a file of
/// nothing but delimiters, a number carrying forty signs. The two find different defects.
///
/// Runs are seeded, so the suite is deterministic and a failure replays exactly — the same reason the
/// mutation campaign prints its seed. Both the seed and the number of cases are overridable through
/// <c>ADCODICEM_PROPERTY_SEED</c> and <c>ADCODICEM_PROPERTY_TESTS</c>, which is what a longer campaign uses.
/// </remarks>
public class PropertyTests
{
    /// <summary>Cases per property when nothing says otherwise: enough for a commit, not for a campaign.</summary>
    private const int DefaultCases = 200;

    private const ulong DefaultSeed = 0x5EED_1729UL;

    /// <summary>Where the data the rule for object headers reads starts in the file the properties read it from.</summary>
    private const long HeaderDataStart = 100;

    /// <summary>
    /// The second half of FsCheck's random state. It must be odd — FsCheck rejects an even gamma outright —
    /// which is why it is a constant here and only the seed is taken from the environment.
    /// </summary>
    private const ulong Gamma = 0x9E37_79B9_7F4A_7C15UL;

    private static int Cases =>
        int.TryParse(Environment.GetEnvironmentVariable("ADCODICEM_PROPERTY_TESTS"), out var value) && value > 0
            ? value
            : DefaultCases;

    private static ulong Seed =>
        ulong.TryParse(Environment.GetEnvironmentVariable("ADCODICEM_PROPERTY_SEED"), out var value)
            ? value
            : DefaultSeed;

    /// <summary>The settings of a run: fixed on a commit, set by the environment on a campaign.</summary>
    internal static Config Settings =>
        Config.QuickThrowOnFailure
            .WithMaxTest(Cases)
            .WithReplay(Seed, Gamma)
            .WithQuietOnSuccess(true);

    /// <summary>Arbitrary byte buffers — the shape every byte that reaches this library arrives in.</summary>
    private static Arbitrary<byte[]> Buffers => ArbMap.Default.ArbFor<byte[]>().Filter(bytes => bytes is not null);

    /// <summary>What a number may start with: no sign, one, or the two some generators write, the first of which decides.</summary>
    private static Gen<string> Signs => Gen.Elements(string.Empty, "-", "+", "--", "+-", "-+");

    /// <summary>
    /// Pieces lines and the data of a stream are made of, for the rule for object headers: numbers, white space and ends of
    /// line, comments, strings and the other delimiters, keywords, a sign and a backslash, and a colon, the byte right after
    /// the digits, alone and after a 9. <c>10</c> puts a 1 right before a 0, which no concatenation of the other numbers
    /// does (#158).
    /// </summary>
    private static Gen<string> HeaderPieces => Gen.Elements(
        "12", "0", "00", "4", "10", "65536", "2147483648", "99999999999999999999", " ", "  ", "\t", "\0", "\n", "\r", "\r\n",
        "%", "% c", "%%", "(", ")", "\\", "<", "<<", ">", ">>", "/A", "[", "]", "{", "}", "x", ":", "9:", "+", "-", ".", "obj",
        "obj ", "endobj", "objx", "R");

    /// <summary>Strings of up to forty pieces.</summary>
    private static Gen<string> HeaderTexts =>
        from count in Gen.Choose(0, 40)
        from pieces in Gen.ArrayOf(HeaderPieces, count)
        select string.Concat(pieces);

    /// <summary>What may lie between an object header's tokens, white space and comments, or what only looks like it.</summary>
    private static Gen<string> HeaderSeparators => Gen.Elements(
        " ", "  ", "\n", "\r", "\r\n", " % c\n", "%\n", "% 7 %\r", "\n% c\n", "\n%\n\n", " (x) ", " % (\n", "x", ":",
        string.Empty);

    /// <summary>
    /// Text shaped as an object header, comments between its tokens or not, and the byte after its obj. A generation of
    /// 100000 passes 65,535 only through the zeros after its 1.
    /// </summary>
    private static Gen<string> HeaderLike =>
        from number in Gen.Elements("12", "4", "0", "007", "10", "65536", "2147483648", "x4", "+4")
        from first in HeaderSeparators
        from generation in Gen.Elements("0", "00", "65535", "65536", "100000", "+0", "x")
        from second in HeaderSeparators
        from after in Gen.Elements(" ", "\n", "x", "%", string.Empty)
        select number + first + generation + second + "obj" + after;

    /// <summary>Strings of up to twelve pieces, each a header's shape or one of the pieces lines are made of.</summary>
    private static Gen<string> HeaderLikeTexts =>
        from count in Gen.Choose(0, 12)
        from pieces in Gen.ArrayOf(Gen.OneOf(HeaderPieces, HeaderLike), count)
        select string.Concat(pieces);

    [Fact]
    public void The_lexer_terminates_on_any_bytes_and_stays_inside_the_buffer()
    {
        Check.One(Settings, Prop.ForAll(Buffers, bytes =>
        {
            // Every token but the last consumes at least one byte, so a lexer that is making progress
            // cannot produce more tokens than the buffer has bytes. Anything past that bound is a loop,
            // which is the denial of service invariant 4 forbids rather than a wrong answer.
            var budget = bytes.Length + 1;
            var lexer = new PdfLexer(bytes);
            var previousEnd = 0;

            for (var read = 0; read < budget; read++)
            {
                var token = lexer.Read();

                if (token.Kind == PdfTokenKind.EndOfInput)
                {
                    return true;
                }

                if (token.Start < previousEnd || token.End <= token.Start || token.End > bytes.Length)
                {
                    return false;
                }

                previousEnd = token.End;
            }

            return false;
        }));
    }

    [Fact]
    public void A_quote_of_the_file_is_printable_ascii_on_one_line_and_bounded_whatever_the_bytes()
    {
        Check.One(Settings, Prop.ForAll(Buffers, bytes =>
        {
            // A name or keyword holds any byte the file chose; what a message repeats of it holds none a terminal
            // or a log could take for something else, and never more than the bound's worth (#159).
            var keyword = FileQuote.Keyword(bytes);
            var name = FileQuote.Name(PdfName.Get(Encoding.Latin1.GetString(bytes)));
            const int Longest = 1 + (3 * FileQuote.MaxBytes) + 48;

            return keyword.All(c => c is >= ' ' and <= '~') && name.All(c => c is >= ' ' and <= '~') &&
                keyword.Length <= Longest && name.Length <= Longest;
        }));
    }

    [Fact]
    public void What_an_object_says_of_itself_is_printable_ascii_on_one_line_and_bounded_whatever_the_bytes()
    {
        // Up to 600 bytes, past the 127 a description shows.
        var longer =
            from length in Gen.Choose(0, 600)
            from values in Gen.ArrayOf(Gen.Choose(0, 255), length)
            select values.Select(value => (byte)value).ToArray();

        Check.One(Settings, Prop.ForAll(Gen.OneOf(Buffers.Generator, longer).ToArbitrary(), bytes =>
        {
            // A name, a dictionary and a stream typed by it, and a string in either encoding, hold any byte the file
            // chose; what their ToString gives a debugger or a log holds none a terminal could take for something else,
            // and never more than the bound's worth (#212).
            var name = PdfName.Get(Encoding.Latin1.GetString(bytes));
            var described = new[]
            {
                name.ToString(),
                Dictionaries.Of((PdfName.Type, name)).ToString(),
                new PdfStream(Dictionaries.Of((PdfName.Subtype, name)), PdfStreamData.FromMemory(bytes)).ToString(),
                new PdfString(bytes).ToString(),
                new PdfString((byte[])[0xFE, 0xFF, .. bytes]).ToString(),
            };
            const int Longest = 2 + (6 * FileQuote.MaxBytes) + 48;

            return described.All(text => text.All(c => c is >= ' ' and <= '~') && text.Length <= Longest);
        }));
    }

    [Fact]
    public void A_quote_of_a_name_of_at_most_127_bytes_reads_back_as_that_name()
    {
        Check.One(Settings, Prop.ForAll(Buffers, bytes =>
        {
            // The quote is the name as a writer writes it: lexed and decoded, it gives the bytes it quotes.
            var value = Encoding.Latin1.GetString(bytes.AsSpan(0, Math.Min(bytes.Length, FileQuote.MaxBytes)));
            var quote = Encoding.ASCII.GetBytes(FileQuote.Name(PdfName.Get(value)));
            var lexer = new PdfLexer(quote);
            var token = lexer.Read();

            return token.Kind == PdfTokenKind.Name && token.End == quote.Length &&
                PdfStringDecoder.DecodeName(token.Text, out _) == value;
        }));
    }

    [Fact]
    public void The_parser_answers_for_any_bytes_without_leaving_the_buffer()
    {
        Check.One(Settings, Prop.ForAll(Buffers, bytes =>
        {
            // Below the level where failure is expressed as an exception: whatever the bytes are, the
            // parser reports through diagnostics, returns an object, and leaves its position somewhere
            // inside the input it was given.
            var diagnostics = new PdfDiagnostics();
            var parser = new PdfObjectParser(bytes, diagnostics: diagnostics);
            _ = parser.ParseObject();

            return parser.Position >= 0 && parser.Position <= bytes.Length;
        }));
    }

    [Fact]
    public void A_buffer_that_ends_at_a_window_s_edge_reports_nothing_of_the_end_of_the_data()
    {
        Check.One(Settings, Prop.ForAll(Buffers, bytes =>
        {
            // Whatever the bytes are, a parser told they end at a window's edge, rather than where the data does, reports no
            // construct left open: the reader reads them again through a larger window, or reports the guard instead.
            var diagnostics = new PdfDiagnostics();
            var parser = new PdfObjectParser(bytes, diagnostics: diagnostics, endsData: false);
            _ = parser.ParseObject();

            return !diagnostics.Contains(PdfDiagnosticCode.SyntaxTruncatedObject);
        }));
    }

    [Fact]
    public void What_a_window_reports_of_its_syntax_the_whole_data_reports_too_in_the_same_order()
    {
        // ADR 34: a window that is not the end of the data reports nothing of the token its edge cuts, nor of what follows
        // once the parse met the edge; what it met before the edge is the data's, and the whole data reports it too, at the
        // same place and in the same order — a key given again among them, whose value the edge cut, which its message says.
        // The syntax is drawn from fragments of PDF's, so that containers, strings, names, references and endobj meet the
        // edge at every byte.
        var fragments = Gen.Elements(
            "[", "]", "<<", ">>", "(", ")", "<", ">", "/A", "/B#2", "#", "1", "0", " ", "R", "endobj", "true", "\\", "%x\n", "\n", "41", "x", "stream\n");
        var cases =
            from count in Gen.Choose(1, 16)
            from parts in Gen.ArrayOf(fragments, count)
            let text = string.Concat(parts)
            from cut in Gen.Choose(0, text.Length)
            select (text, cut);

        // Each case parses a few dozen bytes twice: ten times the cases of a property cost less than one of the others.
        Check.One(Settings.WithMaxTest(10 * Cases), Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var bytes = Encoding.ASCII.GetBytes(drawn.text);
            var whole = new PdfDiagnostics();
            var window = new PdfDiagnostics();
            _ = new PdfObjectParser(bytes, diagnostics: whole).ParseObject();
            _ = new PdfObjectParser(bytes.AsMemory(0, drawn.cut), diagnostics: window, endsData: false).ParseObject();

            var made = whole.Where(entry => entry.Code.Value.StartsWith("syntax.", StringComparison.Ordinal)).Select(entry => (entry.Code, entry.Position)).ToList();
            var next = 0;

            foreach (var entry in window.Where(entry => entry.Code.Value.StartsWith("syntax.", StringComparison.Ordinal)))
            {
                next = made.IndexOf((entry.Code, entry.Position), next) + 1;

                if (next == 0)
                {
                    return false;
                }
            }

            return true;
        }));
    }

    [Fact]
    public void A_text_string_survives_being_written_and_read_back()
    {
        // A third of the texts in printable ASCII; a third over the 40 characters PDFDocEncoding holds outside Latin-1, the
        // tab, the line feed and the carriage return, Latin-1's upper half and the first characters of a byte order mark;
        // a third over every Unicode scalar value: control characters and the rest of ASCII, Latin-1's upper half, the rest
        // of the basic plane on either side of the surrogates, the planes above it as surrogate pairs, and the edges of each
        // range, byte order marks included. FsCheck's own strings never pass U+007F (#158). Drawn as scalar values, a text
        // holds no unpaired surrogate, which is not text — no encoding round-trips one —, and no U+001B, which opens a
        // language escape a reader removes: both sit outside the property's domain. A text every character of which has a
        // code in PDFDocEncoding, and whose first bytes would read as no byte order mark, is written a byte per character;
        // any other in UTF-16BE behind its mark, FE FF.
        var printable = Gen.Choose(0x20, 0x7E);
        var documentEncoded = Gen.OneOf(
            Gen.Elements(TextStringTests.PdfDocEncodingOutsideLatin1.Select(character => (int)character).ToArray()),
            Gen.Elements(0x09, 0x0A, 0x0D, 0xEF, 0xBB, 0xBF, 0xFE, 0xFF),
            Gen.Choose(0xA1, 0xFF));
        var scalar = Gen.OneOf(
            Gen.Choose(0x00, 0x7F),
            Gen.Choose(0x80, 0xFF),
            Gen.Choose(0x100, 0xD7FF),
            Gen.Choose(0xE000, 0xFFFF),
            Gen.Choose(0x10000, 0x10FFFF),
            Gen.Elements(0x00, 0x1F, 0x7F, 0x80, 0xFE, 0xFF, 0x100, 0xD7FF, 0xE000, 0xFEFF, 0xFFFE, 0xFFFF, 0x10000, 0x10FFFF));
        var texts =
            from characters in Gen.Elements(printable, documentEncoded, scalar)
            from count in Gen.Choose(0, 40)
            from values in Gen.ArrayOf(characters.Where(value => value != 0x1B), count)
            select string.Concat(values.Select(char.ConvertFromUtf32));

        Check.One(Settings, Prop.ForAll(texts.ToArbitrary(), value =>
        {
            var written = PdfString.FromText(value);
            var unicode = !value.All(TextStringTests.HasPdfDocEncodingCode)
                || value.StartsWith("\u00FE\u00FF", StringComparison.Ordinal)
                || value.StartsWith("\u00FF\u00FE", StringComparison.Ordinal)
                || value.StartsWith("\u00EF\u00BB\u00BF", StringComparison.Ordinal);

            return written.ToText() == value
                && written.Bytes.Span.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]) == unicode
                && written.Length == (unicode ? 2 + (2 * value.Length) : value.Length);
        }));
    }

    [Fact]
    public void Any_bytes_read_as_text_without_throwing_and_as_many_characters_as_described()
    {
        // Strings of arbitrary bytes, a third behind each byte order mark, with U+001B written often enough in every encoding
        // to open, close and leave open escapes. Whatever they hold, reading them gives a text, and the description shows that
        // text — checked where what it shows needs no escape — and counts the characters it holds.
        var bytes = Gen.Choose(0, 255).Select(value => (byte)value);
        var marks = Gen.Elements<byte[]>([], [0xFE, 0xFF], [0xFF, 0xFE], [0xEF, 0xBB, 0xBF]);
        var content = Gen.OneOf(bytes, Gen.Constant((byte)0x1B), Gen.Constant((byte)0x00));
        var strings =
            from mark in marks
            from count in Gen.Choose(0, 300)
            from body in Gen.ArrayOf(content, count)
            select new PdfString(mark.Concat(body).ToArray());

        Check.One(Settings, Prop.ForAll(strings.ToArbitrary(), value =>
        {
            var text = value.ToText();
            var described = value.ToString();

            var shown = text[..Math.Min(text.Length, 127)];
            var plain = shown.All(character => character is >= ' ' and <= '~' and not '"' and not '\\');

            return text.Length <= value.Length
                && (!plain || described.StartsWith("\"" + shown + "\"", StringComparison.Ordinal))
                && (text.Length <= 127
                    ? !described.Contains(" (the first ", StringComparison.Ordinal)
                    : described.EndsWith(string.Create(CultureInfo.InvariantCulture, $" of {text.Length} characters)"), StringComparison.Ordinal));
        }));
    }

    [Fact]
    public void The_integer_parser_reads_every_long_and_never_wraps_past_one()
    {
        // Runs of 1 to 25 digits and of 300 to 320, around where a long and a double end, leading zeros included; every
        // value 64 bits hold; and long.MaxValue and long.MinValue, give or take 20. Within a long, the integer written;
        // past one, a real: the double nearest to it, an infinity past double.MaxValue. The signs are the doubled ones
        // some generators emit, the first of which decides.
        var runs = Gen.OneOf(Gen.Choose(1, 25), Gen.Choose(300, 320))
            .SelectMany(length => Gen.ArrayOf(Gen.Choose(0, 9), length))
            .Select(digits => string.Concat(digits));
        var bits = Gen.Zip(Gen.Choose(int.MinValue, int.MaxValue), Gen.Choose(int.MinValue, int.MaxValue))
            .Select(halves => BigInteger.Abs(((long)halves.Item1 << 32) | (uint)halves.Item2).ToString(CultureInfo.InvariantCulture));
        var edges = Gen.Choose(-20, 20)
            .Select(offset => (new BigInteger(long.MaxValue) + offset).ToString(CultureInfo.InvariantCulture));
        var cases = Gen.Zip(Signs, Gen.OneOf(runs, bits, edges));

        Check.One(Settings, Prop.ForAll(cases.ToArbitrary(), written =>
        {
            var (sign, magnitude) = written;
            var negative = sign.StartsWith('-');
            var value = BigInteger.Parse(magnitude, CultureInfo.InvariantCulture) * (negative ? -1 : 1);
            var parsed = PdfNumberParser.TryParse(Encoding.ASCII.GetBytes(sign + magnitude), out var integer, out var real, out var isReal);

            if (value >= long.MinValue && value <= long.MaxValue)
            {
                return parsed && !isReal && integer == (long)value;
            }

            var nearest = double.Parse(magnitude, NumberStyles.None, CultureInfo.InvariantCulture);
            return parsed && isReal && SameBits(real, negative ? -nearest : nearest);
        }));
    }

    [Fact]
    public void The_real_parser_reads_the_double_nearest_to_the_decimal()
    {
        // Doubles from 1e-10 to 1e30, written as M03 writes a real it computes — their shortest decimal, expanded, with
        // a period; the decimals below 1 that matrices, colors and opacities are made of, with 1 to 17 significant digits
        // and up to 9 zeros after the period; and mantissas either side of 2^53, or of a few digits, with 0 to 25
        // decimals, either side of where the parser's exact division gives way to the framework's parse. Equal bit for
        // bit, -0.0 included, to the framework's parse of the same decimal with one sign.
        var drawn = Gen.Choose(0, int.MaxValue).Select(step => Expanded(Math.Pow(10, -10 + (40d * step / int.MaxValue))));
        var belowOne =
            from lead in Gen.Elements("0", string.Empty)
            from zeros in Gen.Choose(0, 9)
            from significant in Gen.Choose(1, 17)
            from digits in Gen.ArrayOf(Gen.Choose(0, 9), significant)
            select lead + "." + new string('0', zeros) + string.Concat(digits);
        var boundary =
            from mantissa in Gen.OneOf(Gen.Choose(-20, 20).Select(offset => (1L << 53) + offset), Gen.Choose(0, 999).Select(small => (long)small))
            from decimals in Gen.Choose(0, 25)
            select WithDecimals(mantissa.ToString(CultureInfo.InvariantCulture), decimals);
        var cases = Gen.Zip(Signs, Gen.OneOf(drawn, belowOne, boundary));

        Check.One(Settings, Prop.ForAll(cases.ToArbitrary(), written =>
        {
            var (sign, magnitude) = written;
            var nearest = double.Parse(magnitude, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

            return PdfNumberParser.TryParse(Encoding.ASCII.GetBytes(sign + magnitude), out _, out var real, out var isReal)
                && isReal
                && SameBits(real, sign.StartsWith('-') ? -nearest : nearest);
        }));
    }

    [Fact]
    public void A_real_describes_itself_as_a_decimal_that_reads_back_to_its_bits()
    {
        // Any finite double, drawn from all 64 of its bits: what it says of itself has a period and no exponent, stays
        // within 327 characters, and reads back to the same bits, -0.0 included.
        var doubles =
            from high in Gen.Choose(int.MinValue, int.MaxValue)
            from low in Gen.Choose(int.MinValue, int.MaxValue)
            let value = BitConverter.Int64BitsToDouble(((long)high << 32) | (uint)low)
            where double.IsFinite(value)
            select value;

        Check.One(Settings, Prop.ForAll(doubles.ToArbitrary(), value =>
        {
            var described = new PdfReal(value).ToString();
            var read = double.Parse(
                described, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

            return described.Contains('.', StringComparison.Ordinal) && described.Length <= 327 && SameBits(read, value);
        }));
    }

    [Fact]
    public void An_object_reads_the_same_wherever_the_window_edge_falls_in_it()
    {
        // WindowEdgeTests slides a few fixed objects across the reader's 8 KB window one byte at a time.
        // Here the objects are drawn — values nested and escaped, alone or in a dictionary, an array or a
        // stream — and the edge falls anywhere after the filler that pushes them to it: the reader must
        // find what the parser finds when it sees the whole object, and report what that parse reports.
        var cases =
            from shape in ObjectsAround(PdfValues(depth: 3))
            from cut in Gen.Choose(-2, shape.After.Length + "\nendobj\n".Length + 2)
            select (shape.Before, shape.After, cut);

        Check.One(Settings, Prop.ForAll(cases.ToArbitrary(), c =>
        {
            var filler = PdfFileReader.InitialObjectWindow - "5 0 obj\n".Length - c.Before.Length - c.cut;

            return filler < 0 || WindowEdgeTests.ReadAndCompare(c.Before + new string('x', filler) + c.After) is null;
        }));
    }

    [Fact]
    public void A_line_lexed_through_any_reads_ends_in_the_tokens_the_lexer_reads_from_its_start()
    {
        // A line the rule for object headers lexes is read a piece at a time, as the reads of a search part it, and gives
        // the same last two tokens as the lexer a load reads with, reading the line whole from its start (#261).
        var cases =
            from text in HeaderTexts
            from count in Gen.Choose(0, 6)
            from cuts in Gen.ArrayOf(Gen.Choose(0, 200), count)
            select (Line: text.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal), Cuts: cuts);

        Check.One(Settings, Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var (line, at) = drawn;
            var bytes = Encoding.Latin1.GetBytes(line);
            var tokens = default(LineTokens);
            var from = 0;

            foreach (var cut in at.Select(value => Math.Min(value, bytes.Length)).Order())
            {
                tokens.Read(bytes.AsSpan(from, cut - from), from);
                from = cut;
            }

            tokens.Read(bytes.AsSpan(from), from);
            tokens.Finish();

            var (last, before) = LastTwoAsTheLexerReads(bytes);
            tokens.Last.Should().Be(last, line);
            tokens.Before.Should().Be(before, line);
            tokens.HoldsPercent.Should().Be(line.Contains('%', StringComparison.Ordinal), line);
        }));
    }

    [Fact]
    public void The_rule_for_object_headers_stops_at_the_same_header_wherever_the_reads_of_a_search_part_the_data()
    {
        // A search for endstream reads the data a part at a time, each read repeating the last bytes of the one before, and
        // carries into each what the reads before hold of a header: runs of white space and digits, lines that end in a
        // comment, the line the read starts in. However the reads part the data, the first header is the one a single read
        // of it all finds (#174, #261).
        var cases =
            from text in Gen.OneOf(HeaderTexts, HeaderLikeTexts)
            from count in Gen.Choose(0, 12)
            from sizes in Gen.ArrayOf(Gen.Choose(PdfFileReader.EndStreamSearchOverlap + 1, 40), count)
            select (Text: text, Sizes: sizes);

        Check.One(Settings.WithMaxTest(10 * Cases), Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var data = Encoding.Latin1.GetBytes(drawn.Text);
            FirstHeaderReadPartly(data, drawn.Sizes).Should().Be(FirstHeaderReadPartly(data, []), drawn.Text);
        }));
    }

    [Fact]
    public void A_search_for_endstream_ends_the_data_at_the_same_place_wherever_its_reads_part_the_data()
    {
        // The first endstream of the data ends it, unless a header comes first; one inside a comment, between the tokens of
        // a header that ends past it, waits for what follows its line, which the reads after it may hold (#261). However
        // the reads part the data, each repeating the last bytes of the one before, the search ends the data, or stops at a
        // header, where a single read of it all does.
        var pieces = Gen.OneOf(HeaderPieces, Gen.Elements("endstream", "% endstream", "%endstream\n", " endstream", "\nendstream"));
        var cases =
            from count in Gen.Choose(0, 40)
            from parts in Gen.ArrayOf(pieces, count)
            from reads in Gen.Choose(0, 12)
            from sizes in Gen.ArrayOf(Gen.Choose(PdfFileReader.EndStreamSearchOverlap + 1, 40), reads)
            select (Text: string.Concat(parts), Sizes: sizes);

        Check.One(Settings.WithMaxTest(10 * Cases), Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var data = Encoding.Latin1.GetBytes(drawn.Text);
            EndReadPartly(data, drawn.Sizes).Should().Be(EndReadPartly(data, []), drawn.Text);
        }));
    }

    [Fact]
    public void A_search_decides_an_endstream_in_a_comment_as_one_read_does_however_short_the_reads_after_it_fall()
    {
        // A source may give fewer bytes than asked before the end of the file (#52): a read may then end before the one
        // before it, and the next starts a byte past its start, which may be past a token's first byte. Once a keyword in a
        // comment waits for what follows its line (#261), that is read from the furthest the reads reached, and whether an
        // obj would end a header is read at its first byte: however short the reads after the one that found the keyword,
        // the keyword ends the data, or a header stops the search, where a single read of it all says.
        var cases =
            from prefix in Gen.Elements("12 % endstream", "12 0 % endstream", "% endstream", "12 %endstream", "\n12 % endstream")
            from text in Gen.OneOf(HeaderTexts, HeaderLikeTexts)
            from first in Gen.Choose(0, 20)
            from reads in Gen.Choose(0, 30)
            from sizes in Gen.ArrayOf(Gen.Choose(1, 40), reads)
            select (Text: prefix + text, Sizes: (int[])[prefix.Length + first, .. sizes]);

        Check.One(Settings.WithMaxTest(10 * Cases), Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var data = Encoding.Latin1.GetBytes(drawn.Text);
            EndReadPartly(data, drawn.Sizes).Should().Be(EndReadPartly(data, []), drawn.Text);
        }));
    }

    [Fact]
    public void The_rule_for_object_headers_takes_the_header_the_scan_that_rebuilds_an_index_takes()
    {
        // The rule a search for endstream stops at reads comments between a header's tokens as the scan that rebuilds an
        // index reads them (#261). Read whole or a part at a time, it finds the first header the scan finds, but for the two
        // differences its remarks list: the scan takes digits a regular byte precedes (#171), and an obj a regular byte
        // follows. The texts hold no sign, which the scan reads as the lexer does and the rule refuses (#327).
        var cases =
            from text in Gen.OneOf(HeaderTexts, HeaderLikeTexts)
            from count in Gen.Choose(0, 12)
            from sizes in Gen.ArrayOf(Gen.Choose(PdfFileReader.EndStreamSearchOverlap + 1, 40), count)
            select (Text: text.Replace("+", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal), Sizes: sizes);

        Check.One(Settings.WithMaxTest(10 * Cases), Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var data = Encoding.Latin1.GetBytes(drawn.Text);
            var scanned = FirstHeaderTheScanTakes(data);

            FirstHeaderReadPartly(data, drawn.Sizes).Should().Be(scanned < 0 ? -1 : HeaderDataStart + scanned, drawn.Text);
        }));
    }

    [Fact]
    public void The_tail_of_an_object_s_endobj_reads_the_same_wherever_the_reads_part_the_data_up_to_where_it_stops()
    {
        // The search follows the object's own endobj through its reads, each repeating the last bytes of the one before, and
        // stops reading it where a header starts, a copy of it kept at each place one may start (#174, #261). However the
        // reads part the data up to that place, the tail says what one read of it all says: where an endobj that only white
        // space and comments follow ends the data, and whether the data holds an endobj at all.
        var pieces = Gen.Elements(
            "endobj", "endobj ", "obj", "end", "e", "%", "% endobj", "% c", "\n", "\r", "\r\n", " ", "x", "/", "1", "(");
        var cases =
            from count in Gen.Choose(0, 24)
            from parts in Gen.ArrayOf(pieces, count)
            from stop in Gen.Choose(0, 1000)
            from cuts in Gen.ArrayOf(Gen.Choose(0, 1000), 6)
            from back in Gen.Choose(0, PdfFileReader.EndStreamSearchOverlap)
            select (Text: string.Concat(parts), Stop: stop, Cuts: cuts, Back: back);

        Check.One(Settings.WithMaxTest(10 * Cases), Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var data = Encoding.Latin1.GetBytes(drawn.Text);
            var stop = Math.Min(drawn.Stop, data.Length);
            var whole = new EndObjTail(HeaderDataStart);
            whole.Read(data.AsSpan(0, stop), HeaderDataStart, HeaderDataStart + stop);

            var parted = new EndObjTail(HeaderDataStart);
            var from = 0;

            foreach (var cut in drawn.Cuts.Select(value => Math.Min(value, stop)).Order().Append(stop))
            {
                var start = Math.Max(0, from - drawn.Back);
                parted.Read(data.AsSpan(start, cut - start), HeaderDataStart + start, HeaderDataStart + cut);
                from = Math.Max(from, cut);
            }

            whole.Seen.Should().Be(data.AsSpan(0, stop).IndexOf("endobj"u8) >= 0, drawn.Text);
            parted.UpTo.Should().Be(HeaderDataStart + stop, drawn.Text);
            parted.Seen.Should().Be(whole.Seen, drawn.Text);
            parted.DataEnd(HeaderDataStart + stop).Should().Be(whole.DataEnd(HeaderDataStart + stop), drawn.Text);
        }));
    }

    [Fact]
    public void A_load_and_the_scan_end_the_data_of_a_stream_with_no_endstream_alike_wherever_both_stop_at_the_same_header()
    {
        // A load chooses where the data of a stream that lost its endstream ends from what its search found, up to the next
        // object the index places or the first header the bytes hold; the scan for the memo, which reads no index, up to that
        // header, or the end of the file. Wherever both stop at the same place, the data ends where it does for both, but for
        // a header the scan counts in the data a byte past its start, where a declared length runs past it. A declared length
        // drawn to end where the pieces do meets what a damaged endstream left before the object's endobj.
        var pieces = Gen.Frequency(
            (24, Gen.Elements(
                "endobj", "endobj ", "obj", "end", "%", "% c", "% endobj", "\n", "\r\n", "\r", " ", "x", "1", "12", "0", "(", ")")),
            (1, Gen.Constant(new string('x', 9000))));
        var cases =
            from count in Gen.Choose(0, 30)
            from parts in Gen.ArrayOf(pieces, count)
            from tail in Gen.Frequency(
                (9, Gen.Elements(string.Empty, "\n", "\nendobj", "\nendobj\n", "\r\nendobj\r\n", " endobj ", "\n% c\nendobj\n", "\n7 0 obj\n", "x")),
                (8, Gen.Elements(
                    "\r\nends   tream\rendobj\r\n",
                    "\nendam\nendobj\n",
                    "\r\nXndam\r\nendobj\n",
                    "\r\nndstream\rendobj\n",
                    "ndstream\r\nendobj\n",
                    "\rtream\rendobj\n",
                    "\r\nream\nendobj\n",
                    "\n\0\0\0\0stream\nendobj\n",
                    "\r\nXnds   treaX\rendobj\n",
                    "\r\nen   m\rendobj\n")))
            from length in Gen.Frequency((12, Gen.Choose(-1, 60)), (1, Gen.Constant(100_000)), (8, Gen.Constant(-2)))
            from last in Gen.Elements(false, true)
            let body = string.Concat(parts)
            select (Data: body + tail, Length: length == -2 ? body.Length : length, Last: last);

        Check.One(Settings, Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };
            var head = drawn.Length < 0 ? "5 0 obj\n<< >>\nstream\n" : string.Create(CultureInfo.InvariantCulture, $"5 0 obj\n<< /Length {drawn.Length} >>\nstream\n");
            rows[5] = file.Position;
            file.Raw(head + drawn.Data + "\n");
            var dataStart = rows[5] + head.Length;

            if (!drawn.Last)
            {
                rows[6] = file.Object(6, "(six)");
            }

            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            var bytes = file.Bytes;

            // Object 6's header, where it is written, is one the bytes hold, and its row names it: the load's search stops at
            // the first header the bytes hold, or at the end of the file, as the scan does, in every draw.
            var first = FirstHeaderReadPartly(bytes[(int)dataStart..], []);
            var header = first < 0 ? -1 : dataStart + first - HeaderDataStart;

            using var document = new PdfReader().Open(bytes);
            var loaded = dataStart + document.GetObject(new PdfObjectId(5)).AsStream().Required().RawLength;
            var declaredEnd = drawn.Length < 0 ? long.MaxValue : dataStart + drawn.Length;
            var counted = header >= 0 && declaredEnd != long.MaxValue && declaredEnd > header && loaded == header;

            document.Reader.ScannedDataEnd(dataStart, declaredEnd, out var emptied).Should().Be(counted ? loaded + 1 : loaded, drawn.Data);
            emptied.Should().BeFalse();
        }));
    }

    [Fact]
    public void A_property_failure_replays_from_its_seed()
    {
        // The guarantee the remarks above claim, asserted rather than assumed: the same seed draws the
        // same cases, so a counter-example found in CI is reproducible on a desk.
        static List<int> Draw(ulong seed)
        {
            var drawn = new List<int>();
            Check.One(
                Config.Quick.WithMaxTest(20).WithReplay(seed, Gamma).WithQuietOnSuccess(true),
                Prop.ForAll<int>(value =>
                {
                    drawn.Add(value);
                    return true;
                }));

            return drawn;
        }

        Draw(DefaultSeed).Should().Equal(Draw(DefaultSeed));
        Draw(DefaultSeed).Should().NotEqual(Draw(DefaultSeed + 1));
    }

    [Fact]
    public void A_reader_limit_is_refused_at_zero_or_less_and_otherwise_held_within_what_the_reader_can_hold()
    {
        // ADR 34: a guard below one lets nothing be read, and one past Array.MaxLength asks for an array no
        // runtime allocates. The counts have no such ceiling. Every int, the edges of both bounds and FsCheck's small
        // values included: FsCheck's ints alone stay within ±100 (#158).
        var values = Gen.OneOf(
            ArbMap.Default.ArbFor<int>().Generator,
            Gen.Choose(int.MinValue, int.MaxValue),
            Gen.Elements(int.MinValue, -1, 0, 1, Array.MaxLength - 1, Array.MaxLength, Array.MaxLength + 1, int.MaxValue));

        Check.One(Settings, Prop.ForAll(values.ToArbitrary(), value =>
        {
            if (value <= 0)
            {
                return Refused(() => PdfReaderLimits.Default with { MaxDecodedStreamLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxObjectLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxXRefSectionLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxXRefSectionCount = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxTrailerLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxIndexEntries = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxFilterChainLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxRebuildReadPasses = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxNestingDepth = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxNestedLoads = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxContentCheckLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxSignatureClassifications = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxPageLabelLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxProfileDecodeLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxOutlineLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxPortfolioLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxImagePieces = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxSplitCatalogEntries = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxGeometryCopies = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxResourceSearchMemory = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxFontLength = value })
                    && Refused(() => PdfReaderLimits.Default with { MaxCharstringOperations = value });
            }

            var length = Math.Min(value, Array.MaxLength);
            var limits = PdfReaderLimits.Default with
            {
                MaxDecodedStreamLength = value,
                MaxObjectLength = value,
                MaxXRefSectionLength = value,
                MaxXRefSectionCount = value,
                MaxTrailerLength = value,
                MaxIndexEntries = value,
                MaxFilterChainLength = value,
                MaxRebuildReadPasses = value,
                MaxObjectStreamDecodePasses = value,
                MaxNestingDepth = value,
                MaxNestedLoads = value,
                MaxContentCheckLength = value,
                MaxSignatureClassifications = value,
                MaxPageLabelLength = value,
                MaxProfileDecodeLength = value,
                MaxOutlineLength = value,
                MaxPortfolioLength = value,
                MaxImagePieces = value,
                MaxSplitCatalogEntries = value,
                MaxGeometryCopies = value,
                MaxResourceSearchMemory = value,
                MaxFontLength = value,
                MaxCharstringOperations = value,
            };

            return limits.MaxDecodedStreamLength == length && limits.MaxObjectLength == length
                && limits.MaxXRefSectionLength == length && limits.MaxXRefSectionCount == value
                && limits.MaxTrailerLength == length && limits.MaxIndexEntries == value && limits.MaxFilterChainLength == value
                && limits.MaxRebuildReadPasses == value && limits.MaxObjectStreamDecodePasses == value
                && limits.MaxNestingDepth == value && limits.MaxNestedLoads == value && limits.MaxContentCheckLength == value
                && limits.MaxSignatureClassifications == value && limits.MaxProfileDecodeLength == value && limits.MaxOutlineLength == value
                && limits.MaxPortfolioLength == value
                && limits.MaxImagePieces == value
                && limits.MaxSplitCatalogEntries == value
                && limits.MaxGeometryCopies == value
                && limits.MaxResourceSearchMemory == value
                && limits.MaxFontLength == length
                && limits.MaxCharstringOperations == value
                && limits.MaxPageLabelLength == Math.Min(value, PdfPageLabels.MaxStringLength);
        }));

        static bool Refused(Func<PdfReaderLimits> setting)
        {
            try
            {
                setting();
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return true;
            }
        }
    }

    [Fact]
    public void The_end_of_file_rule_reports_exactly_when_the_last_1024_bytes_hold_no_marker()
    {
        // Whatever follows a sound file's own marker — white space, NULs, junk, more markers, pieces of one —
        // the rule answers what a plain search of the file's last 1,024 bytes answers. Half the cases fall
        // around the edge, where the marker leaves that window one byte at a time.
        var sound = ValidatorTests.SoundFile();
        var lengths = Gen.OneOf(Gen.Choose(0, 1100), Gen.Choose(1010, 1026));
        var trailing =
            from length in lengths
            from bytes in Gen.ArrayOf(Gen.Elements((byte)' ', (byte)'\n', (byte)0, (byte)'%', (byte)'E', (byte)'O', (byte)'F', (byte)'x'), length)
            select bytes;

        Check.One(Settings, Prop.ForAll(trailing.ToArbitrary(), bytes =>
        {
            byte[] file = [.. sound, .. bytes];
            using var document = new PdfReader().Open(file);
            var reported = new PdfValidator().Validate(document).Contains(PdfValidationRuleId.FileEofMissing);

            var searched = Math.Min(1024, file.Length);
            var tail = Encoding.Latin1.GetString(file, file.Length - searched, searched);
            return reported == !tail.Contains("%%EOF", StringComparison.Ordinal);
        }));
    }

    /// <summary>
    /// PDF values as their syntax: every kind of scalar, arrays and dictionaries up to <paramref name="depth"/>
    /// levels deep, with the separators real producers use. Containers hold at most five items, so an
    /// object stays well inside the window before its filler is added.
    /// </summary>
    private static Gen<string> PdfValues(int depth)
    {
        var number = Gen.Choose(-99_999, 99_999);
        var integer = number.Select(value => value.ToString(CultureInfo.InvariantCulture));
        var real = Gen.Zip(number, Gen.Choose(0, 9_999))
            .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Item1}.{pair.Item2}"));
        var name = Gen.Elements("/Type", "/A", "/LongerName", "/Name#20With#23Escapes", "/x1", "/");
        var literal = Gen.ArrayOf(Gen.Elements('a', 'Z', ' ', '(', ')', '\\', '\n', '\r', '7'))
            .Select(chars => "(" + EscapeLiteral(chars) + ")");
        var hex = Gen.ArrayOf(Gen.Elements('0', '9', 'a', 'F', ' ', '\n')).Select(chars => "<" + new string(chars) + ">");
        var keyword = Gen.Elements("true", "false", "null");
        var reference = Gen.Zip(Gen.Choose(1, 99_999), Gen.Choose(0, 3)).Select(pair => $"{pair.Item1} {pair.Item2} R");
        var scalar = Gen.OneOf(integer, real, name, literal, hex, keyword, reference);

        if (depth == 0)
        {
            return scalar;
        }

        var inner = PdfValues(depth - 1);
        var separator = Gen.Elements(" ", "\n", "\r\n", "  ", "%comment\n");
        var count = Gen.Choose(0, 5);
        var array = count.SelectMany(n => Gen.ArrayOf(Gen.Zip(inner, separator), n))
            .Select(items => "[" + string.Concat(items.Select(item => item.Item1 + item.Item2)) + "]");
        var dictionary = count.SelectMany(n => Gen.ArrayOf(Gen.Zip(name.Where(key => key != "/"), inner), n))
            .Select(entries => "<<" + string.Concat(entries.Select(entry => $" {entry.Item1} {entry.Item2}")) + " >>");

        return Gen.Frequency((4, scalar), (1, array), (1, dictionary));
    }

    /// <summary>
    /// Objects built around a value, as what comes before a filler and what comes after it: the value
    /// alone after a comment, in a dictionary, in an array, or in a stream's dictionary with the stream's
    /// data and the end-of-line forms around it.
    /// </summary>
    private static Gen<(string Before, string After)> ObjectsAround(Gen<string> values)
    {
        var data = Gen.ArrayOf(Gen.Elements('a', 'q', 'z', ' ', '\n', '\r', '0')).Select(chars => new string(chars));
        var afterDictionary = Gen.Elements("\n", "\r\n", " ");
        var afterKeyword = Gen.Elements("\r\n", "\n");
        var beforeEnd = Gen.Elements("\n", "\r\n", "\r", " ", string.Empty);

        var stream =
            from value in values
            from bytes in data
            from first in afterDictionary
            from second in afterKeyword
            from third in beforeEnd
            select ("<< /Pad (", $") /V {value} /Length {bytes.Length} >>{first}stream{second}{bytes}{third}endstream");

        return Gen.OneOf(
            values.Select(value => ("%", "\n" + value)),
            values.Select(value => ("<< /Pad (", ") /V " + value + " >>")),
            values.Select(value => ("[(", ") " + value + "]")),
            stream);
    }

    private static string EscapeLiteral(char[] chars)
    {
        var text = new StringBuilder(chars.Length * 2);

        foreach (var c in chars)
        {
            if (c is '(' or ')' or '\\')
            {
                text.Append('\\');
            }

            text.Append(c);
        }

        return text.ToString();
    }

    private static bool SameBits(double actual, double expected) =>
        BitConverter.DoubleToInt64Bits(actual) == BitConverter.DoubleToInt64Bits(expected);

    /// <summary>Writes a double as its shortest round-trip decimal, without an exponent, always with a period.</summary>
    private static string Expanded(double value)
    {
        var roundTrip = value.ToString("R", CultureInfo.InvariantCulture);
        var e = roundTrip.IndexOf('E', StringComparison.Ordinal);

        if (e < 0)
        {
            return roundTrip.Contains('.', StringComparison.Ordinal) ? roundTrip : roundTrip + ".0";
        }

        var exponent = int.Parse(roundTrip.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var mantissa = roundTrip[..e];
        var point = mantissa.IndexOf('.', StringComparison.Ordinal);
        var digits = point < 0 ? mantissa : mantissa.Remove(point, 1);
        var whole = (point < 0 ? mantissa.Length : point) + exponent;

        return whole <= 0 ? "0." + new string('0', -whole) + digits
            : whole >= digits.Length ? digits + new string('0', whole - digits.Length) + ".0"
            : digits[..whole] + "." + digits[whole..];
    }

    /// <summary>Writes <paramref name="digits"/> with a period before the last <paramref name="decimals"/> of them, zeros added in front as needed.</summary>
    private static string WithDecimals(string digits, int decimals) =>
        decimals < digits.Length
            ? digits[..^decimals] + "." + digits[^decimals..]
            : "0." + new string('0', decimals - digits.Length) + digits;

    /// <summary>
    /// Gives where the first object header of <paramref name="data"/> starts that the scan that rebuilds an index takes, and
    /// that no regular byte precedes, walking back from each <c>obj</c> in turn; -1 when there is none. What follows
    /// <c>obj</c> is the scan's to judge (#189).
    /// </summary>
    private static long FirstHeaderTheScanTakes(byte[] data)
    {
        for (var from = 0; from < data.Length;)
        {
            var index = data.AsSpan(from).IndexOf("obj"u8);

            if (index < 0)
            {
                return -1;
            }

            var keyword = from + index;

            if (PdfFileReader.TryReadHeaderBackwards(data, keyword, out _, out _, out var start) &&
                (start == 0 || !PdfCharacters.IsRegular(data[start - 1])))
            {
                return start;
            }

            from = keyword + 3;
        }

        return -1;
    }

    /// <summary>
    /// Gives where the first object header of <paramref name="data"/> starts, which starts at offset
    /// <see cref="HeaderDataStart"/>, read as a search reads it: a part at a time, each of the size <paramref name="sizes"/> gives in turn — the rest when they run out —,
    /// and each repeating the last bytes of the one before; -1 when there is none.
    /// </summary>
    private static long FirstHeaderReadPartly(byte[] data, int[] sizes)
    {
        const long DataStart = HeaderDataStart;
        Span<byte> carried = stackalloc byte[HeaderText.CarriedLength];
        Span<long> carriedAt = stackalloc long[HeaderText.CarriedLength];
        var text = new HeaderText(carried, carriedAt, DataStart);
        var start = 0;
        var read = 0;

        while (true)
        {
            var end = read < sizes.Length ? Math.Min(data.Length, start + sizes[read]) : data.Length;
            text.Read(data.AsSpan(start, end - start), DataStart + start);
            var header = text.FindHeader(end - start, endsRange: end == data.Length);

            if (header >= 0 || end == data.Length)
            {
                return header;
            }

            start = Math.Max(start + 1, end - PdfFileReader.EndStreamSearchOverlap);
            text.CarryTo(DataStart + start);
            read++;
        }
    }

    /// <summary>
    /// Searches <paramref name="data"/>, which starts at <see cref="HeaderDataStart"/>, for where its first <c>endstream</c> ends
    /// it, as a search for one reads a stream's data — in reads of <paramref name="sizes"/> bytes, then one to the end, each
    /// repeating the last bytes of the one before, or starting a byte past its start where it is shorter than that — and
    /// gives where the data ends, or the header that stopped the search.
    /// </summary>
    private static (long Found, long Header) EndReadPartly(byte[] data, int[] sizes)
    {
        const long DataStart = HeaderDataStart;
        Span<byte> carried = stackalloc byte[HeaderText.CarriedLength];
        Span<long> carriedAt = stackalloc long[HeaderText.CarriedLength];
        var text = new HeaderText(carried, carriedAt, DataStart);
        var pending = default(PendingEndStream);
        var start = 0;
        var read = 0;

        while (true)
        {
            var end = read < sizes.Length ? Math.Min(data.Length, start + sizes[read]) : data.Length;
            text.Read(data.AsSpan(start, end - start), DataStart + start);
            var found = StreamEnds.SearchStretch(text, endsRange: end == data.Length, deferred: false, ref pending, out var header);

            if (found >= 0 || header >= 0 || end == data.Length)
            {
                return (found, header);
            }

            start = Math.Max(start + 1, end - PdfFileReader.EndStreamSearchOverlap);
            text.CarryTo(DataStart + start);
            read++;
        }
    }

    /// <summary>
    /// Gives the last two tokens the lexer reads from <paramref name="line"/>'s start, told apart as the rule for object
    /// headers tells them: a run of digits alone, with its value up to <see cref="HeaderText.Beyond"/>, or another.
    /// </summary>
    private static (LineTokens.Token Last, LineTokens.Token Before) LastTwoAsTheLexerReads(byte[] line)
    {
        var lexer = new PdfLexer(line);
        var last = default(LineTokens.Token);
        var before = default(LineTokens.Token);

        for (var token = lexer.Read(); token.Kind != PdfTokenKind.EndOfInput; token = lexer.Read())
        {
            var digits = token.Kind is PdfTokenKind.Integer or PdfTokenKind.Real &&
                !line.AsSpan(token.Start, token.End - token.Start).ContainsAnyExceptInRange((byte)'0', (byte)'9');
            before = last;
            last = digits
                ? new LineTokens.Token(LineTokens.Kind.Digits, token.Kind == PdfTokenKind.Integer ? Math.Min(token.Integer, HeaderText.Beyond) : HeaderText.Beyond, token.Start)
                : new LineTokens.Token(LineTokens.Kind.Other, 0, token.Start);
        }

        return (last, before);
    }
}
