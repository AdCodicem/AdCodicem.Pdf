using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.ValueObjects.Testing;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The modules of a QR Code say its content, in the fewest bits and the smallest version, by one rule where several would do.</summary>
public class QrCodeTests
{
    /// <summary>The standard's own example, 01234567 at 1-M (ISO/IEC 18004, annex I), as segno 1.6.6 draws it under the mask the annex gives, 2.</summary>
    private static readonly string[] Example =
    [
        "#######..#.##.#######",
        "#.....#..####.#.....#",
        "#.###.#.#.....#.###.#",
        "#.###.#.##....#.###.#",
        "#.###.#.#.###.#.###.#",
        "#.....#.#...#.#.....#",
        "#######.#.#.#.#######",
        "........#..##........",
        "#.#####..#..#.#####..",
        "...#.#.##.#.#..#.##..",
        "..#...##.#.#.#..#####",
        "....#....#.....####..",
        "...######..#.#..#....",
        "........#.#####..##..",
        "#######..##.#.##.....",
        "#.....#.#.#####...#.#",
        "#.###.#.#...#..#.##..",
        "#.###.#.##..#..#.....",
        "#.###.#.#.##.#..#.#..",
        "#.....#........##.##.",
        "#######.####.#..#.#..",
    ];

    public static TheoryData<int> Versions() => new(Enumerable.Range(1, 40));

    /// <summary>Contents that make an encoder change modes: runs of digits, of capitals and of anything.</summary>
    private static Gen<byte[]> Contents(int runs) =>
        from count in Gen.Choose(1, runs)
        from parts in Gen.OneOf(
            Gen.Elements("0", "17", "990", "0123456789", "A", "Z:", "HELLO WORLD", "$%*+-./", "a", "é", "\0", " ").Select(Encoding.UTF8.GetBytes),
            Gen.Choose(0, 255).Select(value => (byte)value).ArrayOf(3)).ArrayOf(count)
        select parts.SelectMany(part => part).ToArray();

    private static Gen<QrCodeOptions> Options =>
        from correction in Gen.Elements(Enum.GetValues<QrCodeCorrection>())
        from version in Gen.Elements(1, 1, 6, 7, 9, 10, 26, 27, 40)
        select new QrCodeOptions { Correction = correction, MinimumVersion = (QrCodeVersion)version };

    [Fact]
    public void The_example_of_the_standard_is_encoded_as_published()
    {
        var code = QrCode.Create("01234567");
        var read = QrCodeReader.Read(code.Modules);

        // The codewords the annex gives, as many tutorials quote it.
        Convert.ToHexString(read.Codewords).Should().Be("10200C566180EC11EC11EC11EC11EC11" + "A524D4C1ED36C7872C55");
        ((int)code.Version, code.Correction, code.Mask).Should().Be((1, QrCodeCorrection.Medium, 2));
        Enumerable.Range(0, 21).Select(row => string.Concat(Enumerable.Range(0, 21).Select(column => code.Modules.IsDark(row, column) ? '#' : '.'))).Should().Equal(Example);
    }

    /// <summary>The example of interleaving in Thonky's tutorial (thonky.com/qr-code-tutorial/structure-final-message, read on 2026-12-30): blocks of two lengths.</summary>
    [Fact]
    public void Blocks_are_corrected_and_interleaved_as_published()
    {
        var code = QrCode.Create("There\\'s a frood who really knows where his towel is.", options => options.CorrectQuartile());

        ((int)code.Version).Should().Be(5);
        QrCodeReader.Read(code.Modules).Codewords.Should().Equal(
            67, 246, 182, 70, 85, 246, 230, 247, 70, 66, 247, 118, 134, 7, 119, 86, 87, 118, 50, 194, 38, 134, 7, 6, 85, 242, 118, 151, 194, 7, 134, 50,
            119, 38, 87, 224, 50, 86, 38, 236, 6, 22, 82, 17, 18, 198, 6, 236, 6, 199, 134, 17, 103, 146, 151, 236, 38, 6, 50, 17, 7, 236,
            213, 87, 148, 140, 199, 204, 116, 100, 11, 96, 177, 250, 45, 60, 212, 247, 115, 202, 76, 108, 247, 182, 133, 131, 241, 124, 75, 37, 223, 157, 242, 104,
            229, 200, 238, 253, 248, 134, 76, 113, 154, 27, 195, 111, 117, 129, 230, 235, 154, 209, 189, 197, 111, 17, 10, 83, 86, 163, 108, 6, 161, 163, 240, 205,
            111, 120, 192, 89, 39, 133, 141, 74);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void A_version_holds_what_the_table_of_capacities_says_and_no_more(int version)
    {
        foreach (var level in Enum.GetValues<QrCodeCorrection>())
        {
            var options = new QrCodeOptions { Correction = level };

            foreach (var (mode, character) in new[] { (0, '7'), (1, 'Q'), (2, 'q') })
            {
                var most = QrCodeTables.Capacity(version, (int)level, mode);
                var read = QrCodeReader.Read(Check(new(character, most), version).Modules);
                (read.Version, read.Level, read.Segments.Single()).Should().Be((version, (int)level, (mode, most)));

                if (version < 40)
                {
                    Check(new(character, most + 1), version + 1);
                }
                else
                {
                    FluentActions.Invoking(() => QrCode.Create(new string(character, most + 1), options)).Should().Throw<ArgumentException>().WithParameterName("text")
                        .WithMessage($"*{level} holds at most {QrCodeTables.Capacity(40, (int)level, 0)} digits, {QrCodeTables.Capacity(40, (int)level, 1)} capitals and digits, or {QrCodeTables.Capacity(40, (int)level, 2)} bytes, and this content *");
                }
            }

            QrCodeEncoder.DigitCapacity(version, level).Should().Be(QrCodeTables.Capacity(version, (int)level, 0));

            QrCode Check(string text, int expected)
            {
                var code = QrCode.Create(text, options);
                ((int)code.Version).Should().Be(expected, $"{text.Length} of {text[0]} at {level}");
                return code;
            }
        }
    }

    [Fact]
    public void Any_bytes_read_back_from_the_modules()
    {
        Prop.ForAll(Contents(40).ToArbitrary(), Options.ToArbitrary(), (content, options) =>
        {
            var code = QrCode.Create(content, options);
            var read = QrCodeReader.Read(code.Modules);
            return read.Content.AsSpan().SequenceEqual(content) && !read.DeclaresUtf8 && code.Equals(QrCode.Create(content, options))
                && read.Version == (int)code.Version && read.Version >= (int)options.MinimumVersion && read.Level == (int)code.Correction && read.Mask == code.Mask
                && code.Correction == options.Correction;
        }).Check(PropertyTests.Settings);
    }

    [Fact]
    public void The_mask_is_the_first_of_those_with_the_least_penalty()
    {
        foreach (var level in Enum.GetValues<QrCodeCorrection>())
        {
            foreach (var version in Enumerable.Range(1, 40))
            {
                var code = QrCode.Create($"{level} {version}", new QrCodeOptions { Correction = level, MinimumVersion = (QrCodeVersion)version });
                var penalties = QrCodePenalties.Of(code.Modules);
                code.Mask.Should().Be(penalties.IndexOf(penalties.Min()), $"version {version} at {level} has the penalties {string.Join(", ", penalties)}");
            }
        }

        // So many dark modules, or so few, that the rule on their proportion decides: without it, 3 for each.
        foreach (var (value, count, level) in new[] { (0xFF, 43, QrCodeCorrection.Low), (0xFF, 45, QrCodeCorrection.Quartile), (0x00, 39, QrCodeCorrection.High) })
        {
            var even = QrCode.Create(Enumerable.Repeat((byte)value, count).ToArray(), new QrCodeOptions { Correction = level });
            var counted = QrCodePenalties.Of(even.Modules);
            even.Mask.Should().Be(counted.IndexOf(counted.Min())).And.NotBe(3);
        }

        // Two masks have the least.
        var tied = QrCode.Create("INVOICE 6");
        var both = QrCodePenalties.Of(tied.Modules);
        both.Count(penalty => penalty == both.Min()).Should().BeGreaterThan(1);
        tied.Mask.Should().Be(both.IndexOf(both.Min()));
    }

    [Fact]
    public void No_choice_of_segments_takes_fewer_bits_nor_as_many_in_fewer_segments()
    {
        Prop.ForAll(Contents(6).Where(content => content.Length <= 9).ToArbitrary(), Gen.Elements(1, 10, 27).ToArbitrary(), (content, version) =>
        {
            var read = QrCodeReader.Read(QrCode.Create(content, new QrCodeOptions { MinimumVersion = (QrCodeVersion)version }).Modules);
            return (read.Bits, read.Segments.Count) == Fewest(content, version switch { 1 => 0, 10 => 1, _ => 2 });
        }).Check(PropertyTests.Settings);
    }

    [Theory]
    [InlineData("A1", new[] { 1, 2 })]
    [InlineData("a1", new[] { 2, 2 })]
    [InlineData("0123456789a", new[] { 0, 10, 2, 1 })]
    [InlineData("ABCDEF01234567890123", new[] { 1, 6, 0, 14 })]
    [InlineData("a123", new[] { 2, 4 })]           // 24 bits either way, the digits in the byte segment or in their own: one segment.
    [InlineData("a1234", new[] { 2, 1, 0, 4 })]    // 28 against 32.
    [InlineData("2026ABCi/118", new[] { 0, 4, 2, 8 })]  // As many bits and segments as seven capitals and digits, then five bytes: numeric comes first.
    [InlineData("abc42A2026", new[] { 2, 6, 0, 4 })]    // As many as three bytes, then seven capitals and digits: a segment goes on rather than ending.
    public void A_text_is_cut_where_the_rule_says(string text, int[] segments)
    {
        QrCodeReader.Read(QrCode.Create(text).Modules).Segments.SelectMany(segment => new[] { segment.Mode, segment.Length }).Should().Equal(segments);
    }

    [Fact]
    public void A_payment_code_is_in_bytes_alone()
    {
        var bytes = new QrCodeOptions { InBytesAlone = true, DeclareEncoding = false, Correction = QrCodeCorrection.Low };
        var read = QrCodeReader.Read(QrCode.Create("BCD\n002\n1\nSCT\nEUR1234567890.00\né", bytes).Modules);

        read.Segments.Should().Equal((2, 33));
        read.DeclaresUtf8.Should().BeFalse();
        QrCodeReader.Read(QrCode.Create(new string('1', 2953), bytes).Modules).Segments.Should().Equal((2, 2953));
        FluentActions.Invoking(() => QrCode.Create(new string('1', 2954), bytes)).Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("(01)09506000134352(10)ABC123(17)201231", "010950600013435210ABC123\u001D17201231")]
    [InlineData("(91)%A%%(92)%", "91%A%%\u001D92%")]
    [InlineData("(91)abc%(92)ab%c", "91abc%\u001D92ab%c")]
    public void Gs1_data_says_so_before_its_first_segment_and_reads_back(string text, string expected)
    {
        var data = Gs1Data.Parse(text);
        var read = QrCodeReader.Read(QrCode.Create(data).Modules);

        read.IsGs1.Should().BeTrue();
        read.DeclaresUtf8.Should().BeFalse();
        Encoding.ASCII.GetString(read.Content).Should().Be(expected).And.Be(data.ElementString);
        QrCode.Create(data, options => options.CorrectHigh()).Correction.Should().Be(QrCodeCorrection.High);
        QrCodeReader.Read(QrCode.Create(data.ElementString).Modules).IsGs1.Should().BeFalse("a text is not GS1 data for looking like it");
    }

    [Fact]
    public void Gs1_data_takes_the_fewest_bits_its_percent_signs_counted_twice()
    {
        // A digit follows a separator, that of an AI.
        var characters = Gen.Elements("%", "%%", "A", "1", "12345", "a", "\u001D1").Select(Encoding.ASCII.GetBytes);
        var contents = from count in Gen.Choose(1, 6) from parts in characters.ArrayOf(count) select parts.SelectMany(part => part).ToArray();

        Prop.ForAll(contents.Where(content => content.Length <= 9).ToArbitrary(), Gen.Elements(1, 10, 27).ToArbitrary(), (content, version) =>
        {
            var options = new QrCodeOptions { MinimumVersion = (QrCodeVersion)version };
            var read = QrCodeReader.Read(QrCodeEncoder.EncodeGs1(Encoding.ASCII.GetString(content), options).Modules);
            return read.IsGs1 && read.Content.AsSpan().SequenceEqual(content)
                && (read.Bits, read.Segments.Count) == Fewest(content, version switch { 1 => 0, 10 => 1, _ => 2 }, gs1: true);
        }).Check(PropertyTests.Settings);
    }

    [Fact]
    public void Gs1_data_no_code_holds_is_refused()
    {
        // 2,331 bytes and what says they are GS1 data fill the largest code at M: 4 bits, 20 for the segment.
        var fits = Repeated(2331);
        ((int)QrCode.Create(fits).Version).Should().Be(40);
        FluentActions.Invoking(() => QrCode.Create(Repeated(2332))).Should().Throw<ArgumentException>().WithParameterName("data").WithMessage("*takes 18680 bits of its 18672*");
        FluentActions.Invoking(() => QrCode.Create(Repeated(7090))).Should().Throw<ArgumentException>().WithParameterName("data").WithMessage("*has 7090 characters*");
        FluentActions.Invoking(() => QrCode.Create((Gs1Data)null!)).Should().Throw<ArgumentNullException>().WithParameterName("data");
        FluentActions.Invoking(() => QrCode.Create(fits, (Action<QrCodeOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("options");

        // An AI may be repeated with its value: here (91)a, four characters and a separator, then what is left.
        static Gs1Data Repeated(int length)
        {
            var last = length % 4 + 8;
            var data = Gs1Data.Parse(string.Concat(Enumerable.Repeat("91a\u001D", (length - last) / 4)) + "92" + new string('b', last - 2));
            data.ElementString.Length.Should().Be(length);
            return data;
        }
    }

    [Theory]
    [InlineData("Facture n° 2026-118", true)]
    [InlineData("\ud83d\ude00", true)]
    [InlineData("INVOICE 2026-118\n", false)]
    public void A_text_outside_ascii_says_it_is_in_utf_8_unless_told_not_to(string text, bool declares)
    {
        var declared = QrCodeReader.Read(QrCode.Create(text).Modules);
        var guessed = QrCodeReader.Read(QrCode.Create(text, options => options.LeaveEncodingUndeclared()).Modules);

        Encoding.UTF8.GetString(declared.Content).Should().Be(text);
        guessed.Content.Should().Equal(declared.Content);
        declared.DeclaresUtf8.Should().Be(declares);
        guessed.DeclaresUtf8.Should().BeFalse();
        QrCodeReader.Read(QrCode.Create(Encoding.UTF8.GetBytes(text)).Modules).DeclaresUtf8.Should().BeFalse("what bytes mean is their writer's to say");
    }

    [Fact]
    public void What_says_the_encoding_takes_its_room()
    {
        // 14 bytes fill 1-M, whose room is 128 bits: the ECI needs 12 more.
        const string Text = "abcdefghijklé";

        ((int)QrCode.Create(Text, options => options.LeaveEncodingUndeclared()).Version).Should().Be(1);
        ((int)QrCode.Create(Text).Version).Should().Be(2);

        // The largest code: 2,953 bytes, or one less with it.
        ((int)QrCode.Create(new string('a', 2950) + "é", options => options.CorrectLow()).Version).Should().Be(40);
        FluentActions.Invoking(() => QrCode.Create(new string('a', 2951) + "é", options => options.CorrectLow())).Should().Throw<ArgumentException>()
            .WithMessage("*takes 23656 bits of its 23648*").And.ParamName.Should().Be("text");
    }

    [Fact]
    public void A_content_no_code_holds_is_refused_and_a_huge_one_before_any_work()
    {
        FluentActions.Invoking(() => QrCode.Create((string)null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => QrCode.Create("a", (Action<QrCodeOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("options");
        FluentActions.Invoking(() => QrCode.Create("a"u8, (Action<QrCodeOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("options");
        FluentActions.Invoking(() => QrCode.Create(string.Empty)).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*none was given*");
        FluentActions.Invoking(() => QrCode.Create([])).Should().Throw<ArgumentException>().WithParameterName("content").WithMessage("*none was given*");
        FluentActions.Invoking(() => QrCode.Create("a\uD800")).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*U+D800 at 1*");
        FluentActions.Invoking(() => QrCode.Create("\uDC00é")).Should().Throw<ArgumentException>().WithMessage("*U+DC00 at 0*");

        // Few enough characters, too many bytes; bytes past the capacity, then past any.
        FluentActions.Invoking(() => QrCode.Create(new string('€', 2000))).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*has 6000 characters or bytes*");
        FluentActions.Invoking(() => QrCode.Create(new byte[2332])).Should().Throw<ArgumentException>().WithParameterName("content").WithMessage("*takes 18676 bits of its 18672*");
        FluentActions.Invoking(() => QrCode.Create(new byte[5597])).Should().Throw<ArgumentException>().WithParameterName("content").WithMessage("*has 5597 characters or bytes*");

        // The length is refused before the text is read into a buffer, which would find the surrogate.
        FluentActions.Invoking(() => QrCode.Create(new string('1', 10_000) + "\uD800")).Should().Throw<ArgumentException>().WithMessage("*has 10001 characters or bytes*");

        var huge = new string('1', 1_000_000);
        var refuse = () =>
        {
            try
            {
                QrCode.Create(huge);
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        };
        Allocations.Least(refuse, out var refused).Should().BeLessThan(16_000);
        refused.Should().BeTrue();
    }

    [Theory]
    [InlineData("https://example.com/i/2026-118", 29)]
    [InlineData("Facture n° 2026-118", 25)]
    public void Encoding_allocates_the_code_alone(string text, int size)
    {
        QrCode.Create(text).Modules.Rows.Should().Be(size);

        // The record, its matrix and the array of its rows, a word each.
        Allocations.Least(() => QrCode.Create(text), out _).Should().BeLessThanOrEqualTo(40 + 32 + 24 + (8 * size));
    }

    [Fact]
    public void Codes_are_equal_by_what_they_say_and_how()
    {
        var code = QrCode.Create("ABC-000123");

        QrCode.Create("ABC-000123"u8).Should().Be(code);
        QrCode.Create("ABC-000123").GetHashCode().Should().Be(code.GetHashCode());
        QrCode.Create("ABC-000124").Should().NotBe(code);
        QrCode.Create("ABC-000123", options => options.CorrectLow()).Should().NotBe(code);
        QrCode.Create("ABC-000123"u8, options => options.CorrectHigh()).Correction.Should().Be(QrCodeCorrection.High);
    }

    [Fact]
    public void A_width_and_a_height_follow_from_the_modules_the_quiet_zone_included()
    {
        var code = QrCode.Create("01234567");

        code.WidthAt(1.5).Should().Be((21 + 8) * 1.5);
        code.HeightForWidth(100).Should().Be(100);

        foreach (var width in new[] { 0, -1, 0.0009, double.NaN, double.PositiveInfinity, 1e39 })
        {
            FluentActions.Invoking(() => code.HeightForWidth(width)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width");
        }
    }

    /// <summary>Tries every way to give a mode to each character, and gives the fewest bits, then the fewest segments.</summary>
    private static (int Bits, int Segments) Fewest(byte[] content, int range, bool gs1 = false)
    {
        var least = (Bits: int.MaxValue, Segments: 0);

        for (var way = 0; way < (int)Math.Pow(3, content.Length); way++)
        {
            var modes = Enumerable.Range(0, content.Length).Select(place => way / (int)Math.Pow(3, place) % 3).ToArray();

            if (modes.Zip(content).All(pair => pair.First == 2 || "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:".IndexOf(gs1 && pair.Second == 0x1D ? '%' : (char)pair.Second, StringComparison.Ordinal) is >= 0 and var value && (pair.First == 1 || value < 10)))
            {
                var (bits, segments) = (0, 0);

                for (var start = 0; start < modes.Length;)
                {
                    var length = modes.Skip(start).TakeWhile(mode => mode == modes[start]).Count();
                    var doubled = gs1 && modes[start] == 1 ? content[start..(start + length)].Count(character => character == '%') : 0;
                    bits += modes[start] switch
                    {
                        0 => 14 + (2 * range) + ((10 * length) + 2) / 3,
                        1 => 13 + (2 * range) + ((11 * (length + doubled)) + 1) / 2,
                        _ => (range == 0 ? 12 : 20) + (8 * length),
                    };
                    segments++;
                    start += length;
                }

                least = (bits, segments).CompareTo(least) < 0 ? (bits, segments) : least;
            }
        }

        return least;
    }
}

/// <summary>What a QR Code's version owes as a value object.</summary>
public sealed class QrCodeVersionContract : ValueObjectContract<QrCodeVersion, int>
{
    /// <inheritdoc/>
    protected override bool DerivesRejectedValues => true;

    /// <inheritdoc/>
    protected override IEnumerable<int> AcceptedValues => [1, 2, 39, 40];

    /// <inheritdoc/>
    protected override IEnumerable<int> RejectedValues => [0, 41, -1, int.MinValue, int.MaxValue];
}
