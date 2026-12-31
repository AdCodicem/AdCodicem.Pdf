using System.Globalization;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The EAN and UPC codes: their numbers, checked, their bars, and their digits where their standard places them.</summary>
public class RetailBarcodeTests
{
    /// <summary>The nominal module, 0.33 mm, in points.</summary>
    private const double Nominal = 0.33 / 25.4 * 72;

    private static readonly LinearBarcodeStyle Helvetica =
        LinearBarcodeStyle.CreateBuilder().TextInFont(PdfTextFont.Standard(PdfStandardFont.Helvetica)).Build();

    private static Gen<string> Digits(int count) => Gen.Elements("0123456789".ToCharArray()).ArrayOf(count).Select(digits => new string(digits));

    /// <summary>The worked examples of Wikipedia's "International Article Number" and "Universal Product Code" (read on 2026-12-30).</summary>
    [Fact]
    public void The_public_worked_examples_are_encoded_as_published()
    {
        Ean13.Complete("400638133393").Text.Should().Be("4006381333931");
        RetailSymbol.Modules(Ean13.Create("4003994155486").Pattern).Should().Be(
            "101" + "0001101" + "0100111" + "0111101" + "0001011" + "0010111" + "0011101" + "01010" + "1100110" + "1001110" + "1001110" + "1011100" + "1001000" + "1010000" + "101");
        Ean8.Complete("7351353").Text.Should().Be("73513537");
        UpcA.Complete("03600029145").Text.Should().Be("036000291452");
        UpcE.Create("065100004327").Text.Should().Be("06543217");
        string.Concat(UpcE.Create("06543217").Pattern.Elements.ToArray()).Should().Be("111" + "4111" + "1231" + "2311" + "1411" + "2212" + "2221" + "111111");
        UpcE.Create("042100005264").Text.Should().Be("04252614");
    }

    [Fact]
    public void Any_number_reads_back_from_its_bars_with_its_check_digit()
    {
        Prop.ForAll(Digits(12).ToArbitrary(), digits =>
        {
            var code = Ean13.Complete(digits);
            RetailSymbol.Thirteen(code.Pattern).Should().Be(code.Text);
            code.Text.Should().Be(digits + Check(digits));
        }).Check(PropertyTests.Settings);
        Prop.ForAll(Digits(11).ToArbitrary(), digits =>
        {
            var code = UpcA.Complete(digits);
            RetailSymbol.Thirteen(code.Pattern).Should().Be("0" + code.Text);
            code.Text.Should().Be(digits + Check("0" + digits));
        }).Check(PropertyTests.Settings);
        Prop.ForAll(Digits(7).ToArbitrary(), digits =>
        {
            var code = Ean8.Complete(digits);
            RetailSymbol.Eight(code.Pattern).Should().Be(code.Text);
            code.Text.Should().Be(digits + Check("00000" + digits));
        }).Check(PropertyTests.Settings);
        Prop.ForAll(Gen.Elements("0", "1").SelectMany(system => Digits(6).Select(digits => system + digits)).ToArbitrary(), digits =>
        {
            var code = UpcE.Complete(digits);
            RetailSymbol.Compressed(code.Pattern).Should().Be(code.Text);
            code.Text.Should().StartWith(digits).And.HaveLength(8);
        }).Check(PropertyTests.Settings);
    }

    /// <summary>The rules of the UPC-E, one a last digit: what each leaves out, and the number it comes back to.</summary>
    [Theory]
    [InlineData("01200000345", "012" + "345" + "0")]
    [InlineData("01210000345", "012" + "345" + "1")]
    [InlineData("01220000345", "012" + "345" + "2")]
    [InlineData("01230000045", "0123" + "45" + "3")]
    [InlineData("01290000099", "0129" + "99" + "3")]
    [InlineData("01234000005", "01234" + "5" + "4")]
    [InlineData("01209000005", "01209" + "5" + "4")]
    [InlineData("01234500005", "012345" + "5")]
    [InlineData("11200100009", "112001" + "9")]
    public void A_upc_a_is_compressed_by_the_rule_its_zeros_meet(string number, string compressed)
    {
        var code = UpcE.Complete(number);

        code.Text[..7].Should().Be(compressed);
        code.Text[7].Should().Be(UpcA.Complete(number).Text[11]);
        UpcE.Create(UpcA.Complete(number).Text).Should().Be(code);
        UpcE.Complete(compressed).Should().Be(code);
        UpcE.Create(code.Text).Should().Be(code);
    }

    [Theory]
    [InlineData("01230000145")]     // A zero short for the rule of 3.
    [InlineData("01230001045")]
    [InlineData("01234000015")]
    [InlineData("01234500004")]     // A last digit that would be read as another rule.
    [InlineData("01234500015")]
    [InlineData("01230010000")]
    public void A_upc_a_no_upc_e_stands_for_is_refused(string number)
    {
        FluentActions.Invoking(() => UpcE.Complete(number)).Should().Throw<ArgumentException>().WithParameterName("digits").WithMessage("*zeros*");
        UpcE.TryCreate(UpcA.Complete(number).Text, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("21200000345")]
    [InlineData("2123450")]
    public void A_upc_e_is_of_number_system_0_or_1(string number) =>
        FluentActions.Invoking(() => UpcE.Complete(number)).Should().Throw<ArgumentException>().WithParameterName("digits").WithMessage("*starts with 0 or 1*2 was given*");

    [Fact]
    public void A_number_without_its_check_digit_is_refused_and_told_what_computes_it()
    {
        // A digit left out of 4006381333931 leaves twelve, which are the start of another article's number.
        Ean13.Complete("400638133931").Text.Should().Be("4006381339315");

        foreach (var (create, digits) in new (Func<string, LinearBarcode?>, string)[]
        {
            (Ean13.Create, "400638133931"), (Ean8.Create, "7351353"), (UpcA.Create, "03600029145"), (UpcE.Create, "0654321"), (UpcE.Create, "06510000432"),
        })
        {
            create.Invoking(make => make(digits)).Should().Throw<ArgumentException>().WithParameterName("digits").WithMessage("* characters were given. Complete computes the check digit*");
        }

        Ean13.TryCreate("400638133931", out _).Should().BeFalse();
        Ean8.TryCreate("7351353", out _).Should().BeFalse();
        UpcA.TryCreate("03600029145", out _).Should().BeFalse();
        UpcE.TryCreate("0654321", out _).Should().BeFalse();
        UpcE.TryCreate("06510000432", out _).Should().BeFalse();
        FluentActions.Invoking(() => Ean13.Create("40063813339")).Should().Throw<ArgumentException>().Which.Message.Should().NotContain("Complete");
    }

    [Fact]
    public void Complete_takes_a_number_without_its_check_digit_alone()
    {
        Refuses(Ean13.Complete, "An EAN-13 is completed from its first 12 digits, and * characters were given*", "4006381333931", "40063813339", "");
        Refuses(Ean8.Complete, "An EAN-8 is completed from its first 7 digits, and * characters were given*", "73513537", "735135");
        Refuses(UpcA.Complete, "A UPC-A is completed from its first 11 digits, and * characters were given*", "036000291452", "0360002914");
        Refuses(UpcE.Complete, "A UPC-E is completed from its first 7 digits, or from the first 11 of the UPC-A*", "06543217", "065100004327", "065432", "0651000043");
        Refuses(Ean13.Complete, "*U+003A is at 11*", "40063813339:");
        Refuses(UpcE.Complete, "*U+002F is at 0*", "/654321", "/6510000432");
        Refuses(UpcE.Complete, "*starts with 0 or 1*", "2654321");

        static void Refuses(Func<string, LinearBarcode> complete, string reason, params string[] numbers)
        {
            foreach (var number in numbers)
            {
                complete.Invoking(make => make(number)).Should().Throw<ArgumentException>(number).WithParameterName("digits").WithMessage(reason);
            }

            complete.Invoking(make => make(null!)).Should().Throw<ArgumentNullException>().WithParameterName("digits");
        }
    }

    [Fact]
    public void Any_text_is_a_number_or_is_refused()
    {
        Prop.ForAll(Gen.OneOf(ArbMap.Default.GeneratorFor<string>(), Gen.Choose(0, 14).SelectMany(Digits)).ToArbitrary(), text =>
        {
            text ??= "";
            Holds(Ean13.TryCreate(text, out var ean13), ean13, text);
            Holds(Ean8.TryCreate(text, out var ean8), ean8, text);
            Holds(UpcA.TryCreate(text, out var upcA), upcA, text);
            Holds(UpcE.TryCreate(text, out var upcE), upcE, text.Length == 12 ? upcE?.Text ?? "" : text);
        }).Check(PropertyTests.Settings);

        Ean13.TryCreate(new string('1', 1_000_000), out _).Should().BeFalse();

        static void Holds(bool taken, LinearBarcode? code, string text)
        {
            taken.Should().Be(code is not null);
            (code?.Text ?? text).Should().Be(text);
        }
    }

    [Fact]
    public void Every_upc_e_that_a_upc_a_gives_expands_to_it()
    {
        Prop.ForAll(Gen.Elements("0", "1").SelectMany(system => Digits(6).Select(digits => system + digits)).ToArbitrary(), digits =>
        {
            var expanded = CompressedNumber.Expand(UpcE.Complete(digits).Text);
            expanded.Should().HaveLength(11);
            CompressedNumber.Expand(UpcE.Complete(expanded).Text).Should().Be(expanded);
        }).Check(PropertyTests.Settings);
    }

    [Theory]
    [InlineData("4006381333930", "An EAN-13 of these digits ends with the check digit 1, and 0 was given: a digit is wrong.*")]
    [InlineData("40063813339", "*13 digits*11*")]
    [InlineData("40063813339311", "*13 digits*14*")]
    [InlineData("", "*13 digits*0*")]
    [InlineData("4006381 33393", "*U+0020 is at 7*")]
    [InlineData("٤٠٠٦٣٨١٣٣٣٩٣١", "*U+0664 is at 0*")]
    [InlineData("/006381333931", "*U+002F is at 0*")]
    [InlineData("400638133393:", "*U+003A is at 12*")]
    public void What_is_no_number_is_refused_with_its_reason(string digits, string reason)
    {
        FluentActions.Invoking(() => Ean13.Create(digits)).Should().Throw<ArgumentException>().WithParameterName(nameof(digits)).WithMessage(reason);
        Ean13.TryCreate(digits, out var code).Should().BeFalse();
        code.Should().BeNull();
    }

    [Theory]
    [InlineData("065432", "*8 digits*12*6 characters were given. (Parameter*")]
    [InlineData("065432170", "A UPC-E has 8 digits*9 characters were given. (Parameter*")]
    [InlineData("0651000043", "A UPC-E has 8 digits*10 characters were given. (Parameter*")]
    [InlineData("0651000043270", "A UPC-E has 8 digits*13 characters were given. (Parameter*")]
    [InlineData("x6543217", "*U+0078 is at 0*")]
    [InlineData("0654321/", "*U+002F is at 7*")]
    [InlineData("06543:17", "*U+003A is at 5*")]
    public void What_is_no_upc_e_is_refused_with_its_reason(string digits, string reason) =>
        FluentActions.Invoking(() => UpcE.Create(digits)).Should().Throw<ArgumentException>().WithParameterName(nameof(digits)).WithMessage(reason);

    [Fact]
    public void Each_code_refuses_a_wrong_check_digit_another_length_and_null()
    {
        Refuses(Ean8.Create, "73513530", "735135", "735135370");
        Refuses(UpcA.Create, "036000291450", "0360002914", "0360002914520");
        Refuses(UpcE.Create, "06543210", "065432", "065432170", "0651000043", "0651000043270", "26543217", "0654321x", "065100004320");

        Ean13.TryCreate("4006381333931", out var ean13).Should().BeTrue();
        Ean8.TryCreate("73513537", out var ean8).Should().BeTrue();
        UpcA.TryCreate("036000291452", out var upcA).Should().BeTrue();
        UpcE.TryCreate("06543217", out var upcE).Should().BeTrue();
        new LinearBarcode?[] { ean13, ean8, upcA, upcE }.Select(code => code!.Text).Should().Equal("4006381333931", "73513537", "036000291452", "06543217");
        Ean8.TryCreate("1", out _).Should().BeFalse();
        UpcA.TryCreate("1", out _).Should().BeFalse();

        static void Refuses(Func<string, LinearBarcode> create, params string[] numbers)
        {
            foreach (var number in numbers)
            {
                create.Invoking(make => make(number)).Should().Throw<ArgumentException>(number).WithParameterName("digits");
            }

            create.Invoking(make => make(null!)).Should().Throw<ArgumentNullException>().WithParameterName("digits");
        }
    }

    [Fact]
    public void The_codes_have_the_quiet_zones_of_their_standard()
    {
        Zones(Ean13.Create("4006381333931")).Should().Be((11, 95, 7));
        Zones(Ean8.Create("73513537")).Should().Be((7, 67, 7));
        Zones(UpcA.Create("036000291452")).Should().Be((9, 95, 9));
        Zones(UpcE.Create("06543217")).Should().Be((9, 51, 7));

        static (int Left, int Bars, int Right) Zones(LinearBarcode code) => (code.LeftQuietZone, code.Pattern.Width, code.RightQuietZone);
    }

    [Fact]
    public void The_digits_are_grouped_between_guards_that_go_down()
    {
        // A module of a point: digits of 10 points, 5.56 wide, their baseline at 2.2; bars from 11, and those of the guards from 6.
        var lines = Lines(Ean13.Create("4006381333931"));

        lines.Should().ContainInOrder("0 2.2 Td", "(4) Tj", "18.32 2.2 Td", "(006381) Tj", "65.32 2.2 Td", "(333931) Tj");
        Low(lines).Should().Equal(11, 13, 57, 59, 103, 105);
        lines.Count(line => line.EndsWith(" 89 re", StringComparison.Ordinal)).Should().Be(24);

        lines = Lines(Ean8.Create("73513537"));
        lines.Should().ContainInOrder("12.88 2.2 Td", "(7351) Tj", "45.88 2.2 Td", "(3537) Tj");
        Low(lines).Should().Equal(7, 9, 39, 41, 71, 73);

        // The outer digits are smaller, in the quiet zones; the bars that say them go down as the guards do.
        lines = Lines(UpcA.Create("036000291452"));
        lines.Should().ContainInOrder("0 2.2 Td", "(0) Tj", "22.6 2.2 Td", "(36000) Tj", "62.6 2.2 Td", "(29145) Tj", "108.9968 2.2 Td", "(2) Tj");
        lines.Should().Contain(line => line.EndsWith(" 7.2 Tf", StringComparison.Ordinal));
        Low(lines).Should().Equal(9, 11, 15, 18, 55, 57, 94, 97, 101, 103);

        lines = Lines(UpcE.Create("06543217"));
        lines.Should().ContainInOrder("0 2.2 Td", "(0) Tj", "16.32 2.2 Td", "(654321) Tj", "62.9968 2.2 Td", "(7) Tj");
        Low(lines).Should().Equal(9, 11, 55, 57, 59);

        static string[] Lines(LinearBarcode code) => GeneratedText.Content(page => page.DrawBarcode(code, 0, 0, code.WidthAt(1), 100, Helvetica));

        static IEnumerable<int> Low(string[] lines) => lines.Where(line => line.EndsWith(" 94 re", StringComparison.Ordinal))
            .Select(line => int.Parse(line.Split(' ')[0], CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Without_digits_every_bar_goes_to_the_foot()
    {
        var code = Ean13.Create("4006381333931");
        var lines = GeneratedText.Content(page => page.DrawBarcode(code, 0, 0, code.WidthAt(1), 100, style => style.HideText()));

        lines.Count(line => line.EndsWith(" 100 re", StringComparison.Ordinal)).Should().Be(30);
    }

    [Fact]
    public void A_text_that_leaves_the_guards_no_room_makes_all_the_digits_smaller()
    {
        // No standard font has digits that wide: the room is that of a layout made for the test.
        var fonts = new PdfFontRegistry();
        var code = Ean8.Create("73513537");
        var labels = LinearPainter.Fit(
            fonts, code.Text, new([new(..4, 0, 10), new(4.., 10, 30, Side: 1, Scale: 0.5)], FirstGuard: 0, Center: 0..0, LastGuard: 0),
            PdfTextFont.Standard(PdfStandardFont.Courier), module: 1, height: 100, PdfColor.Black);

        // Four digits of 0.6 em over ten modules: 24 at 10 points, so 10 / 2.4. The others follow, at half of it, against the right.
        labels.Select(label => double.Round(label.Style.Size, 4)).Should().Equal(4.1667, 2.0833);
        labels.Select(label => double.Round(label.Left, 4)).Should().Equal(0, 25);
    }

    [Fact]
    public void Digits_too_wide_for_any_size_have_the_least_a_text_has()
    {
        var fonts = Substitute.For<IPdfFontRegistry>();
        fonts.Measure(Arg.Any<string>(), Arg.Any<PdfTextStyle>()).Returns(1e9);
        var labels = LinearPainter.Fit(
            fonts, "7351", new([new(..4, 0, 10)], FirstGuard: 0, Center: 0..0, LastGuard: 0),
            PdfTextFont.Standard(PdfStandardFont.Courier), module: 1, height: 100, PdfColor.Black);

        labels.Single().Style.Size.Should().Be((PdfLength)0.0001);
    }

    [Theory]
    [InlineData(0.8)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_size_the_standard_allows_is_drawn_to_the_hundredth_of_a_point(double magnification)
    {
        foreach (var code in new LinearBarcode[] { Ean13.Create("4006381333931"), Ean8.Create("73513537"), UpcA.Create("036000291452"), UpcE.Create("06543217") })
        {
            var width = code.WidthAt(Nominal * magnification);

            foreach (var rounded in new[] { double.Floor(width * 100) / 100, double.Ceiling(width * 100) / 100 })
            {
                GeneratedText.Content(page => page.DrawBarcode(code, 0, 0, rounded, 60, Helvetica)).Should().Contain("f");
            }
        }
    }

    [Theory]
    [InlineData(0.8 - 0.005)]
    [InlineData(2 + 0.005)]
    public void The_bounds_of_a_size_are_sizes_themselves(double magnification) =>
        Measures.RetailModule(Nominal * magnification, 1, "width").Should().Be(Nominal * magnification);

    [Theory]
    [InlineData(0.79)]
    [InlineData(2.01)]
    [InlineData(0)]
    [InlineData(double.NaN)]
    [InlineData(-1)]
    public void Another_size_is_refused_before_anything_is_drawn(double magnification)
    {
        GeneratedText.Content(page => FluentActions.Invoking(() => page.DrawBarcode(Ean13.Create("4006381333931"), 0, 0, 113 * Nominal * magnification, 60))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width")).Should().BeEmpty();
    }

    /// <summary>The check digit as the weights by place say it: 1 for the first of twelve digits, 3 for the second, in turn.</summary>
    private static int Check(string twelve) => (1000 - twelve.Select((digit, index) => (digit - '0') * (index % 2 == 0 ? 1 : 3)).Sum()) % 10;
}
