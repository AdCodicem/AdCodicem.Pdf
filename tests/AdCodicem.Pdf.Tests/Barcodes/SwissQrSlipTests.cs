using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using NSubstitute;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The slip of a Swiss QR-bill: where each part lies, in millimeters from its bottom left corner, and what is printed in it.</summary>
/// <remarks>The measures are those of SIX's guidelines, version 2.4, 3.3 to 3.7 and 6.4; the names and accounts, those they print.</remarks>
public class SwissQrSlipTests
{
    private const double Millimeter = 72 / 25.4;

    private static readonly PdfFontRegistry Fonts = new(PdfFontRegistryOptions.CreateBuilder().AddLiberationFonts().Build());
    private static readonly SwissQrParty Creditor = new("Max Muster & Söhne", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "123");
    private static readonly SwissQrParty Debtor = new("Simon Muster", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "1");
    private static readonly ModuleMatrix Code = new(77, 77, [.. Enumerable.Repeat(ulong.MaxValue, 154)]);

    private static SwissQrBill Full => SwissQrBill.CreateBuilder()
        .PaidTo((Iban)"CH4431999123000889012", Creditor).OwedBy(Debtor).Amount(1949.75m).Reference((SwissQrReference)"210000000003139471430009017")
        .Message("Order from 15.10.2020").BillingInformation("//S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30")
        .AlternativeScheme("Name AV1: UV;UltraPay005;12345").AlternativeScheme("eBill/B/simon.muster@example.com").Build();

    private static SwissQrBill Blank => SwissQrBill.CreateBuilder().PaidTo((Iban)"CH5204835012345671000", new("Muster Stiftung", "3001", "Bern", CountryCode.Switzerland, "P.O. box")).Build();

    [Fact]
    public void A_full_bill_prints_each_value_under_its_heading_in_the_order_and_the_groups_of_the_guidelines()
    {
        var texts = Draw(Full).Texts;

        texts.Where(text => text.X < 62 * Millimeter).Select(Shown).Should().Equal(
            "11b Receipt",
            "6b Account / Payable to", "8 CH44 3199 9123 0008 8901 2", "8 Max Muster & Söhne", "8 Musterstrasse 123", "8 8000 Seldwyla",
            "6b Reference", "8 21 00000 00003 13947 14300 09017",
            "6b Payable by", "8 Simon Muster", "8 Musterstrasse 1", "8 8000 Seldwyla",
            "6b Currency", "6b Amount", "8 CHF", "8 1 949.75",
            "6b Acceptance point");
        texts.Where(text => text.X > 62 * Millimeter).Select(Shown).Should().Equal(
            "11b Payment part",
            "8b Account / Payable to", "10 CH44 3199 9123 0008 8901 2", "10 Max Muster & Söhne", "10 Musterstrasse 123", "10 8000 Seldwyla",
            "8b Reference", "10 21 00000 00003 13947 14300 09017",
            "8b Additional information", "10 Order from 15.10.2020", "10 //S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30",
            "8b Payable by", "10 Simon Muster", "10 Musterstrasse 1", "10 8000 Seldwyla",
            "8b Currency", "8b Amount", "10 CHF", "10 1 949.75",
            "7b Name AV1", "7 : UV;UltraPay005;12345", "7b eBill", "7 /B/simon.muster@example.com");
        texts.Select(text => text.Family.Value).Distinct().Should().Equal("Liberation Sans");
    }

    [Fact]
    public void Each_section_starts_where_the_guidelines_put_it()
    {
        var texts = Draw(Full).Texts;

        // The top of a text is 0.905 of its size over its baseline.
        Place("Receipt").Should().Be((5, 100));
        Place("Payment part").Should().Be((67, 100));
        Place("Account / Payable to").Should().Be((5, 93));
        Place("Account / Payable to", 1).Should().Be((118, 100));
        Place("Currency").Should().Be((5, 37));
        Place("Amount").Should().Be((17, 37));
        Place("Currency", 1).Should().Be((67, 37));
        Place("Amount", 1).Should().Be((82, 37));
        Place("Name AV1").Should().Be((67, 15));
        Place("Acceptance point").Y.Should().Be(23);

        // Right-aligned with the receipt's margin.
        var acceptance = texts.Single(text => text.Value == "Acceptance point");
        ((acceptance.X + SwissQrSlipFonts.Of(Fonts).Measure("Acceptance point", 6, bold: true)) / Millimeter).Should().BeApproximately(57, 0.001);

        (double X, double Y) Place(string value, int occurrence = 0)
        {
            var text = texts.Where(text => text.Value == value).ElementAt(occurrence);
            return (Math.Round(text.X / Millimeter, 3), Math.Round((text.Y + (0.905 * text.Size)) / Millimeter, 3));
        }
    }

    [Theory]
    [InlineData(SwissQrLanguage.German, "Empfangsschein|Konto / Zahlbar an|Zahlbar durch (Name/Adresse)|Währung|Betrag|Annahmestelle|Zahlteil", "Referenz|Zusätzliche Informationen|Zahlbar durch")]
    [InlineData(SwissQrLanguage.French, "Récépissé|Compte / Payable à|Payable par (nom/adresse)|Monnaie|Montant|Point de dépôt|Section paiement", "Référence|Informations supplémentaires|Payable par")]
    [InlineData(SwissQrLanguage.Italian, "Ricevuta|Conto / Pagabile a|Pagabile da (nome/indirizzo)|Valuta|Importo|Punto di accettazione|Sezione pagamento", "Riferimento|Informazioni supplementari|Pagabile da")]
    [InlineData(SwissQrLanguage.Romansh, "Quittanza|Conto / Da pajar a|Da pajar da (num/adressa)|Valuta|Import|Post da recepziun|Part da pajament", "Referenza|Infurmaziuns supplementaras|Da pajar da")]
    [InlineData(SwissQrLanguage.English, "Receipt|Account / Payable to|Payable by (name/address)|Currency|Amount|Acceptance point|Payment part", "Reference|Additional information|Payable by")]
    public void The_headings_are_those_of_the_guidelines_glossary(SwissQrLanguage language, string blank, string full)
    {
        Draw(Blank, language).Texts.Where(text => text.Bold).Select(text => text.Value).Distinct().Should().Equal(blank.Split('|'));
        Draw(Full, language).Texts.Where(text => text.Bold).Select(text => text.Value).Should().Contain(full.Split('|'));
    }

    [Fact]
    public void A_slip_drawn_has_the_code_of_its_bill()
    {
        var bill = Full;
        var (drawn, expected) = (new RecordedCanvas(Fonts), new RecordedCanvas(Fonts));

        drawn.DrawSwissQrBill(bill, SwissQrLanguage.French);

        var code = QrCode.Create(Encoding.UTF8.GetBytes(bill.Payload), new QrCodeOptions { InBytesAlone = true });
        var read = QrCodeReader.Read(code.Modules);
        (read.Level, read.DeclaresUtf8, Encoding.UTF8.GetString(read.Content)).Should().Be((1, false, bill.Payload));
        read.Segments.Should().ContainSingle().Which.Mode.Should().Be(2);
        SwissQrSlip.Draw(expected, bill, SwissQrLanguage.French, SwissQrBillLayout.Default, code.Modules);
        drawn.Operators().Should().Equal(expected.Operators());
        drawn.Texts.Should().Equal(expected.Texts);
    }

    [Fact]
    public void A_layout_is_given_whole_or_set_from_the_default()
    {
        var (given, set) = (new RecordedCanvas(Fonts), new RecordedCanvas(Fonts));

        given.DrawSwissQrBill(Full, SwissQrLanguage.German, SwissQrBillLayout.CreateBuilder().At(10, 20).OnPerforatedPaper().Build());
        set.DrawSwissQrBill(Full, SwissQrLanguage.German, layout => layout.At(10, 20).OnPerforatedPaper());

        set.Operators().Should().Equal(given.Operators());
        set.Texts.Should().Equal(given.Texts);
        set.Texts[0].X.Should().BeApproximately(10 + (5 * Millimeter), 0.001);
    }

    [Fact]
    public void What_is_missing_is_refused_by_name()
    {
        var canvas = new RecordedCanvas(Fonts);

        FluentActions.Invoking(() => ((IPdfCanvas)null!).DrawSwissQrBill(Full, SwissQrLanguage.German)).Should().Throw<ArgumentNullException>().WithParameterName("canvas");
        FluentActions.Invoking(() => canvas.DrawSwissQrBill(null!, SwissQrLanguage.German)).Should().Throw<ArgumentNullException>().WithParameterName("bill");
        FluentActions.Invoking(() => canvas.DrawSwissQrBill(Full, SwissQrLanguage.German, (Action<SwissQrBillLayoutBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("layout");
        FluentActions.Invoking(() => canvas.DrawSwissQrBill(Full, (SwissQrLanguage)5)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("language");
        canvas.Operators().Should().BeEmpty();
    }

    [Fact]
    public void The_code_is_46_millimeters_wide_whatever_its_version_and_the_cross_lies_over_its_middle()
    {
        foreach (var modules in new[] { 21, 77, 117 })
        {
            var canvas = new RecordedCanvas(Fonts);
            SwissQrSlip.Draw(canvas, Full, SwissQrLanguage.English, SwissQrBillLayout.Default, new(modules, modules, [.. Enumerable.Repeat(ulong.MaxValue, modules * 2)]));
            var operators = canvas.Operators();
            var code = Array.FindIndex(operators, line => line.EndsWith(" cm", StringComparison.Ordinal));

            // All its modules dark: one rectangle.
            var scale = Numbers(operators[code]);
            (scale[0] * modules / Millimeter).Should().BeApproximately(46, 0.001);
            (scale[3] * modules / Millimeter).Should().BeApproximately(46, 0.001);
            (scale[4] / Millimeter).Should().BeApproximately(67, 0.001);
            (scale[5] / Millimeter).Should().BeApproximately(42, 0.001);
            operators[code + 2].Should().Be($"0 0 {modules} {modules} re");

            operators[(code + 5)..(code + 16)].Where(line => !line.EndsWith(" re", StringComparison.Ordinal)).Should().Equal("q", "1 g", "f", "0 g", "f", "1 g", "f");
            var squares = operators[(code + 5)..(code + 16)].Where(line => line.EndsWith(" re", StringComparison.Ordinal)).Select(Rectangle).ToArray();
            squares[0].Should().Be((86.5, 61.5, 7, 7));
            squares[1].Should().Be((87, 62, 6, 6));
            squares[2].Should().Be((88.06, 64.42, 3.89, 1.17));
            squares[3].Should().Be((89.42, 63.06, 1.17, 3.89));
        }

        static (double X, double Y, double Width, double Height) Rectangle(string line)
        {
            var numbers = Numbers(line).Select(number => Math.Round(number / Millimeter, 2)).ToArray();
            return (numbers[0], numbers[1], numbers[2], numbers[3]);
        }
    }

    [Fact]
    public void What_is_left_blank_has_the_corners_of_a_box_of_the_size_asked()
    {
        var operators = Draw(Blank, layout: SwissQrBillLayout.CreateBuilder().OnPerforatedPaper().Build()).Operators();

        // Each path is stroked by itself: its bounds and half its line are the box.
        var boxes = Paths(operators).Select(points => (
            Left: points.Min(point => point.X) - 0.375, Bottom: points.Min(point => point.Y) - 0.375,
            Right: points.Max(point => point.X) + 0.375, Top: points.Max(point => point.Y) + 0.375, points.Count)).ToArray();

        boxes.Select(box => box.Count).Should().Equal(12, 12, 12, 12);
        operators.Where(line => line.EndsWith(" w", StringComparison.Ordinal)).Should().Equal(Enumerable.Repeat("0.75 w", 4));
        boxes.Select(box => (Round(box.Left), Round(box.Right - box.Left), Round(box.Top - box.Bottom))).Should().Equal((5, 52, 20), (27, 30, 10), (118, 65, 25), (78, 40, 15));
        Round(boxes[1].Top).Should().Be(37);

        // The one for who pays stands clear of the line over it and of the amount under it.
        (boxes[0].Bottom / Millimeter).Should().BeGreaterThan(37);
        (boxes[2].Bottom / Millimeter).Should().BeGreaterThan(15);
        (boxes[3].Bottom / Millimeter).Should().BeGreaterThan(15);
    }

    [Fact]
    public void Lines_with_scissors_part_the_slip_unless_the_paper_is_perforated()
    {
        var operators = Draw(Full).Operators();

        var line = Paths(operators).Should().ContainSingle().Which.Select(point => (Round(point.X), Round(point.Y)));
        line.Should().Equal((0, 105), (5, 105), (8, 105), (210, 105), (62, 105), (62, 100), (62, 97), (62, 0));
        operators.Count(text => text == "f*").Should().Be(4);

        Paths(Draw(Full, layout: SwissQrBillLayout.CreateBuilder().OnPerforatedPaper().Build()).Operators()).Should().BeEmpty();
    }

    [Fact]
    public void The_lines_of_a_slip_are_solid_and_square_whatever_line_the_page_left_set()
    {
        string[] line = ["0 G", "0 J", "0 j", "10 M", "[]0 d"];
        var canvas = new RecordedCanvas(Fonts);
        canvas.Content.SetDash([2, 6], 0).SetLineCap(PdfLineCap.Round).SetLineJoin(PdfLineJoin.Bevel).SetMiterLimit(1);
        SwissQrSlip.Draw(canvas, Blank, SwissQrLanguage.English, SwissQrBillLayout.Default, Code);

        // Each of the four boxes and the lines that part the slip are stroked once, each in a state of its own.
        var operators = canvas.Operators();
        var strokes = operators.Index().Where(entry => entry.Item == "S").Select(entry => entry.Index).ToArray();
        strokes.Should().HaveCount(5);

        foreach (var stroke in strokes)
        {
            var state = operators[Array.LastIndexOf(operators, "q", stroke)..stroke];
            state.Should().Contain(line).And.Contain(text => text == "0.75 w" || text == "0.5 w");
        }

        operators[^1].Should().Be("Q", "the page has its own line back");
    }

    [Fact]
    public void A_slip_moves_as_a_whole()
    {
        var still = Draw(Blank);
        var moved = Draw(Blank, layout: SwissQrBillLayout.CreateBuilder().At(100, 200).Build());

        moved.Texts.Should().Equal(still.Texts.Select(text => text with { X = 100 + text.X, Y = 200 + text.Y }), (one, other) =>
            one.Value == other.Value && Math.Abs(one.X - other.X) < 1e-9 && Math.Abs(one.Y - other.Y) < 1e-9);
        Paths(moved.Operators()).SelectMany(points => points).Should().Equal(
            Paths(still.Operators()).SelectMany(points => points).Select(point => (point.X + 100, point.Y + 200)),
            (one, other) => Math.Abs(one.X - other.Item1) < 0.001 && Math.Abs(one.Y - other.Item2) < 0.001);
    }

    [Fact]
    public void A_party_abroad_has_its_country_before_its_postal_code_and_one_without_street_no_line_for_it()
    {
        var bill = Full.ToBuilder()
            .PaidTo((Iban)"CH4431999123000889012", new("Max Muster & Söhne", "9490", "Vaduz", CountryCode.Liechtenstein))
            .OwedBy(new("Sarah Beispiel", "78462", "Konstanz", (CountryCode)"DE", buildingNumber: "1")).Build();

        Draw(bill).Texts.Where(text => text.Size == 10).Select(text => text.Value).Should()
            .ContainInConsecutiveOrder("CH44 3199 9123 0008 8901 2", "Max Muster & Söhne", "LI-9490 Vaduz").And
            .ContainInConsecutiveOrder("Sarah Beispiel", "1", "DE-78462 Konstanz");
    }

    [Fact]
    public void A_creditor_reference_and_euros_are_printed_as_they_are_read()
    {
        var bill = SwissQrBill.CreateBuilder().PaidTo((Iban)"CH5800791123000889012", Creditor).Reference((CreditorReference)"RF18539007547034").InEuros().Amount(0.1m).Build();

        Draw(bill).Texts.Select(text => text.Value).Should().Contain(["RF18 5390 0754 7034", "EUR", "0.10"]);
        Draw(bill.ToBuilder().Amount(999_999_999.99m).Build()).Texts.Select(text => text.Value).Should().Contain("999 999 999.99");
    }

    [Theory]
    [InlineData(20, 10, 8)]
    [InlineData(45, 9, 7)]
    [InlineData(70, 8, 6)]
    public void Longer_texts_are_printed_smaller_in_the_payment_part(int length, double value, double heading)
    {
        var party = new SwissQrParty(new('M', length), "8000", "Seldwyla", CountryCode.Switzerland, new('M', length));
        var texts = Draw(Full.ToBuilder().PaidTo((Iban)"CH4431999123000889012", party).OwedBy(party).Message(new('M', 80)).Build()).Texts;

        texts.Where(text => text.X > 117 * Millimeter).Select(text => text.Size).Distinct().Should().Equal(heading, value);
        texts.Where(text => text.X > 62 * Millimeter && text.Value == "Currency").Should().ContainSingle().Which.Size.Should().Be(heading);
    }

    [Fact]
    public void A_receipt_short_of_room_leaves_out_the_street_of_who_pays_then_that_of_who_is_paid()
    {
        var name = "VEREIN ZUR FÖRDERUNG DER MUSIKSCHULE UND DES ORCHESTERS VON SELDWYLA";

        Receipt(Full).Should().Contain(["Musterstrasse 123", "Musterstrasse 1"]);
        Receipt(Full.ToBuilder().PaidTo((Iban)"CH4431999123000889012", new(name, "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "123")).OwedBy(new(name, "8000", "Seldwyla", CountryCode.Switzerland, new('S', 40), "1")).Build())
            .Should().Contain("Musterstrasse 123").And.NotContain(text => text.StartsWith("SS", StringComparison.Ordinal));
        Receipt(Blank.ToBuilder().PaidTo((Iban)"CH4431999123000889012", new(name, "8000", "Seldwyla", CountryCode.Switzerland, new('M', 70), "123")).Reference((SwissQrReference)"210000000003139471430009017").Build())
            .Should().NotContain(text => text.StartsWith("MM", StringComparison.Ordinal));

        static IEnumerable<string> Receipt(SwissQrBill bill) => Draw(bill).Texts.Where(text => text.X < 62 * Millimeter).Select(text => text.Value);
    }

    [Fact]
    public void The_widest_texts_a_bill_takes_fit_and_none_is_lost()
    {
        var party = new SwissQrParty(new('W', 70), new('W', 16), new('W', 35), (CountryCode)"DE", new('W', 70), new('W', 16));
        var texts = Draw(Full.ToBuilder().PaidTo((Iban)"CH4431999123000889012", party).OwedBy(party).WithoutBillingInformation().Message(new('W', 140)).Build()).Texts;

        // Twice a name, a street, a number, a postal code and a town, and the message; the receipt has no street.
        Letters(118).Should().Be((2 * (70 + 70 + 16 + 16 + 35)) + 140);
        Letters(5).Should().Be(2 * (70 + 16 + 35));
        texts.Where(text => text.X > 117 * Millimeter).Should().OnlyContain(text => text.Y > 15 * Millimeter);
        texts.Where(text => text.X == 5 * Millimeter && text.Value.StartsWith('W')).Should().OnlyContain(text => text.Y > 37 * Millimeter);
        var fonts = SwissQrSlipFonts.Of(Fonts);
        texts.Where(text => text.X > 117 * Millimeter).Should().OnlyContain(text => fonts.Measure(text.Value, text.Size, text.Bold) <= 87 * Millimeter);

        int Letters(double left) => texts.Where(text => Round(text.X) == left).Sum(text => text.Value.Count(letter => letter == 'W'));
    }

    [Theory]
    [InlineData(1, 10, 8)]
    [InlineData(2.7, 9, 8)]
    [InlineData(3.5, 8, 7)]
    [InlineData(4.3, 8, 6)] // The blocks of the payment part stand less than a line apart, which its third size may.
    [InlineData(5, 7, 6)]
    public void Each_part_has_the_greatest_size_its_texts_leave_it(double wider, double payment, double receipt)
    {
        var canvas = new RecordedCanvas(Wide(wider));
        SwissQrSlip.Draw(canvas, Full, SwissQrLanguage.English, SwissQrBillLayout.Default, Code);

        canvas.Texts.Where(text => text.Value == "CHF").Select(text => text.Size).Should().Equal(receipt, payment);
    }

    /// <summary>The fonts, each text so many times as wide.</summary>
    private static IPdfFontRegistry Wide(double times)
    {
        var fonts = Substitute.For<IPdfFontRegistry>();
        fonts.Faces.Returns(Fonts.Faces);
        fonts.Measure(Arg.Any<string>(), Arg.Any<PdfTextStyle>()).Returns(call => times * Fonts.Measure(call.Arg<string>(), call.Arg<PdfTextStyle>()));
        return fonts;
    }

    [Fact]
    public void What_fits_at_no_size_is_refused_before_anything_is_drawn()
    {
        // No text a bill takes is too long in the families permitted, which the test above has the widest letters of: a font only named as one of them is.
        var canvas = new RecordedCanvas(Wide(9));

        FluentActions.Invoking(() => SwissQrSlip.Draw(canvas, Full, SwissQrLanguage.English, SwissQrBillLayout.Default, Code))
            .Should().Throw<ArgumentException>().WithParameterName("bill").WithMessage("*do not fit*");
        canvas.Texts.Should().BeEmpty();
        canvas.Operators().Should().BeEmpty();
    }

    [Fact]
    public void An_alternative_scheme_longer_than_its_line_ends_in_an_ellipsis()
    {
        var texts = Draw(Full.ToBuilder().WithoutAlternativeSchemes().AlternativeScheme("eBill/B/" + new string('m', 92)).AlternativeScheme(new('W', 100)).Build()).Texts;
        var schemes = texts.Where(text => text.Size == 7).ToArray();

        // The second has no separator, and so no name.
        schemes.Select(text => (text.Bold, text.Value[..3], text.Value[^1])).Should().Equal((true, "eBi", 'l'), (false, "/B/", '…'), (false, "WWW", '…'));
        var end = schemes[1].X + SwissQrSlipFonts.Of(Fonts).Measure(schemes[1].Value, 7);
        (end / Millimeter).Should().BeInRange(202, 205);
        (schemes[0].Y - schemes[2].Y).Should().BeApproximately(8, 1e-9);
    }

    [Fact]
    public void A_text_is_broken_after_a_word_and_within_one_that_is_wider_than_a_line()
    {
        var fonts = SwissQrSlipFonts.Of(Fonts);
        var width = fonts.Measure("aaaa bbbb", 10);

        fonts.Break("aaaa bbbb cccc", 10, width).Should().Equal("aaaa bbbb", "cccc");
        fonts.Break("aaaa bbbbb", 10, width).Should().Equal("aaaa", "bbbbb");
        fonts.Break("aaaabbbbccccdddd", 10, width).Should().OnlyContain(line => line.Length > 0 && fonts.Measure(line, 10) <= width).And.HaveCount(2);
        fonts.Break("ab", 10, 0.1).Should().Equal("a", "b");
        fonts.Break("a", 10, 0.1).Should().Equal("a");

        // Padded, as a system with fields of a fixed width gives them.
        fonts.Break("  aaaa bbbb      ", 10, width).Should().Equal("aaaa bbbb");
        fonts.Break("aaaa      bbbbb", 10, width).Should().Equal("aaaa", "bbbbb");
        SwissQrSlipTexts.Party(new("Max".PadRight(70), "8000 ", "Seldwyla", CountryCode.Switzerland, "Musterstrasse".PadRight(70), "123"), withStreet: true)
            .Should().Equal("Max".PadRight(70), "Musterstrasse 123", "8000 Seldwyla");
    }

    [Fact]
    public void The_first_permitted_family_with_both_faces_writes_the_slip()
    {
        Family(builder => builder.AddLiberationFonts()).Should().Be("Liberation Sans");
        Family(builder => Add(Add(builder, "Arial", "LiberationSans-Regular"), "Arial", "LiberationSans-Bold").AddLiberationFonts()).Should().Be("Arial");
        Family(builder => Add(builder, "Arial", "LiberationSans-Regular").AddLiberationFonts()).Should().Be("Liberation Sans");
        Family(builder => Add(builder, "Arial", "LiberationSans-Bold").AddLiberationFonts()).Should().Be("Liberation Sans");
        Family(builder => Add(Add(builder, "Comic", "LiberationSans-Regular"), "Comic", "LiberationSans-Bold").AddLiberationFonts()).Should().Be("Liberation Sans");

        static string Family(Action<PdfFontRegistryOptionsBuilder> register)
        {
            var canvas = new RecordedCanvas(Registry(register));
            SwissQrSlip.Draw(canvas, Full, SwissQrLanguage.English, SwissQrBillLayout.Default, Code);
            return canvas.Texts.Select(text => text.Family.Value).Distinct().Should().ContainSingle().Which;
        }
    }

    [Fact]
    public void Without_a_bold_face_the_slip_is_refused_and_the_package_that_has_one_named()
    {
        foreach (var fonts in new[] { new PdfFontRegistry(), Registry(builder => Add(Add(builder, "Arial", "LiberationSans-Regular"), "Arial", "LiberationSans-BoldItalic")) })
        {
            var canvas = new RecordedCanvas(fonts);
            FluentActions.Invoking(() => SwissQrSlip.Draw(canvas, Full, SwissQrLanguage.English, SwissQrBillLayout.Default, Code))
                .Should().Throw<InvalidOperationException>().WithMessage("*AdCodicem.Pdf.Fonts*");
            canvas.Operators().Should().BeEmpty();
        }
    }

    [Fact]
    public void A_language_that_is_none_is_refused() =>
        FluentActions.Invoking(() => Draw(Full, (SwissQrLanguage)5)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("language");

    [Theory]
    [InlineData("de-CH")]
    [InlineData("fr-FR")]
    [InlineData("ar-SA")]
    public void The_slip_is_the_same_under_any_culture(string culture)
    {
        var expected = Draw(Full);
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

        try
        {
            var drawn = Draw(Full);
            drawn.Texts.Should().Equal(expected.Texts);
            drawn.Operators().Should().Equal(expected.Operators());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_slip_saved_twice_is_the_same_bytes_under_any_culture()
    {
        var before = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var expected = Saved();
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Saved().AsSpan().SequenceEqual(expected).Should().BeTrue();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        static byte[] Saved()
        {
            using var output = new MemoryStream();

            using (var document = new PdfGenerator(fonts: Fonts).Begin(output))
            {
                document.AddPage(PdfPageSize.A4).DrawSwissQrBill(Full, SwissQrLanguage.French);
                document.Finish();
            }

            return output.ToArray();
        }
    }

    private static RecordedCanvas Draw(SwissQrBill bill, SwissQrLanguage language = SwissQrLanguage.English, SwissQrBillLayout? layout = null)
    {
        var canvas = new RecordedCanvas(Fonts);
        SwissQrSlip.Draw(canvas, bill, language, layout ?? SwissQrBillLayout.Default, Code);
        return canvas;
    }

    private static PdfFontRegistry Registry(Action<PdfFontRegistryOptionsBuilder> register)
    {
        var builder = PdfFontRegistryOptions.CreateBuilder();
        register(builder);
        return new(builder.Build());
    }

    private static PdfFontRegistryOptionsBuilder Add(PdfFontRegistryOptionsBuilder builder, string family, string face) =>
        builder.AddFont(LiberationFace.All.Single(candidate => candidate.FileName == face + ".ttf").Read(), font => font.KnownAs((PdfFontFamily)family));

    private static string Shown(RecordedCanvas.Text text) => string.Create(CultureInfo.InvariantCulture, $"{text.Size}{(text.Bold ? "b" : "")} {text.Value}");

    private static double Round(double points) => Math.Round(points / Millimeter, 2);

    private static double[] Numbers(string line) => [.. line.Split(' ')[..^1].Select(number => double.Parse(number, CultureInfo.InvariantCulture))];

    /// <summary>Gives the points of each path that is stroked.</summary>
    private static List<List<(double X, double Y)>> Paths(string[] operators)
    {
        List<List<(double, double)>> paths = [];
        List<(double, double)> path = [];

        foreach (var line in operators)
        {
            switch (line[(line.LastIndexOf(' ') + 1)..])
            {
                case "m" or "l":
                    path.Add((Numbers(line)[0], Numbers(line)[1]));
                    break;
                case "S":
                    paths.Add(path);
                    path = [];
                    break;
                case "f" or "f*":
                    path = [];
                    break;
            }
        }

        return paths;
    }
}
