using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>qrbill</c> in-process (M10, slice 11): the bill it reads, the faults it lists, the pages it draws, and what it refuses.</summary>
public class ToolQrBillTests
{
    private const double Millimeter = 72 / 25.4;
    private const string Party = "\"name\": \"Max\", \"postalCode\": \"8000\", \"town\": \"Seldwyla\", \"country\": \"CH\"";
    private const string PdfA = "vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf";
    private const string Signed = "documents/signed/pyhanko-contract-fr-signed.pdf";

    /// <summary>The names, the address, the account and the reference of the guidelines' own example, with every member the schema names.</summary>
    private const string Full = """
        {
          "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-qrbill-bill-1.json",
          "account": "CH44 3199 9123 0008 8901 2",
          "creditor": { "name": "Max Muster & Söhne", "street": "Musterstrasse", "buildingNumber": "123", "postalCode": "8000", "town": "Seldwyla", "country": "CH" },
          "amount": 1949.75,
          "currency": "CHF",
          "debtor": { "name": "Simon Muster", "street": "Musterstrasse", "buildingNumber": "1", "postalCode": "8000", "town": "Seldwyla", "country": "CH" },
          "reference": "21 00000 00003 13947 14300 09017",
          "message": "Order of 15 June 2020",
          "billingInformation": "//S1/10/10201409/11/200701",
          "alternativeSchemes": ["eBill/B/41010560425610173", "Other/1"]
        }
        """;

    private static readonly PdfFontRegistry Fonts = new(options => options.AddLiberationFonts());

    /// <summary>Gets a bill without a fault, as the file holds it.</summary>
    internal static ReadOnlySpan<byte> Bill => """
        { "account": "CH5800791123000889012", "creditor": { "name": "Max Muster & Söhne", "postalCode": "8000", "town": "Seldwyla", "country": "CH" }, "reference": "RF18 5390 0754 7034" }
        """u8;

    /// <summary>Gets the bill <see cref="Full"/> says, made with the library.</summary>
    private static SwissQrBill FullBill => SwissQrBill.CreateBuilder()
        .PaidTo((Iban)"CH4431999123000889012", new("Max Muster & Söhne", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "123"))
        .Amount(1949.75m)
        .OwedBy(new("Simon Muster", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "1"))
        .Reference((SwissQrReference)"210000000003139471430009017")
        .Message("Order of 15 June 2020").BillingInformation("//S1/10/10201409/11/200701")
        .AlternativeScheme("eBill/B/41010560425610173").AlternativeScheme("Other/1").Build();

    /// <summary>Gets the bill <see cref="Bill"/> says, made with the library.</summary>
    private static SwissQrBill ShortBill => SwissQrBill.CreateBuilder()
        .PaidTo((Iban)"CH5800791123000889012", new("Max Muster & Söhne", "8000", "Seldwyla", CountryCode.Switzerland))
        .Reference((CreditorReference)"RF18539007547034").Build();

    [Fact]
    public void Every_member_the_schema_names_is_read()
    {
        using var directory = new TempDirectory();
        var bill = Write(directory, Full);

        CorpusToolTests.QrBillFileSchema.Value.Evaluate(JsonElement.Parse(Full)).IsValid.Should().BeTrue();
        QrBillFile.Read(bill).Value.Should().BeOfType<SwissQrBill>().Which.Payload.Should().Be(FullBill.Payload);
        var run = ToolRun.Of("qrbill", bill, "--check");
        run.Should().Be(new ToolRun(ToolExitCode.Success, $"{bill}: no fault.\n", string.Empty));
    }

    [Theory]
    [InlineData("de", SwissQrLanguage.German)]
    [InlineData("fr", SwissQrLanguage.French)]
    [InlineData("it", SwissQrLanguage.Italian)]
    [InlineData("rm", SwissQrLanguage.Romansh)]
    [InlineData("en", SwissQrLanguage.English)]
    public void A_slip_is_drawn_at_the_bottom_of_an_A4_page_in_the_language_asked(string name, SwissQrLanguage language)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("qrbill", Write(directory, Full), "--language", name, "-o", output);

        run.Should().Be(new ToolRun(ToolExitCode.Success, $"Drew the slip into {output}: {new FileInfo(output).Length} bytes.\n", string.Empty));
        File.ReadAllBytes(output).Should().Equal(Alone(FullBill, name, language, PdfPageSize.A4, SwissQrBillLayout.Default));
    }

    [Fact]
    public void A_slip_is_drawn_without_lines_where_asked_or_on_a_page_of_its_size()
    {
        using var directory = new TempDirectory();
        var bill = ToolRun.WriteFile(directory, [.. Bill], "bill.json");
        var output = Path.Combine(directory.Path, "out.pdf");
        var perforated = SwissQrBillLayout.CreateBuilder().OnPerforatedPaper().Build();
        var slip = new PdfPageSize(210 * Millimeter, 105 * Millimeter);

        Drawn().Should().Equal(Alone(ShortBill, "de", SwissQrLanguage.German, PdfPageSize.A4, SwissQrBillLayout.Default));
        Drawn("--page", "A4").Should().Equal(Alone(ShortBill, "de", SwissQrLanguage.German, PdfPageSize.A4, SwissQrBillLayout.Default));
        Drawn("--perforated").Should().Equal(Alone(ShortBill, "de", SwissQrLanguage.German, PdfPageSize.A4, perforated));
        Drawn("--page", "slip").Should().Equal(Alone(ShortBill, "de", SwissQrLanguage.German, slip, perforated));

        byte[] Drawn(params string[] options)
        {
            var run = ToolRun.Of(["qrbill", bill, "--language", "de", "-o", output, "--overwrite", .. options]);
            run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
            return File.ReadAllBytes(output);
        }
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite, "full rewrite")]
    [InlineData(PdfSaveMode.Incremental, "incremental update", "--incremental")]
    [InlineData(PdfSaveMode.FullRewrite, "full rewrite", "--perforated")]
    public void A_slip_is_added_to_a_document_on_a_page_of_its_own(PdfSaveMode mode, string said, params string[] options)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Corpus.Read(PdfA));
        var layout = options is ["--perforated"] ? SwissQrBillLayout.CreateBuilder().OnPerforatedPaper().Build() : SwissQrBillLayout.Default;
        var expected = Appended(PdfA, FullBill, SwissQrLanguage.French, layout, mode);

        // The document is its own output, which no option has to allow.
        var run = ToolRun.Of(["qrbill", Write(directory, Full), "--language", "fr", "--append-to", input, "-o", input, .. options]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be($"Drew the slip on a page put after the others, page 2, into {input}: {said}, {expected.Length} bytes.\n  stamp.drawing-not-tagged: 1\n");
        File.ReadAllBytes(input).Should().Equal(expected);
        using var document = new PdfReader().Open(input);
        document.Pages.Count.Should().Be(2);
        document.Pages[(PdfPageIndex)1].MediaBox.Should().Be(PageSizes.A4);
    }

    [Theory]
    [InlineData("a4")]
    [InlineData("slip")]
    public void A_slip_of_its_own_asks_to_be_printed_at_its_size(string page)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");

        ToolRun.Of("qrbill", Write(directory, Full), "--language", "de", "--page", page, "-o", output).ExitCode.Should().Be(ToolExitCode.Success);

        using var document = new PdfReader().Open(output);
        document.ViewerPreferences.Should().Be(new PdfViewerPreferences { PrintScaling = PdfPrintScaling.None });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_document_a_slip_is_added_to_keeps_what_it_asks_of_a_viewer(bool asks)
    {
        using var directory = new TempDirectory();
        var given = asks ? PdfViewerPreferences.CreateBuilder().PrintScaled().ShowDocumentTitle().Build() : PdfViewerPreferences.None;
        using var received = new MemoryStream();
        using (var document = new PdfGenerator(new PdfGenerationOptions { ViewerPreferences = given }).Begin(received))
        {
            document.AddPage(PdfPageSize.A4);
            _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        }

        var input = ToolRun.WriteFile(directory, received.ToArray());

        ToolRun.Of("qrbill", Write(directory, Full), "--language", "de", "--append-to", input, "-o", input).ExitCode.Should().Be(ToolExitCode.Success);

        using var read = new PdfReader().Open(input);
        read.Pages.Count.Should().Be(2);
        read.ViewerPreferences.Should().Be(given);
    }

    [Fact]
    public void The_JSON_gives_the_slip_drawn_and_the_file_written()
    {
        using var directory = new TempDirectory();
        var bill = Write(directory, Full);
        var output = Path.Combine(directory.Path, "out.pdf");

        using var alone = Json(ToolExitCode.Success, "qrbill", bill, "--language", "de", "-o", output, "--json");
        using var after = Json(ToolExitCode.Success, "qrbill", bill, "--language", "de", "--append-to", Corpus.PathOf(PdfA), "-o", output, "--overwrite", "--incremental", "--json");

        Members(alone).Should().Equal("$schema", "faults", "page", "bytesWritten", "report");
        alone.RootElement.GetProperty("page").GetInt32().Should().Be(1);
        Members(after).Should().Equal("$schema", "faults", "page", "mode", "version", "bytesWritten", "report", "diagnostics");
        after.RootElement.GetProperty("page").GetInt32().Should().Be(2);
        after.RootElement.GetProperty("mode").GetString().Should().Be("incremental");
        after.RootElement.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length);
        after.RootElement.GetProperty("report")[0].GetProperty("code").GetString().Should().Be("stamp.drawing-not-tagged");
    }

    [Fact]
    public void Every_fault_is_listed_in_the_order_of_the_bill_and_nothing_is_drawn()
    {
        using var directory = new TempDirectory();
        var bill = Write(directory, """
            { "message": "a\nb", "reference": "21 00000 00003 13947 14300 09018", "currency": "GBP", "amount": 0.001, "debtor": { "name": "Simon", "postalCode": "8000", "town": "Seldwyla", "country": "Suisse" },
              "creditor": { "name": "Max", "postalCode": "8000", "country": "CH" }, "account": "CH44 3199 9123 0008 8901 3" }
            """);
        var output = ToolRun.WriteFile(directory, [1, 2, 3], "out.pdf");

        var check = ToolRun.Of("qrbill", bill, "--check");
        var draw = ToolRun.Of("qrbill", bill, "--language", "de", "-o", output, "--overwrite");
        using var json = Json(ToolExitCode.Findings, "qrbill", bill, "--check", "--json");
        using var drawn = Json(ToolExitCode.Findings, "qrbill", bill, "--language", "de", "-o", output, "--overwrite", "--json");

        string[] members = ["account", "creditor.town", "amount", "currency", "debtor.country", "reference", "message"];
        var lines = check.Output.Split('\n');
        lines.Should().HaveCount(members.Length + 2);
        lines.Zip(members).Should().OnlyContain(pair => pair.First.StartsWith(pair.Second + ": ", StringComparison.Ordinal));
        lines[1].Should().Be("creditor.town: The town is blank. (4.2.2)");
        lines[^2].Should().Be($"{bill}: 7 faults.");
        check.Should().Be(new ToolRun(ToolExitCode.Findings, check.Output, string.Empty));
        draw.Should().Be(new ToolRun(ToolExitCode.Findings, string.Empty, check.Output));
        File.ReadAllBytes(output).Should().Equal(1, 2, 3);
        Members(json).Should().Equal("$schema", "faults");
        json.RootElement.GetProperty("faults").EnumerateArray()
            .Select(fault => $"{fault.GetProperty("member").GetString()}: {fault.GetProperty("message").GetString()} ({fault.GetProperty("section").GetString()})").Should().Equal(lines[..^2]);
        ToolRun.Compact(drawn.RootElement).Should().Be(ToolRun.Compact(json.RootElement));
    }

    [Theory]
    [InlineData("{}", "account,creditor.name,creditor.postalCode,creditor.town,creditor.country")]
    [InlineData($$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }, "debtor": {} }""", "debtor.name,debtor.postalCode,debtor.town,debtor.country")]
    // One fault alone, and no word of what stands for the account or the reference that cannot be read.
    [InlineData($$"""{ "account": "CH44", "creditor": { {{Party}} }, "reference": "21 00000 00003 13947 14300 09017" }""", "account")]
    [InlineData($$"""{ "account": "CH44", "creditor": { {{Party}} }, "reference": "RF18539007547034" }""", "account")]
    [InlineData($$"""{ "account": "CH44", "creditor": { {{Party}} } }""", "account")]
    [InlineData($$"""{ "account": "CH4431999123000889012", "creditor": { {{Party}} }, "reference": "21 00000 00003 13947 14300 09018" }""", "reference")]
    [InlineData($$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }, "reference": " RF19539007547034" }""", "reference")]
    [InlineData($$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }, "reference": "" }""", "reference")]
    [InlineData($$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }, "reference": "?" }""", "reference,reference")]
    // What is said of the currency and the reference with the account is left out where the account cannot be read; what is wrong in them is not.
    [InlineData($$"""{ "account": "CH58 0079 1123 0008 8901 3", "currency": "EUR", "creditor": { {{Party}} }, "reference": "21 00000 00003 13947 14300 09017" }""", "account")]
    [InlineData($$"""{ "account": "CH44", "currency": "GBP", "creditor": { {{Party}} }, "reference": "RF19" }""", "account,currency,reference")]
    // Wrong in itself, and of the wrong kind for the account.
    [InlineData($$"""{ "account": "CH4431999123000889012", "creditor": { {{Party}} }, "reference": "RF19539007547034" }""", "reference,reference")]
    [InlineData($$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }, "reference": "21 00000 00003 13947 14300 09018" }""", "reference,reference")]
    // Each readable, and not together.
    [InlineData($$"""{ "account": "CH4431999123000889012", "creditor": { {{Party}} }, "reference": "RF18539007547034" }""", "reference")]
    [InlineData($$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }, "currency": "" }""", "currency")]
    [InlineData($$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }, "alternativeSchemes": ["a", "b", "c"] }""", "alternativeSchemes")]
    public void Each_fault_names_the_member_it_is_about(string text, string members)
    {
        using var directory = new TempDirectory();
        var bill = Write(directory, text);

        var run = ToolRun.Of("qrbill", bill, "--check");

        run.ExitCode.Should().Be(ToolExitCode.Findings, run.Error);
        var lines = run.Output.Split('\n');
        lines[..^2].Select(line => line[..line.IndexOf(':', StringComparison.Ordinal)]).Should().Equal(members.Split(','));
        lines[^2].Should().Be($"{bill}: {(lines.Length == 3 ? "1 fault" : $"{lines.Length - 2} faults")}.");
    }

    [Theory]
    [InlineData("CH4431999123000889012", "RF19539007547034", "RF18539007547034")]
    [InlineData("CH5800791123000889012", "210000000003139471430009018", "210000000003139471430009017")]
    public void A_reference_that_is_wrong_twice_has_the_fault_it_keeps_once_its_digits_are_right(string account, string wrong, string right)
    {
        using var directory = new TempDirectory();

        Faults(wrong).Skip(1).Should().Equal(Faults(right));

        string[] Faults(string reference) => ToolRun.Of("qrbill", Write(directory, $$"""{ "account": "{{account}}", "creditor": { {{Party}} }, "reference": "{{reference}}" }"""), "--check").Output.Split('\n')[..^2];
    }

    [Fact]
    public void A_bill_longer_than_its_code_holds_is_a_fault_of_the_whole()
    {
        using var directory = new TempDirectory();
        var (name, line) = (new string('é', 70), new string('é', 100));
        var party = $$"""{ "name": "{{name}}", "street": "{{name}}", "buildingNumber": "{{new string('é', 16)}}", "postalCode": "8000", "town": "{{new string('é', 35)}}", "country": "CH" }""";
        var bill = Write(directory, $$"""{ "account": "CH5800791123000889012", "creditor": {{party}}, "debtor": {{party}}, "message": "{{line}}", "alternativeSchemes": ["{{line}}", "{{line}}"] }""");

        ToolRun.Of("qrbill", bill, "--check").Output.Should().StartWith("the bill: The bill takes ").And.EndWith($"(6.2)\n{bill}: 1 fault.\n");
    }

    [Fact]
    public void Every_field_of_a_bill_has_a_member()
    {
        Enum.GetValues<SwissQrBillField>().Select(QrBillFile.MemberOf).Should().OnlyHaveUniqueItems().And.NotContain(string.Empty);
        FluentActions.Invoking(() => QrBillFile.MemberOf((SwissQrBillField)99)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("[]", "the bill is not an object.")]
    [InlineData("""{ "$schema": "https://example.org/bill.json" }""", "$schema names another schema than ")]
    [InlineData("""{ "iban": "CH44" }""", "the bill has a member 'iban' that ")]
    [InlineData("""{ "account": null }""", "account is not a string.")]
    [InlineData("""{ "account": 44 }""", "account is not a string.")]
    [InlineData("""{ "creditor": "Max" }""", "creditor is not an object.")]
    [InlineData("""{ "creditor": { "zip": "8000" } }""", "creditor has a member 'zip' that ")]
    [InlineData("""{ "debtor": { "postalCode": 8000 } }""", "debtor.postalCode is not a string.")]
    [InlineData("""{ "debtor": { "street": { "a": 1 } } }""", "debtor.street is not a string.")]
    [InlineData("""{ "amount": "10" }""", "amount is not a number of 28 characters at most, without an exponent.")]
    [InlineData("""{ "message": [] }""", "message is not a string.")]
    [InlineData("""{ "alternativeSchemes": "a" }""", "alternativeSchemes is not an array.")]
    [InlineData("""{ "alternativeSchemes": [] }""", "alternativeSchemes ")]
    [InlineData("""{ "alternativeSchemes": [1] }""", "alternativeSchemes[0] is not a string.")]
    public void A_file_that_does_not_follow_its_schema_is_refused_naming_the_member_at_fault(string text, string problem)
    {
        Refused(text, problem);
        CorpusToolTests.QrBillFileSchema.Value.Evaluate(JsonElement.Parse(text)).IsValid.Should().BeFalse("the schema refuses what the tool refuses, where it can tell");
    }

    [Theory]
    [InlineData("""{ "amount": 1, "amount": 2 }""", "the bill is not JSON: ")]
    [InlineData("""{ "account": "CH44" """, "the bill is not JSON: ")]
    [InlineData("""{ "creditor": { "name": { "a": { "a": { "a": { "a": { "a": { "a": { "a": 1 } } } } } } } } }""", "the bill is not JSON: ")]
    [InlineData("""{ "message": "\ud800" }""", "the bill holds a string that is no text: ")]
    [InlineData("""{ "amount": 1.000000000000000000000000001 }""", "amount is not a number of 28 characters at most, without an exponent.")]
    [InlineData("""{ "amount": 1e400 }""", "amount is not a number of 28 characters at most, without an exponent.")]
    [InlineData("""{ "amount": 1E2 }""", "amount is not a number of 28 characters at most, without an exponent.")]
    // Which a rounding would make 0.00.
    [InlineData("""{ "amount": 1e-30, "message": "DO NOT USE FOR PAYMENT" }""", "amount is not a number of 28 characters at most, without an exponent.")]
    public void A_file_no_schema_can_judge_is_refused(string text, string problem) => Refused(text, problem);

    [Theory]
    [InlineData("", SwissQrCurrency.Francs)]
    [InlineData(", \"currency\": \"CHF\"", SwissQrCurrency.Francs)]
    [InlineData(", \"currency\": \"EUR\"", SwissQrCurrency.Euros)]
    public void A_bill_is_in_francs_unless_it_says_otherwise(string member, SwissQrCurrency currency)
    {
        using var directory = new TempDirectory();
        var bill = Write(directory, $$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }{{member}} }""");

        QrBillFile.Read(bill).Value.Should().BeOfType<SwissQrBill>().Which.Currency.Should().Be(currency);
    }

    [Fact]
    public void An_amount_is_read_as_it_is_written()
    {
        using var directory = new TempDirectory();

        // As many characters as an amount may have, and one that is no whole number of hundredths, which a binary number would make of it.
        AmountOf("1949.75000000000000000000000").Should().Be(1949.75m);
        AmountOf("0.29").Should().Be(0.29m);
        AmountOf("999999999.99").Should().Be(999_999_999.99m);

        decimal? AmountOf(string amount) => QrBillFile.Read(Write(directory, $$"""{ "account": "CH5800791123000889012", "creditor": { {{Party}} }, "amount": {{amount}} }"""))
            .Value.Should().BeOfType<SwissQrBill>().Which.Amount;
    }

    [Fact]
    public void A_file_longer_than_its_bound_or_missing_is_not_read()
    {
        using var directory = new TempDirectory();
        var bill = Write(directory, new string(' ', PlanFile.MaxLength + 1));
        var missing = Path.Combine(directory.Path, "none.json");

        ToolRun.Of("qrbill", bill, "--check").ExitCode.Should().Be(ToolExitCode.Unreadable);
        var run = ToolRun.Of("qrbill", missing, "--check");
        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {missing}: ");
    }

    [Theory]
    [InlineData("Option '--output' does not go with --check", "--check", "-o", "out.pdf")]
    [InlineData("Option '--language' does not go with --check", "--check", "--language", "de")]
    [InlineData("Option '--perforated' does not go with --check", "--check", "--perforated")]
    [InlineData("Option '--no-limits' does not go with --check", "--check", "--no-limits")]
    [InlineData("Missing option: -o OUT.", "--language", "de")]
    [InlineData("Missing option: --language LANGUAGE.", "-o", "out.pdf")]
    [InlineData("Invalid language 'DE' of --language: de, fr, it, rm or en.", "-o", "out.pdf", "--language", "DE")]
    [InlineData("Invalid page 'a5' of --page: a4 or slip.", "-o", "out.pdf", "--language", "de", "--page", "a5")]
    [InlineData("Option '--perforated' goes with an A4 page", "-o", "out.pdf", "--language", "de", "--page", "slip", "--perforated")]
    [InlineData("Option '--page' does not go with --append-to", "-o", "out.pdf", "--language", "de", "--page", "a4", "--append-to", "in.pdf")]
    [InlineData("Option '--incremental' goes with --append-to only.", "-o", "out.pdf", "--language", "de", "--incremental")]
    [InlineData("Option '--remove-broken-claims' goes with --append-to only.", "-o", "out.pdf", "--language", "de", "--remove-broken-claims")]
    [InlineData("Option '--allow-invalidating-signatures' goes with --append-to only.", "-o", "out.pdf", "--language", "de", "--allow-invalidating-signatures")]
    [InlineData("Option '--no-limits' goes with --append-to only.", "-o", "out.pdf", "--language", "de", "--no-limits")]
    public void Options_that_do_not_go_together_are_refused(string problem, params string[] options)
    {
        // Before the bill is read: there is none.
        var run = ToolRun.Of(["qrbill", "none.json", .. options]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain(problem);
    }

    [Fact]
    public void The_bill_is_never_replaced()
    {
        using var directory = new TempDirectory();
        var bill = Write(directory, Full);

        var run = ToolRun.Of("qrbill", bill, "--language", "de", "-o", Path.Combine(directory.Path, ".", "bill.json"), "--overwrite");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain("is the bill itself, which the document would replace.");
        File.ReadAllText(bill).Should().Be(Full);
    }

    [Fact]
    public void A_slip_that_breaks_a_claim_is_refused_until_the_claim_may_go()
    {
        // It claims PDF/A-1 and has no output intent, which the slip's black needs.
        const string Claims = "vendor/opf-format-corpus/imagemagick-false-pdfa1b-jpx.pdf";
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        string[] line = ["qrbill", Write(directory, Full), "--language", "de", "--append-to", Corpus.PathOf(Claims), "-o", output];

        var refused = ToolRun.Of(line);
        File.Exists(output).Should().BeFalse();
        var removed = ToolRun.Of([.. line, "--remove-broken-claims"]);

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().StartWith("adpdf: refused: The document claims PDF/A-1").And.Contain("pass --remove-broken-claims.");
        removed.ExitCode.Should().Be(ToolExitCode.Success, removed.Error);
        removed.Output.Should().Contain("  stamp.conformance-claim-removed: 1\n");
    }

    [Fact]
    public void A_signature_the_slip_voids_is_kept_unless_told_otherwise()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        string[] line = ["qrbill", Write(directory, Full), "--language", "de", "--append-to", Corpus.PathOf(Signed), "-o", output];

        ToolRun.Of(line).ExitCode.Should().Be(ToolExitCode.Refused);
        File.Exists(output).Should().BeFalse();
        ToolRun.Of([.. line, "--allow-invalidating-signatures"]).ExitCode.Should().Be(ToolExitCode.Success);
        ToolRun.Of([.. line, "--overwrite", "--incremental"]).ExitCode.Should().Be(ToolExitCode.Success);
        File.ReadAllBytes(output).AsSpan().StartsWith(Corpus.Read(Signed)).Should().BeTrue();
    }

    [Fact]
    public void A_document_no_page_can_be_added_to_is_refused_with_what_repairs_it()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var bill = Write(directory, Full);
        // A page written inside its parent; no number left for the objects of a page.
        var inside = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>] >>")
            .BuildClassic(1), "inside.pdf");
        var full = ToolRun.WriteFile(directory, HighNumberFile.Of(2147483646, 2147483647), "full.pdf");

        foreach (var (input, remedy) in new[] { (inside, "Run adpdf repair first"), (full, "Save without --incremental") })
        {
            var run = ToolRun.Of("qrbill", bill, "--language", "de", "--append-to", input, "-o", output, "--incremental");

            run.ExitCode.Should().Be(ToolExitCode.Unreadable);
            run.Error.Should().StartWith($"adpdf: {input}: ").And.Contain(remedy);
            File.Exists(output).Should().BeFalse();
        }
    }

    [Theory]
    [InlineData("documents/damaged/reportlab-subscription-form-truncated-tail.pdf", "the document has no page; adpdf info says what is wrong with it.")]
    [InlineData("documents/secured/qpdf-invoice-aes256.pdf", "the document is encrypted, which this version cannot decrypt.")]
    public void A_document_that_has_no_page_or_is_encrypted_is_refused(string file, string problem)
    {
        using var directory = new TempDirectory();
        var input = Corpus.PathOf(file);

        var run = ToolRun.Of("qrbill", Write(directory, Full), "--language", "de", "--append-to", input, "-o", Path.Combine(directory.Path, "out.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {input}: {problem}\n");
    }

    private static void Refused(string text, string problem)
    {
        using var directory = new TempDirectory();
        var bill = Write(directory, text);
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("qrbill", bill, "--language", "de", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Output);
        run.Error.Should().StartWith($"adpdf: {bill}: {problem}");
        File.Exists(output).Should().BeFalse();
        ToolRun.Of("qrbill", bill, "--check").Error.Should().Be(run.Error);
    }

    private static string Write(TempDirectory directory, string text) => ToolRun.WriteFile(directory, Encoding.UTF8.GetBytes(text), "bill.json");

    private static IEnumerable<string> Members(JsonDocument json) => json.RootElement.EnumerateObject().Select(member => member.Name);

    private static JsonDocument Json(ToolExitCode code, params string[] line)
    {
        var run = ToolRun.Of(line);
        run.ExitCode.Should().Be(code, run.Error);
        var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.QrBillSchema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue();
        return json;
    }

    /// <summary>Draws <paramref name="bill"/> with the library, in a document of its own.</summary>
    private static byte[] Alone(SwissQrBill bill, string name, SwissQrLanguage language, PdfPageSize size, SwissQrBillLayout layout)
    {
        using var stream = new MemoryStream();
        using var document = new PdfGenerator(options => options.InLanguage(PdfLanguage.Create(name)).ViewedWith(viewer => viewer.PrintUnscaled()), Fonts).Begin(stream);
        document.AddPage(size).DrawSwissQrBill(bill, language, layout);
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        return stream.ToArray();
    }

    /// <summary>Adds the slip of <paramref name="bill"/> to a document of the corpus with the library.</summary>
    internal static byte[] Appended(string file, SwissQrBill bill, SwissQrLanguage language, SwissQrBillLayout layout, PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(Corpus.Read(file));
        var page = document.Pages.Count;
        document.Pages.AddBlank(PageSizes.A4);
        new PdfStamper(Fonts).Draw(document, (PdfPageIndex)page, canvas => canvas.DrawSwissQrBill(bill, language, layout));
        using var stream = new MemoryStream();
        _ = document.Save(stream, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        return stream.ToArray();
    }
}
