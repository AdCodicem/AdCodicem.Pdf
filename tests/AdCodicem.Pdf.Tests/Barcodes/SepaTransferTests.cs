using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>What a SEPA transfer accepts, refuses and writes, by EPC069-12, version 3.1, effective on 19 March 2024, sections 2.1 to 2.3, whose rules are those of version 3.0.</summary>
public class SepaTransferTests
{
    private static readonly Iban German = (Iban)"DE71110220330123456789";
    private static readonly Iban Swiss = (Iban)"CH5604835012345678009";

    private static SepaTransferBuilder Start => SepaTransfer.CreateBuilder().To("Franz Mustermänn", German);

    [Fact]
    public void The_first_example_of_the_guidelines_is_written_as_they_write_it_but_for_its_version()
    {
        var transfer = Start.ThroughBank((Bic)"BHBLDEHHXXX").Amount(12.3m).For((PaymentPurpose)"GDDS").Reference((CreditorReference)"RF18539007547034").Build();

        // The guidelines count 95 characters and 96 bytes for it, line feeds included.
        Payload(transfer).Should().Be("BCD\n002\n1\nSCT\nBHBLDEHHXXX\nFranz Mustermänn\nDE71110220330123456789\nEUR12.3\nGDDS\nRF18539007547034").And.HaveLength(95);
        transfer.ToPayload().Should().HaveCount(96);
    }

    [Fact]
    public void The_second_example_of_the_guidelines_is_written_as_they_write_it_but_for_its_encoding()
    {
        var transfer = SepaTransfer.CreateBuilder().To("François D'Alsace S.A.", (Iban)"FR14 2004 1010 0505 0001 3M02 606").Amount(12.30m).Message("Client:Marie Louise La Lune").Build();

        Payload(transfer).Should().Be("BCD\n002\n1\nSCT\n\nFrançois D'Alsace S.A.\nFR1420041010050500013M02606\nEUR12.3\n\n\nClient:Marie Louise La Lune").And.HaveLength(103);
    }

    [Fact]
    public void A_line_after_the_last_field_filled_in_is_left_out_and_one_before_it_is_kept()
    {
        Payload(Start.Build()).Should().EndWith("\nDE71110220330123456789");
        Payload(Start.Amount(1).Build()).Should().EndWith("\nEUR1");
        Payload(Start.For((PaymentPurpose)"GDDS").Build()).Should().EndWith("\nDE71110220330123456789\n\nGDDS");
        Payload(Start.Note("Merci").Build()).Should().EndWith("\nDE71110220330123456789\n\n\n\n\nMerci");
        Payload(Start.Message("Facture 118").Note("Merci").Build()).Should().EndWith("\nDE71110220330123456789\n\n\n\nFacture 118\nMerci");
    }

    [Theory]
    [InlineData("0.01", "EUR0.01")]
    [InlineData("0.10", "EUR0.1")]
    [InlineData("100", "EUR100")]
    [InlineData("1234.5600", "EUR1234.56")]
    [InlineData("999999999.99", "EUR999999999.99")]
    public void An_amount_is_written_the_same_in_every_culture(string amount, string written)
    {
        var euros = decimal.Parse(amount, CultureInfo.InvariantCulture);
        var before = CultureInfo.CurrentCulture;

        try
        {
            foreach (var culture in (string[])["", "fr-FR", "de-CH", "ar-SA"])
            {
                CultureInfo.CurrentCulture = new(culture);
                Payload(Start.Amount(euros).Build()).Should().EndWith($"\n{written}");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.009")]
    [InlineData("-1")]
    [InlineData("1.001")]
    [InlineData("1000000000")]
    [InlineData("999999999.991")]
    public void An_amount_out_of_bounds_or_with_a_part_of_a_cent_is_refused(string amount) =>
        FluentActions.Invoking(() => Start.Amount(decimal.Parse(amount, CultureInfo.InvariantCulture)))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("euros").WithMessage("*from 0.01 to 999,999,999.99 euros*");

    [Fact]
    public void A_text_has_as_many_characters_as_its_field_and_no_more()
    {
        foreach (var (maximum, name, give) in Texts())
        {
            FluentActions.Invoking(() => give(new('a', maximum)).Build()).Should().NotThrow();

            // One character is one whatever UTF-16 writes it with.
            foreach (var character in (string[])["a", "é", "\U0001F600"])
            {
                FluentActions.Invoking(() => give(Repeat(character, maximum))).Should().NotThrow();
                FluentActions.Invoking(() => give(Repeat(character, maximum + 1))).Should().Throw<ArgumentException>().WithParameterName(name).WithMessage($"* has {maximum} characters at most.*");
            }

            FluentActions.Invoking(() => give(new('a', 1_000_000))).Should().Throw<ArgumentException>().WithParameterName(name);
        }
    }

    [Fact]
    public void A_text_that_is_blank_or_would_break_the_lines_of_the_code_is_refused()
    {
        foreach (var (_, name, give) in Texts())
        {
            FluentActions.Invoking(() => give(null!)).Should().Throw<ArgumentNullException>().WithParameterName(name);

            foreach (var text in (string[])["", " ", "\n", "a\nb", "a\rb", "a\0", "\ta", "a\u0085b", "a\u2028b", "a\u2029b"])
            {
                FluentActions.Invoking(() => give(text)).Should().Throw<ArgumentException>().WithParameterName(name);
            }

            foreach (var text in (string[])["\ud83d", "a\ud83d", "\ude00a", "\ude00\ud83d", "\ud83da"])
            {
                FluentActions.Invoking(() => give(text)).Should().Throw<ArgumentException>().WithParameterName(name).WithMessage("*lone surrogate*");
            }
        }
    }

    [Fact]
    public void A_text_far_too_long_is_refused_for_its_length_before_it_is_read()
    {
        foreach (var (_, name, give) in Texts())
        {
            FluentActions.Invoking(() => give(new('\uD800', 300))).Should().Throw<ArgumentException>().WithParameterName(name).WithMessage("*characters at most*");
        }
    }

    [Fact]
    public void A_transfer_holds_331_bytes_and_no_more()
    {
        // 59 bytes but for the message: 132 letters of two bytes and 8 of one fill the rest.
        FluentActions.Invoking(() => Start.Message(Message(132)).Build()).Should().NotThrow().Which.ToPayload().Should().HaveCount(331);
        FluentActions.Invoking(() => Start.Message(Message(133)).Build()).Should().Throw<InvalidOperationException>().WithMessage("*takes 332 bytes, and it holds 331 at most*");

        static string Message(int wide) => Repeat("é", wide) + new string('a', 140 - wide);
    }

    [Fact]
    public void The_code_of_a_transfer_is_one_of_bytes_at_the_medium_level_and_of_version_13_at_most()
    {
        var full = Start.Message(Repeat("é", 132) + new string('a', 8)).Build();

        foreach (var (transfer, version) in new[] { (Start.Amount(12.3m).Build(), 5), (full, 13) })
        {
            var code = transfer.ToQrCode();
            var read = QrCodeReader.Read(code.Modules);

            (code.Correction, (int)code.Version).Should().Be((QrCodeCorrection.Medium, version));
            read.Content.Should().Equal(transfer.ToPayload());
            (read.Level, read.DeclaresUtf8).Should().Be((1, false));
            read.Segments.Should().Equal((2, transfer.ToPayload().Length));
        }
    }

    [Fact]
    public void A_transfer_that_does_not_say_who_is_paid_is_refused() =>
        FluentActions.Invoking(() => SepaTransfer.CreateBuilder().Amount(1).Build()).Should().Throw<InvalidOperationException>().WithMessage("*call To.");

    [Fact]
    public void An_account_outside_the_european_economic_area_asks_for_its_bank()
    {
        var builder = SepaTransfer.CreateBuilder().To("Robert Schneider AG", Swiss);

        FluentActions.Invoking(builder.Build).Should().Throw<InvalidOperationException>().WithMessage("*(CH)*call ThroughBank.");
        Payload(builder.ThroughBank((Bic)"POFICHBE").Build()).Should().StartWith("BCD\n002\n1\nSCT\nPOFICHBE\n");
        FluentActions.Invoking(() => builder.WithoutBank().Build()).Should().Throw<InvalidOperationException>();
        SepaTransfer.CreateBuilder().To("A", (Iban)"LI7408806123456789012").Build().Bic.Should().BeNull();
    }

    [Fact]
    public void A_reference_and_a_message_replace_each_other()
    {
        var reference = (CreditorReference)"RF18539007547034";

        Start.Message("Facture 118").Reference(reference).Build().Remittance.Should().BeOfType<SepaReferenceRemittance>().Which.Reference.Should().Be(reference);
        Start.Reference(reference).Message("Facture 118").Build().Remittance.Should().BeOfType<SepaTextRemittance>().Which.Text.Should().Be("Facture 118");
        Start.Reference(reference).WithoutRemittance().Build().Remittance.Should().BeNull();
    }

    [Fact]
    public void What_a_builder_was_given_is_undone_by_a_verb_and_kept_by_a_transfer_already_built()
    {
        var builder = Start.ThroughBank((Bic)"BHBLDEHH").Amount(5).For((PaymentPurpose)"GDDS").Message("Facture 118").Note("Merci");
        var full = builder.Build();

        full.Should().Be(full.ToBuilder().Build());
        full.ToBuilder().To("Franz Mustermänn", German).Build().Should().Be(full).And.NotBe(full.ToBuilder().Amount(6).Build());
        (full.Name, full.Iban, full.Bic, full.Amount, full.Purpose, full.Note).Should().Be(("Franz Mustermänn", German, (Bic)"BHBLDEHH", 5m, (PaymentPurpose)"GDDS", "Merci"));

        builder.WithoutBank().LeaveAmountBlank().WithoutPurpose().WithoutRemittance().WithoutNote().Build().Should().Be(Start.Build());
        full.Amount.Should().Be(5);
    }

    [Fact]
    public void The_default_of_a_value_object_is_no_value()
    {
#pragma warning disable VO0010 // What a caller reaches through an array or a field never set, and the builder refuses.
        FluentActions.Invoking(() => Start.To("A", default)).Should().Throw<ArgumentException>().WithParameterName("iban");
        FluentActions.Invoking(() => Start.ThroughBank(default)).Should().Throw<ArgumentException>().WithParameterName("bic");
        FluentActions.Invoking(() => Start.Reference(default)).Should().Throw<ArgumentException>().WithParameterName("reference");
        FluentActions.Invoking(() => Start.For(default)).Should().Throw<ArgumentException>().WithParameterName("purpose");
#pragma warning restore VO0010
    }

    private static (int Maximum, string Name, Func<string, SepaTransferBuilder> Give)[] Texts() =>
    [
        (70, "name", text => Start.To(text, German)),
        (140, "text", text => Start.Message(text)),
        (70, "text", text => Start.Note(text)),
    ];

    private static string Payload(SepaTransfer transfer) => Encoding.UTF8.GetString(transfer.ToPayload());

    private static string Repeat(string text, int count) => new StringBuilder().Insert(0, text, count).ToString();
}
