using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The rows of a PDF417 say its content, in the fewest codewords, in a shape and with a correction fixed by one rule.</summary>
/// <remarks>
/// The worked examples are those of ISO/IEC 15438:2006, which the law of the United States incorporates by reference and Public Resource publishes for it:
/// https://law.resource.org/pub/us/cfr/ibr/inc/iec/iec.15438.2006.pdf (read on 2026-12-30).
/// </remarks>
public class Pdf417Tests
{
    /// <summary>Contents of pieces that make an encoder change compactions and sub-modes.</summary>
    private static Gen<byte[]> Contents(int pieces) =>
        from count in Gen.Choose(1, pieces)
        from parts in Gen.Elements("A", "Q ", "z", "ab", "7", "12", "0123456789", "12345678901234567890123", "&", "+", ";", "?!", ",", "\n", "\r\t", "\0", "\x7F", "é", "ÿÿÿ", "€€").ArrayOf(count)
        select Encoding.Latin1.GetBytes(string.Concat(parts).Replace("€", "\x80\xFF\x91", StringComparison.Ordinal));

    private static Pdf417Options Asked(int? level = null, int? columns = null, bool isCompact = false) => new()
    {
        Correction = level is { } corrected ? new Pdf417CorrectionAtLevel((Pdf417CorrectionLevel)corrected) : new Pdf417CorrectionAsNeeded(),
        Columns = columns is { } across ? new Pdf417FixedColumns((Pdf417ColumnCount)across) : new Pdf417ColumnsAsNeeded(),
        IsCompact = isCompact,
    };

    /// <summary>Table 6, and Annex Q for its correction.</summary>
    [Fact]
    public void The_standards_example_of_text_and_of_correction_is_encoded_as_published()
    {
        var symbol = new Pdf417Symbol(Pdf417.Create("PDF417", options => options.CorrectAtLevel(1).InColumns(3)));

        symbol.Data.Should().Equal(453, 178, 121, 239);
        symbol.Correction.Should().Equal(452, 327, 657, 619);
        (symbol.Rows, symbol.Columns, symbol.Level).Should().Be((3, 3, 1));
    }

    /// <summary>The same code, bar by bar: the rows pdf417gen 0.8.1 (MIT), another encoder, gives for it.</summary>
    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de-CH")]
    [InlineData("ar-SA")]
    public void The_standards_example_has_the_bars_another_encoder_gives_it_in_any_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

        try
        {
            var modules = Pdf417.Create("PDF417", options => options.CorrectAtLevel(1).InColumns(3)).Modules;
            Enumerable.Range(0, modules.Rows).Select(row => string.Concat(Enumerable.Range(0, modules.Columns).Select(column => modules.IsDark(row, column) ? '1' : '0'))).Should().Equal(
                "111111110101010001110101011100000011111010100111110111011101100110001111101101011110011111010101111100111111101000101001",
                "111111110101010001111010100010000011110100010100000111100101110011101100100000011101011111010101100000111111101000101001",
                "111111110101010001010100111100000010011010000011100111001111010111001001110000001011010101000111100000111111101000101001");

            FluentActions.Invoking(() => Pdf417.Create("AB", options => options.InColumns(5).CorrectAtLevel(8))).Should().Throw<ArgumentException>()
                .WithMessage("A PDF417 of 5 columns holds 0 data codewords at level 8, and the content takes 1.*");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>
    /// The 2,787 characters are those zxing-cpp and pdf417gen draw, and the standard's Annex A prints: a wrong one would pass every round trip, and readers
    /// would correct it, at the cost of the damage they no longer could. The digest was taken from the table of pdf417gen 0.8.1.
    /// </summary>
    [Fact]
    public void The_characters_are_those_of_the_standard()
    {
        var table = new byte[3 * Pdf417Patterns.Values * 2];

        for (var index = 0; index < table.Length / 2; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(index * 2), (ushort)Pdf417Patterns.Of(index / Pdf417Patterns.Values, index % Pdf417Patterns.Values));
        }

        Convert.ToHexStringLower(SHA256.HashData(table)).Should().Be("bd4783397a4cf642cf865aa1d93a6841418d713af074d02452c1d3999b8a268f");
    }

    /// <summary>Annexes C and D.</summary>
    [Fact]
    public void The_standards_examples_of_bytes_and_of_digits_are_encoded_as_published()
    {
        new Pdf417Symbol(Pdf417.Create([231, 101, 11, 97, 205, 2])).Said.Should().Equal(924, 387, 700, 208, 213, 302);
        new Pdf417Symbol(Pdf417.Create("000213298174000")).Said.Should().Equal(902, 1, 624, 434, 632, 282, 200);
    }

    [Theory]
    [InlineData("A", new[] { 29 })]
    [InlineData("AB", new[] { 1 })]
    [InlineData("a", new[] { (27 * 30) + 0 })]
    [InlineData("aB", new[] { 27 * 30, (27 * 30) + 1 })]                                // A shift, and not a change by way of the mixed sub-mode.
    [InlineData("A;", new[] { 29, 29 })]
    [InlineData("AA;", new[] { 0, (29 * 30) + 0 })]
    [InlineData("1;;;;", new[] { (28 * 30) + 1, (25 * 30) + 0, 0, 29 })]
    [InlineData("A\0A", new[] { 29, 913, 0, 29 })]                                      // One byte: a shift, and the half codeword before it is filled.
    [InlineData("\0", new[] { 913, 0 })]                                                // As long as a change, which comes after a shift.
    [InlineData("\0\0", new[] { 901, 0, 0 })]
    [InlineData("[];;;\u0001;[]", new[] { 874, 865, 180, 0, 913, 1, 4, 209 })]           // A half filled in punctuation goes back to capitals.
    [InlineData("123456789012345678A", new[] { 902, 2, 102, 525, 489, 38, 628, 478, 900, 29 })] // As long as fewer digits: the most are taken.
    public void A_text_is_encoded_in_the_compactions_the_rule_chooses(string text, int[] codewords)
    {
        new Pdf417Symbol(Pdf417.Create(text)).Said.Should().Equal(codewords);
    }

    [Fact]
    public void Any_content_reads_back_from_its_bars()
    {
        var levels = new int?[] { null, 0, 1, 2, 3, 4, 5, 6 };
        var columns = new int?[] { null, 9, 14, 30 };
        var asked = from content in Contents(30)
                    from level in Gen.Elements(levels)
                    from across in Gen.Elements(columns)
                    from isCompact in Gen.Elements(true, false)
                    select (content, level, across, options: Asked(level, across, isCompact));

        Prop.ForAll(asked.ToArbitrary(), given =>
        {
            var code = Pdf417.Create(given.content, given.options);
            var symbol = new Pdf417Symbol(code);
            return symbol.Content().AsSpan().SequenceEqual(given.content)
                && (code.Rows, code.Columns, code.CorrectionLevel, code.IsCompact) == (symbol.Rows, (Pdf417ColumnCount)symbol.Columns, (Pdf417CorrectionLevel)symbol.Level, given.options.IsCompact)
                && (given.level ?? symbol.Level) == symbol.Level && (given.across ?? symbol.Columns) == symbol.Columns;
        }).Check(PropertyTests.Settings);
    }

    [Fact]
    public void Every_byte_reads_back_alone_and_among_others()
    {
        var all = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
        new Pdf417Symbol(Pdf417.Create(all)).Content().Should().Equal(all);

        foreach (var value in all)
        {
            byte[] content = [(byte)'a', value, (byte)'b', (byte)';', value, value];
            new Pdf417Symbol(Pdf417.Create([value])).Content().Should().Equal(value);
            new Pdf417Symbol(Pdf417.Create(content)).Content().Should().Equal(content);
        }
    }

    [Fact]
    public void No_choice_of_compactions_is_shorter()
    {
        Prop.ForAll(Contents(7).ToArbitrary(), content =>
        {
            Span<ushort> codewords = stackalloc ushort[925];
            return Pdf417Compaction.Encode(content, codewords) == Pdf417Symbol.Fewest(content);
        }).Check(PropertyTests.Settings);
    }

    /// <summary>However many shifts and changes a content takes, one codeword less is worth them all.</summary>
    [Fact]
    public void A_long_content_of_many_shifts_is_no_longer_than_it_must()
    {
        var content = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("aB", 279)));
        Span<ushort> codewords = stackalloc ushort[925];

        Pdf417Compaction.Encode(content, codewords).Should().Be(419).And.Be(Pdf417Symbol.Fewest(content));
    }

    /// <summary>A run of digits left for text before its last: in digits, eleven take four codewords and twelve five.</summary>
    [Theory]
    [InlineData("\0\0123456789012A")]
    [InlineData("123456789012345A")]
    [InlineData("1234567890123456789012345678901234567890123456789012345678901234567890")]
    public void A_group_of_digits_ends_where_it_costs_the_least(string text)
    {
        var symbol = new Pdf417Symbol(Pdf417.Create(text));

        symbol.Content().Should().Equal(Encoding.Latin1.GetBytes(text));
        symbol.Said.Should().HaveCount(Pdf417Symbol.Fewest(Encoding.Latin1.GetBytes(text)));
    }

    /// <summary>
    /// The capacities of 5.1.1: 925 codewords at level 0, 863 at the one recommended. It says 1,033 bytes there, one less than its own rules give: a latch,
    /// 172 groups of six bytes in five codewords, and two bytes.
    /// </summary>
    [Theory]
    [InlineData('A', 0, 1850)]
    [InlineData('7', 0, 2710)]
    [InlineData('\xFF', 0, 1108)]
    [InlineData('A', 5, 1726)]
    [InlineData('7', 5, 2528)]
    [InlineData('\xFF', 5, 1034)]
    [InlineData('A', 8, 830)]
    public void A_code_holds_what_the_standard_says_and_no_more(char character, int level, int most)
    {
        var content = Encoding.Latin1.GetBytes(new string(character, most + 1));
        var options = Asked(level);

        new Pdf417Symbol(Pdf417.Create(content.AsSpan(1), options)).Content().Should().Equal(content[1..]);
        FluentActions.Invoking(() => Pdf417.Create(content, options)).Should().Throw<ArgumentException>().WithParameterName("content").WithMessage("A PDF417 *holds*");
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(40, 2)]
    [InlineData(41, 3)]
    [InlineData(160, 3)]
    [InlineData(161, 4)]
    [InlineData(320, 4)]
    [InlineData(321, 5)]
    [InlineData(863, 5)]
    [InlineData(864, 4)]                                                                // Past the table: the highest level there is room for.
    [InlineData(895, 4)]
    [InlineData(896, 3)]
    [InlineData(911, 3)]
    [InlineData(912, 2)]
    [InlineData(919, 2)]
    [InlineData(920, 1)]
    [InlineData(923, 1)]
    [InlineData(924, 0)]
    [InlineData(925, 0)]
    public void The_level_is_the_one_the_standard_recommends_where_there_is_room(int codewords, int level)
    {
        Pdf417.Create(new string('A', codewords * 2)).CorrectionLevel.Value.Should().Be(level);
    }

    [Fact]
    public void Every_length_has_a_shape_near_twice_as_wide_as_high()
    {
        for (var codewords = 1; codewords <= 925; codewords++)
        {
            foreach (var isCompact in new[] { false, true })
            {
                var code = Pdf417.Create(new string('A', codewords * 2), new Pdf417Options { IsCompact = isCompact });

                (code.Rows * code.Columns).Should().BeInRange(codewords + 1 + (2 << code.CorrectionLevel), 928);
                code.Rows.Should().BeInRange(isCompact ? 6 : 3, 90);
                code.WidthAt(1).Should().Be((17 * (code.Columns + (isCompact ? 2 : 4))) + 1 + 4);
                code.HeightForWidth(code.WidthAt(1)).Should().BeApproximately((3 * code.Rows) + 4, 1e-9);

                // No other number of columns is nearer, nor as near with fewer.
                var needed = codewords + 1 + (2 << code.CorrectionLevel);
                Enumerable.Range(1, 30).Select(columns => (Columns: columns, Rows: int.Max(isCompact ? 6 : 3, (needed + columns - 1) / columns)))
                    .Where(shape => shape.Rows <= 90 && shape.Rows * shape.Columns <= 928)
                    .MinBy(shape => int.Abs((17 * (shape.Columns + (isCompact ? 2 : 4))) + 5 - (2 * ((3 * shape.Rows) + 4))))
                    .Should().Be((code.Columns.Value, code.Rows));
            }
        }
    }

    [Fact]
    public void The_columns_asked_bound_the_content_and_the_level()
    {
        // One column of 90 rows: the first codeword, and 81 with the 8 of level 2, 85 with the 4 of level 1, 87 with the 2 of level 0.
        var one = Asked(columns: 1);
        Pdf417.Create(new string('A', 81 * 2), one).CorrectionLevel.Value.Should().Be(2);
        Pdf417.Create(new string('A', 82 * 2), one).CorrectionLevel.Value.Should().Be(1);
        Pdf417.Create(new string('A', 87 * 2), one).Should().Match<Pdf417>(code => code.Rows == 90 && code.CorrectionLevel == 0);
        FluentActions.Invoking(() => Pdf417.Create(new string('A', (87 * 2) + 1), one)).Should().Throw<ArgumentException>()
            .WithParameterName("text").WithMessage("A PDF417 of one column holds 87 data codewords at level 0, and the content takes 88.*");
        FluentActions.Invoking(() => Pdf417.Create("A", options => options.InColumns(5).CorrectAtLevel(8))).Should().Throw<ArgumentException>()
            .WithMessage("*of 5 columns holds 0 data codewords at level 8, and the content takes 1.*");

        // 30 columns leave 30 rows: 900 codewords.
        Pdf417.Create(new string('A', 897 * 2), Asked(columns: 30)).Rows.Should().Be(30);
        FluentActions.Invoking(() => Pdf417.Create(new string('A', 898 * 2), Asked(columns: 30))).Should().Throw<ArgumentException>();
        Pdf417.Create("A", Asked(columns: 30)).Rows.Should().Be(3);
        Pdf417.Create("A", Asked(columns: 30, isCompact: true)).Rows.Should().Be(6);
    }

    [Fact]
    public void A_text_past_ascii_is_written_in_utf_8()
    {
        const string Text = "Café à 5 €, 日本 🙂";
        var utf8 = Encoding.UTF8.GetBytes(Text);
        var declared = new Pdf417Symbol(Pdf417.Create(Text));
        var undeclared = new Pdf417Symbol(Pdf417.Create(Text, options => options.LeaveEncodingUndeclared()));

        declared.Content().Should().Equal(utf8);
        declared.Interpretation.Should().Be(26);
        undeclared.Content().Should().Equal(utf8);
        undeclared.Interpretation.Should().BeNull();
        declared.Said.Should().Equal([927, 26, .. undeclared.Said]);

        // Bytes say nothing of what they are, and ASCII needs not.
        Pdf417.Create(utf8).Should().Be(Pdf417.Create(Text, options => options.LeaveEncodingUndeclared()));
        Pdf417.Create("Cafe").Should().Be(Pdf417.Create("Cafe"u8));
    }

    [Fact]
    public void What_declares_the_encoding_takes_two_codewords_of_the_room()
    {
        var options = Asked(level: 0);
        var most = new string('é', 553);                                                 // 1,106 bytes: 1 + 184 × 5 + 2 codewords.

        Pdf417.Create(most, options).Should().Match<Pdf417>(code => code.Rows * code.Columns == 928);
        new Pdf417Symbol(Pdf417.Create(most, options)).Content().Should().Equal(Encoding.UTF8.GetBytes(most));
        FluentActions.Invoking(() => Pdf417.Create(most + "é", options)).Should().Throw<ArgumentException>().WithMessage("*holds 925 data codewords at level 0, and the content takes 927.*");
        Pdf417.Create(most + "é", options with { DeclareEncoding = false }).CorrectionLevel.Value.Should().Be(0);
    }

    [Fact]
    public void A_content_no_code_holds_is_refused_and_a_huge_one_before_any_work()
    {
        FluentActions.Invoking(() => Pdf417.Create((string)null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => Pdf417.Create("A", (Action<Pdf417OptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("options");
        FluentActions.Invoking(() => Pdf417.Create("A"u8, (Action<Pdf417OptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("options");
        FluentActions.Invoking(() => Pdf417.Create(string.Empty)).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*none was given*");
        FluentActions.Invoking(() => Pdf417.Create([])).Should().Throw<ArgumentException>().WithParameterName("content").WithMessage("*none was given*");
        FluentActions.Invoking(() => Pdf417.Create("ab\uD800c")).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*U+D800 at 2*");
        FluentActions.Invoking(() => Pdf417.Create(new string('é', 1400))).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*2710 digits at most*2800 bytes.*");

        Pdf417.Create(new string('1', 2710)).CorrectionLevel.Value.Should().Be(0);
        FluentActions.Invoking(() => Pdf417.Create(Encoding.ASCII.GetBytes(new string('1', 2711)))).Should().Throw<ArgumentException>().WithMessage("*2710 digits at most*2711 bytes.*");

        // Told by its own length, before its bytes are written: twice as many.
        FluentActions.Invoking(() => Pdf417.Create(new string('é', 2711))).Should().Throw<ArgumentException>().WithMessage("*2711 characters.*");

        var text = new string('1', 1_000_000);
        var bytes = Encoding.ASCII.GetBytes(text);

        foreach (var create in new Action[] { () => Pdf417.Create(text), () => Pdf417.Create(bytes) })
        {
            Allocations.Least(() => Refuses(create), out var refused).Should().BeLessThan(16_000);
            refused.Should().BeTrue();
        }

        static bool Refuses(Action create)
        {
            try
            {
                create();
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        }
    }

    [Fact]
    public void Codes_of_the_same_content_are_equal_and_encoding_allocates_the_code_alone()
    {
        var code = Pdf417.Create("ABC-000123");

        Pdf417.Create("ABC-000123").Should().Be(code);
        Pdf417.Create("ABC-000123").GetHashCode().Should().Be(code.GetHashCode());
        Pdf417.Create("ABC-000124").Should().NotBe(code);
        Pdf417.Create("ABC-000123"u8, options => options.CorrectAtLevel(3)).Should().NotBe(code);

        // The record, its matrix and the array of its modules.
        var words = code.Rows * ModuleMatrix.WordsPerRow(code.Modules.Columns);
        Allocations.Least(() => Pdf417.Create("ABC-000123"), out _).Should().BeLessThan(48 + 32 + 24 + (8 * words) + 1);
    }

    /// <summary>The structure the standard gives a character (5.3.1): four bars and four spaces of 1 to 6 modules, in the cluster of its row, one for each value.</summary>
    [Fact]
    public void Every_character_has_the_structure_of_its_cluster()
    {
        var seen = new HashSet<uint>();

        for (var row = 0; row < 3; row++)
        {
            for (var value = 0; value < Pdf417Patterns.Values; value++)
            {
                var character = Pdf417Patterns.Of(row, value);
                var widths = Enumerable.Range(0, 17).Select(module => character >> module & 1)
                    .Aggregate((Widths: new List<int>(), Last: 0u), (run, module) =>
                    {
                        if (module != run.Last)
                        {
                            run.Widths.Add(0);
                        }

                        run.Widths[^1]++;
                        return (run.Widths, module);
                    }).Widths;

                widths.Should().HaveCount(8).And.OnlyContain(width => width >= 1 && width <= 6);
                ((widths[0] - widths[2] + widths[4] - widths[6] + 9) % 9).Should().Be(3 * row);
                Pdf417Patterns.Of(row + 3, value).Should().Be(character);
                seen.Add(character).Should().BeTrue();
            }
        }
    }
}
