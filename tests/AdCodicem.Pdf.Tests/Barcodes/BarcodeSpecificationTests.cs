using System.Globalization;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The text a template or a command line gives a code by: the code and the size it makes, and what is refused, with where.</summary>
public class BarcodeSpecificationTests
{
    private const double Millimeter = 72 / 25.4;

    public static TheoryData<string, Barcode> Codes => new()
    {
        { "code128?data=ABC-1", Code128.Create("ABC-1") },
        { "code128?data=(01)09506000134352&gs1=yes", Code128.Create(Gs1Data.Parse("(01)09506000134352")) },
        { "ean13?data=4006381333931", Ean13.Create("4006381333931") },
        { "ean8?data=96385074", Ean8.Create("96385074") },
        { "upca?data=036000291452", UpcA.Create("036000291452") },
        { "upce?data=04252614", UpcE.Create("04252614") },
        { "upce?data=042100005264", UpcE.Create("042100005264") },
        { "pdf417?data=A;B", Pdf417.Create("A;B") },
        { "pdf417?data=A&correct=0", Pdf417.Create("A", options => options.CorrectAtLevel(0)) },
        { "pdf417?correct=8&data=A", Pdf417.Create("A", options => options.CorrectAtLevel(8)) },
        { "qr?data=A", QrCode.Create("A") },
        { "qr?data=A&correct=low", QrCode.Create("A", options => options.CorrectLow()) },
        { "qr?data=A&correct=medium", QrCode.Create("A") },
        { "qr?data=A&correct=quartile", QrCode.Create("A", options => options.CorrectQuartile()) },
        { "qr?data=A&correct=high", QrCode.Create("A", options => options.CorrectHigh()) },
        { "qr?gs1=yes&correct=high&data=(91)A", QrCode.Create(Gs1Data.Parse("(91)A"), options => options.CorrectHigh()) },
        { "datamatrix?data=A", DataMatrix.Create("A") },
        { "datamatrix?data=(91)A&gs1=yes", DataMatrix.Create(Gs1Data.Parse("(91)A")) },
    };

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de-CH")]
    [InlineData("ar-SA")]
    public void A_size_is_read_the_same_under_any_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

        try
        {
            BarcodeSpecification.Parse("qr?data=A&width=80.5").Width.Should().Be(80.5);
            BarcodeSpecification.Check("qr?data=A&width=80,5").Value.Should().BeOfType<BarcodeSpecificationFault>();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Each_symbology_makes_the_code_its_type_does(string text, Barcode expected) => Drawn(BarcodeSpecification.Parse(text).Code).Should().Equal(Drawn(expected));

    [Theory]
    [InlineData("a%20b", "a b")]
    [InlineData("a+b=c?d#e", "a+b=c?d#e")]
    [InlineData("%C3%a9t%C3%A9", "été")]
    [InlineData("été", "été")]
    [InlineData("%F0%9F%98%80%26", "\U0001F600&")]
    [InlineData("\U0001F600%25", "\U0001F600%")]
    [InlineData("%EF%BF%BD", "\uFFFD")]
    public void An_escape_is_a_byte_of_UTF_8_and_anything_else_is_itself(string written, string content) =>
        Drawn(BarcodeSpecification.Parse($"qr?data={written}").Code).Should().Equal(Drawn(QrCode.Create(content)));

    [Theory]
    [InlineData("", 0, "The symbology is one of code128, ean13, ean8, upca, upce, pdf417, qr, datamatrix.")]
    [InlineData("QR?data=A", 0, "The symbology is one of")]
    [InlineData("?data=A", 0, "The symbology is one of")]
    [InlineData("qr&data=A", 0, "The symbology is one of")]
    [InlineData("qr", 2, "needs its content")]
    [InlineData("qr?", 3, "An option is a name")]
    [InlineData("qr?width=10", 11, "needs its content")]
    [InlineData("qr?data=A&", 10, "An option is a name")]
    [InlineData("qr?data=A&B", 10, "written %26")]
    [InlineData("qr?data=A&B=C", 10, "they are data, width, height, correct, gs1, text. An ampersand that belongs to the content is written %26.")]
    [InlineData("qr?data=A&Width=1", 10, "No option has this name")]
    [InlineData("qr?=A", 3, "No option has this name")]
    [InlineData("qr?data=A&data=B", 10, "The option data is given twice.")]
    [InlineData("qr?data=A&height=10", 10, "The symbology qr does not take height.")]
    [InlineData("datamatrix?data=A&height=10", 18, "does not take height")]
    [InlineData("datamatrix?data=A&correct=low", 18, "does not take correct")]
    [InlineData("datamatrix?data=A&text=hide", 18, "does not take text")]
    [InlineData("pdf417?data=A&gs1=yes", 14, "does not take gs1")]
    [InlineData("pdf417?data=A&text=hide", 14, "does not take text")]
    [InlineData("code128?data=A&correct=low", 15, "does not take correct")]
    [InlineData("ean13?data=A&gs1=yes", 13, "does not take gs1")]
    [InlineData("upce?data=A&correct=1", 12, "does not take correct")]
    [InlineData("qr?data=A&gs1=no", 14, "The value of gs1 is yes")]
    [InlineData("ean8?data=A&text=show", 17, "The value of text is hide")]
    [InlineData("qr?data=A&correct=5", 18, "low, medium, quartile or high")]
    [InlineData("qr?data=A&correct=", 18, "low, medium, quartile or high")]
    [InlineData("pdf417?data=A&correct=9", 22, "a level, 0 to 8")]
    [InlineData("pdf417?data=A&correct=/", 22, "a level, 0 to 8")]
    [InlineData("pdf417?data=A&correct=12", 22, "a level, 0 to 8")]
    [InlineData("qr?data=", 8, "none was given")]
    [InlineData("qr?data=AB%", 10, "written %25")]
    [InlineData("qr?data=AB%4", 10, "written %25")]
    [InlineData("qr?data=AB%4G", 10, "written %25")]
    [InlineData("qr?data=AB%G4", 10, "written %25")]
    [InlineData("qr?data=AB%4&width=9", 10, "written %25")]
    [InlineData("qr?data=A%41%%", 12, "written %25")]
    [InlineData("qr?data=A%C3", 9, "no character in UTF-8")]
    [InlineData("qr?data=A%C3xA9", 9, "no character in UTF-8")]
    [InlineData("qr?gs1=yes&data=%F0%9F%98%80%28%7A%7A%291", 16, "No Application Identifier")]
    [InlineData("qr?gs1=yes&data=(91)%F0%9F%98%80(zz)1", 20, "(91)")]
    [InlineData("qr?gs1=yes&data=(10)%F0%9F%98%80ABCDEFGHIJKLMNOPQRS", 50, "(10)")]
    [InlineData("qr?data=A%C3é", 9, "no character in UTF-8")]
    [InlineData("qr?data=A%41%80", 12, "no character in UTF-8")]
    [InlineData("qr?data=%ED%A0%80", 8, "no character in UTF-8")]
    [InlineData("qr?data=%C0%80", 8, "no character in UTF-8")]
    [InlineData("code128?data=A%C3%A9", 14, "A Code 128 holds ASCII characters alone, and U+00E9 is none.")]
    [InlineData("code128?data=ABCDEFGHIé", 22, "U+00E9 is none.")]
    [InlineData("code128?data=%41%7F%C2%80", 19, "U+0080 is none.")]
    [InlineData("code128?data=%41%F0%9F%98%80", 16, "U+1F600 is none.")]
    [InlineData("ean13?data=400638133393A", 23, "An EAN-13 holds digits alone, and U+0041 is none.")]
    [InlineData("ean13?data=%34%30%306381333931%C3%A9", 30, "U+00E9 is none.")]
    [InlineData("ean8?data=/", 10, "An EAN-8 holds digits alone, and U+002F is none.")]
    [InlineData("upca?data=0:", 11, "A UPC-A holds digits alone, and U+003A is none.")]
    [InlineData("upce?data=04 252614", 12, "A UPC-E holds digits alone, and U+0020 is none.")]
    [InlineData("ean13?data=", 11, "0 characters were given")]
    [InlineData("ean13?data=4006381333932", 11, "ends with the check digit 1")]
    [InlineData("ean13?data=40063813339310", 11, "13 digits")]
    [InlineData("ean13?data=400638133393", 11, "These 12 digits lack their check digit, the last of the number: where none of them is missing or wrong, it is 1.")]
    [InlineData("ean13?data=978742701410", 11, "These 12 digits lack their check digit, the last of the number: where none of them is missing or wrong, it is 0. They can also be a whole UPC-A, which upca draws.")]
    [InlineData("ean13?data=036000291452", 11, "They can also be a whole UPC-A, which upca draws.")]
    [InlineData("ean13?data=40063813339A", 22, "U+0041 is none.")]
    [InlineData("upce?data=03600029145", 10, "too few zeros")]
    [InlineData("upce?data=2123456", 10, "starts with 0 or 1")]
    [InlineData("ean8?data=9638507", 10, "it is 4.")]
    [InlineData("upca?data=03600029145", 10, "it is 2.")]
    [InlineData("upce?data=0425261", 10, "it is 4.")]
    [InlineData("upce?data=04210000526", 10, "it is 4.")]
    [InlineData("code128?data=(01)09506000134353&gs1=yes", 30, "(01)")]
    [InlineData("code128?gs1=yes&data=%2801%2909506%30%300134353", 46, "(01)")] // the character, past the escapes before it
    [InlineData("qr?data=(91)%C3%A9&gs1=yes", 12, "(91)")]
    [InlineData("qr?data=%F0%9F%98%80&gs1=yes", 8, "No Application Identifier")]
    [InlineData("code128?data=(91)AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA&gs1=yes", 13, "48 characters")]
    [InlineData("qr?data=A&width=", 16, "A width is a number of points, such as 80 or 56.7.")]
    [InlineData("qr?data=A&width=1e2", 16, "A width is a number")]
    [InlineData("qr?data=A&width=-1", 16, "A width is a number")]
    [InlineData("qr?data=A&width=1,5", 16, "A width is a number")]
    [InlineData("qr?data=A&width= 1", 16, "A width is a number")]
    [InlineData("qr?data=A&width=0", 16, "0.001 point or more")]
    [InlineData("qr?data=A&width=0.01", 16, "A code of 29 modules is 0.029 points wide or more")]
    [InlineData("qr?data=A&width=NaN", 16, "A width is a number")]
    [InlineData("qr?data=A&width=340282356779733661637539395458142568447.9", 16, "14,400 points")]
    [InlineData("qr?data=A&width=14400.1", 16, "14,400 points")]
    [InlineData("qr?data=A&width=.", 16, "A width is a number")]
    [InlineData("qr?data=A&width=80\0", 16, "A width is a number")]
    [InlineData("code128?data=A&height=14401", 22, "14,400 points")]
    [InlineData("pdf417?data=A&height=14401", 21, "14,400 points")]
    [InlineData("pdf417?data=A&height=x", 21, "A height is a number")]
    [InlineData("pdf417?data=A&height=0", 21, "0.001 point or more")]
    [InlineData("pdf417?data=A&height=0.02", 21, "This code is 0.034 points high or more")]
    [InlineData("pdf417?data=A&height=NaN&width=9", 21, "A height is a number")]
    [InlineData("code128?data=A&height=0", 22, "0.001 point or more")]
    [InlineData("code128?data=A&height=0&width=0", 30, "0.001 point or more")]
    [InlineData("ean13?data=4006381333931&width=80", 31, "80 % to 200 %")]
    [InlineData("code128?data=(91)A&gs1=yes&width=469", 33, "468 points wide at most")]
    public void What_is_no_specification_is_refused_where_it_is_wrong(string text, int position, string message)
    {
        var fault = BarcodeSpecification.Check(text).Value.Should().BeOfType<BarcodeSpecificationFault>().Subject;

        fault.Message.Should().Contain(message).And.EndWith(".").And.NotContain("Parameter").And.NotContain("Actual value").And.NotContain("Complete");
        fault.Position.Should().Be(position);
        var thrown = FluentActions.Invoking(() => BarcodeSpecification.Parse(text)).Should().Throw<BarcodeSpecificationException>().Which;
        thrown.Fault.Should().Be(fault);
        thrown.Message.Should().Be(string.Create(CultureInfo.InvariantCulture, $"The barcode specification is wrong at position {position}: {fault.Message}"));
    }

    [Fact]
    public void A_lone_surrogate_is_refused_where_it_is()
    {
        // Not a row of the table: a test's name is written in UTF-8, which has no such character.
        foreach (var half in new[] { "\uD83D", "\uDE00" })
        {
            var fault = BarcodeSpecification.Check($"qr?data=%41{half}B").Value.Should().BeOfType<BarcodeSpecificationFault>().Subject;
            fault.Position.Should().Be(11);
            fault.Message.Should().Contain("half a surrogate pair");
        }
    }

    [Fact]
    public void Null_is_refused()
    {
        FluentActions.Invoking(() => BarcodeSpecification.Check(null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => BarcodeSpecification.Parse(null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
    }

    [Theory]
    [InlineData("code128", 250, false)]
    [InlineData("pdf417", 2710, false)]
    [InlineData("datamatrix", 3116, false)]
    [InlineData("qr", 7089, false)]
    [InlineData("qr", 7089, true)]
    public void A_content_as_long_as_the_symbology_holds_is_read_and_one_longer_than_any_is_refused_before_it_is_decoded(string symbology, int most, bool escaped)
    {
        var correct = symbology == "qr" ? "&correct=low" : symbology == "pdf417" ? "&correct=0" : string.Empty;
        string Of(int digits) => $"{symbology}?data={(escaped ? string.Concat(Enumerable.Repeat("%31", digits)) : new string('1', digits))}{correct}";
        BarcodeSpecification.Check(Of(most)).Value.Should().BeOfType<BarcodeSpecification>();
        BarcodeSpecification.Check(Of(most + 1)).Value.Should().BeOfType<BarcodeSpecificationFault>();

        // What follows the length refused is no escape, which decoding it would meet.
        BarcodeSpecification.Check($"{symbology}?data={new string('1', 3 * most)}%").Value.Should().BeOfType<BarcodeSpecificationFault>()
            .Which.Message.Should().Be(string.Create(CultureInfo.InvariantCulture, $"No {symbology} holds a content this long: {most} characters at most."));
        BarcodeSpecification.Check($"{symbology}?data={new string('1', (3 * most) - 1)}%").Value.Should().BeOfType<BarcodeSpecificationFault>()
            .Which.Message.Should().Contain("%25");
    }

    [Fact]
    public void GS1_data_may_be_twice_as_long_for_its_parentheses()
    {
        // 90 characters at most a value: 7,089 are more than a code holds once its parentheses are out.
        var data = string.Concat(Enumerable.Range(0, 60).Select(_ => "(91)" + new string('1', 90)));
        var escaped = data.Replace("(", "%28", StringComparison.Ordinal).Replace(")", "%29", StringComparison.Ordinal);
        escaped = escaped.Replace("1", "%31", StringComparison.Ordinal);
        escaped.Length.Should().BeInRange((3 * 2710) + 1, 6 * 7089);

        BarcodeSpecification.Check($"qr?gs1=yes&correct=low&data={escaped}").Value.Should().BeOfType<BarcodeSpecification>();
        BarcodeSpecification.Check($"code128?gs1=yes&data={new string('1', 1500)}%").Value.Should().BeOfType<BarcodeSpecificationFault>().Which.Message.Should().Be("No code128 holds GS1 data this long.");
        BarcodeSpecification.Check($"code128?gs1=yes&data={new string('1', 1499)}%").Value.Should().BeOfType<BarcodeSpecificationFault>().Which.Message.Should().Contain("%25");
    }

    [Fact]
    public void A_code_given_no_size_has_modules_a_scanner_reads()
    {
        Sized("qr?data=A", 29, 29);
        Sized("datamatrix?data=A", 12, 12);
        var pdf417 = Pdf417.Create("A");
        Sized("pdf417?data=A", pdf417.WidthAt(1), pdf417.HeightForWidth(pdf417.WidthAt(1)));
        Sized("code128?data=A&text=hide", 66, 15 * Millimeter);
        Sized("code128?data=A", 66, (15 * Millimeter) + 11);
        Sized("ean13?data=4006381333931&text=hide", 37.29 * Millimeter, 22.85 * Millimeter);
        Sized("upca?data=036000291452&text=hide", 37.29 * Millimeter, 22.85 * Millimeter);
        Sized("upce?data=04252614&text=hide", 22.11 * Millimeter, 22.85 * Millimeter);
        Sized("ean8?data=96385074&text=hide", 26.73 * Millimeter, 18.23 * Millimeter);
        Sized("ean8?data=96385074", 26.73 * Millimeter, (18.23 + (0.33 * 11)) * Millimeter);
    }

    [Fact]
    public void A_GS1_128_given_no_size_is_no_wider_than_its_standard_allows()
    {
        var longest = BarcodeSpecification.Parse($"code128?gs1=yes&data=(91){new string('A', 46)}");

        longest.Code.WidthAt(1).Should().BeGreaterThan(468);
        longest.Width.Should().Be(468);
        Drawn(longest).Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("qr?data=A&width=58", 58, 58)]
    [InlineData("code128?data=A&width=132&height=20.5", 132, 20.5)]
    [InlineData("code128?data=A&height=30", 66, 30)]
    [InlineData("ean13?data=4006381333931&width=200&height=1", 200, 1)]
    [InlineData("code128?data=A&width=.5&height=5.", 0.5, 5)]
    public void A_size_asked_is_the_code_s(string text, double width, double height) => Size(text).Should().Be((width, height));

    [Fact]
    public void The_bars_of_a_retail_code_are_as_high_as_its_width_asks_and_those_of_a_Code_128_are_not()
    {
        Size(FormattableString.Invariant($"ean13?data=4006381333931&text=hide&width={2 * 37.29 * Millimeter:R}")).Height.Should().BeApproximately(2 * 22.85 * Millimeter, 1e-9);
        Size("code128?data=A&text=hide&width=132").Height.Should().Be(15 * Millimeter);

        // The text of wide modules is a quarter of the height at most.
        Size("code128?data=A&width=660").Height.Should().BeApproximately(15 * Millimeter / 0.725, 1e-9);
    }

    [Fact]
    public void A_PDF417_is_as_large_as_fits_its_width_and_its_height()
    {
        var high = Pdf417.Create("A").HeightForWidth(100);

        Size("pdf417?data=A&width=100").Should().Be((100, high));
        Size("pdf417?data=A&width=100&height=1000").Should().Be((100, high));
        Size(FormattableString.Invariant($"pdf417?data=A&width=1000&height={high:R}")).Width.Should().BeApproximately(100, 1e-9);
        Size(FormattableString.Invariant($"pdf417?data=A&height={high:R}")).Width.Should().BeApproximately(100, 1e-9);
        Size(FormattableString.Invariant($"pdf417?data=A&height={high:R}")).Height.Should().Be(high);
        Size("pdf417?data=AAA&correct=3&width=0.09&height=0.061").Width.Should().Be(0.09);
        var least = Pdf417.Create("A").HeightForWidth(Pdf417.Create("A").WidthAt(0.001));
        Size(FormattableString.Invariant($"pdf417?data=A&height={least:R}")).Height.Should().Be(least);
    }

    [Fact]
    public void A_code_as_large_as_a_page_is_drawn()
    {
        Sized("code128?data=4006381333931&width=14400&height=14400", 14_400, 14_400);
        Sized("qr?data=A&width=14400", 14_400, 14_400);
        Size("pdf417?data=A&height=14400").Height.Should().BeLessThanOrEqualTo(14_400);
        Drawn(BarcodeSpecification.Parse("code128?data=4006381333931&width=14400&height=14400")).Should().NotBeEmpty();
        Drawn(BarcodeSpecification.Parse("pdf417?data=A&height=14400")).Should().NotBeEmpty();
        Drawn(BarcodeSpecification.Parse("code128?data=A&width=0.066&height=0.001")).Should().NotBeEmpty();
    }

    [Fact]
    public void It_is_drawn_at_its_size_with_its_text_or_without()
    {
        var linear = Code128.Create("ABC-1");
        var shown = BarcodeSpecification.Parse("code128?data=ABC-1&width=100&height=40");
        shown.ShowsText.Should().BeTrue();

        Drawn(shown).Should().Equal(Drawn(drawing => drawing.DrawBarcode(linear, 7, 9, 100, 40)));
        var hidden = BarcodeSpecification.Parse("code128?data=ABC-1&width=100&height=40&text=hide");
        hidden.ShowsText.Should().BeFalse();
        Drawn(hidden).Should().Equal(Drawn(drawing => drawing.DrawBarcode(linear, 7, 9, 100, 40, style => style.HideText())));
        var matrix = BarcodeSpecification.Parse("qr?data=ABC-1&width=100");
        matrix.ShowsText.Should().BeFalse();
        Drawn(matrix).Should().Equal(Drawn(drawing => drawing.DrawBarcode(QrCode.Create("ABC-1"), 7, 9, 100)));
    }

    [Fact]
    public void Drawing_none_or_on_none_is_refused()
    {
        var canvas = new RecordedCanvas(new PdfFontRegistry());
        var specification = BarcodeSpecification.Parse("qr?data=A");

        FluentActions.Invoking(() => canvas.DrawBarcode((BarcodeSpecification)null!, 0, 0)).Should().Throw<ArgumentNullException>().WithParameterName("specification");
        FluentActions.Invoking(() => ((IPdfCanvas)null!).DrawBarcode(specification, 0, 0)).Should().Throw<ArgumentNullException>().WithParameterName("canvas");
    }

    [Fact]
    public void Any_text_is_a_specification_or_a_fault_within_it()
    {
        var pieces = Gen.Elements(
            "code128", "ean13", "ean8", "upca", "upce", "pdf417", "qr", "datamatrix", "?", "&", "=", "data=", "width=", "height=", "correct=", "gs1=yes", "text=hide", "%", "%4", "%41", "%C3", "%A9", "%F0%9F%98%80",
            "(01)", "(10)", "09506000134352", "4006381333931", "0", "8", "high", "\uD83D", "é", "\0", "\\(", ".", "1e9", "14400", "0.1", "999999999999999999999999999999999999999999");
        var texts = Gen.OneOf(
            ArbMap.Default.GeneratorFor<string>().Where(static text => text is not null),
            Gen.ListOf(pieces).Select(static list => string.Concat(list)),
            Gen.ListOf(pieces).Select(static list => $"qr?data={string.Concat(list)}"),
            Gen.ListOf(pieces).Select(static list => $"code128?gs1=yes&data=(91){string.Concat(list)}"),
            Gen.ListOf(pieces).Select(static list => $"pdf417?data=A&{string.Concat(list)}"));

        Prop.ForAll(texts.ToArbitrary(), static text => BarcodeSpecification.Check(text) switch
        {
            BarcodeSpecification specification => specification.Width >= 0.001 && specification.Height >= 0.001 && Drawn(specification).Length > 0,
            BarcodeSpecificationFault fault => fault.Position >= 0 && fault.Position <= text.Length && fault.Message.Length > 0,
            null => false,
        }).Check(PropertyTests.Settings);
    }

    [Fact]
    public void A_content_escaped_whole_is_read_back()
    {
        var texts = ArbMap.Default.GeneratorFor<string>().Where(static text => text is { Length: > 0 and < 200 } && text.IsNormalized()).ToArbitrary();

        Prop.ForAll(texts, static text => Drawn(BarcodeSpecification.Parse($"qr?data={Uri.EscapeDataString(text)}").Code).SequenceEqual(Drawn(QrCode.Create(text)))).Check(PropertyTests.Settings);
    }

    private static (double Width, double Height) Size(string text)
    {
        var specification = BarcodeSpecification.Parse(text);
        return (specification.Width, specification.Height);
    }

    private static void Sized(string text, double width, double height)
    {
        var size = Size(text);
        size.Width.Should().BeApproximately(width, 1e-9, text);
        size.Height.Should().BeApproximately(height, 1e-9, text);
    }

    private static byte[] Drawn(Barcode code) => code switch
    {
        LinearBarcode linear => Drawn(canvas => canvas.DrawBarcode(linear, 0, 0, linear is Code128 ? 300 : linear.WidthAt(1), 50)),
        MatrixBarcode matrix => Drawn(canvas => canvas.DrawBarcode(matrix, 0, 0, 100)),
    };

    private static byte[] Drawn(BarcodeSpecification specification) => Drawn(canvas => canvas.DrawBarcode(specification, 7, 9));

    private static byte[] Drawn(Action<IPdfCanvas> draw)
    {
        using var output = new MemoryStream();
        using var document = new PdfGenerator().Begin(output);
        draw(document.AddPage(PdfPageSize.A4));
        document.Finish();
        return output.ToArray();
    }
}
