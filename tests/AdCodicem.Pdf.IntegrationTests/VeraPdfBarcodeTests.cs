using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What veraPDF says of tagged documents with codes on their pages, by the marks' own builders: the part of M10's corpus tests it judges.</summary>
[Collection(VeraPdfCollection.Name)]
public class VeraPdfBarcodeTests(VeraPdfContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task A_sepa_code_stamped_on_an_invoice_keeps_its_claims()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var veraPdf = new VeraPdfReferee(referee);
        var modes = Enum.GetValues<PdfSaveMode>();
        var written = InvoicesToPay.Files.Where(file => Corpus.Get(file).Expect.ClaimsConformance is not null).SelectMany(file => modes.Select(mode => (File: file, Path: Write(file, mode)))).ToArray();

        var verdicts = await veraPdf.VerdictsAsync([.. written.Select(invoice => invoice.Path)]);

        verdicts.Should().Equal(written.Select(invoice => new VeraPdfVerdict(Corpus.Get(invoice.File).Expect.ClaimsConformance!, true)));
        var accessible = written.Where(invoice => invoice.File == InvoicesToPay.Accessible).Select(invoice => invoice.Path);
        (await veraPdf.FailedRulesAsync("ua1", [.. accessible])).Should().HaveCount(modes.Length).And.OnlyContain(failed => failed.Count == 0);

        string Write(string file, PdfSaveMode mode)
        {
            var path = output.PathOf($"sepa-{mode}-{Path.GetFileName(file)}");
            InvoicesToPay.Stamp(file, document => document.Save(path, new PdfSaveOptions { Mode = mode }));
            return path;
        }
    }

    [Fact]
    public async Task A_slip_the_tool_adds_to_an_invoice_keeps_its_claims()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var veraPdf = new VeraPdfReferee(referee);
        var bill = output.PathOf("bill.json");
        await File.WriteAllTextAsync(
            bill,
            """
            { "account": "CH44 3199 9123 0008 8901 2", "amount": 1949.75, "reference": "21 00000 00003 13947 14300 09017",
              "creditor": { "name": "Max Muster & Söhne", "street": "Musterstrasse", "buildingNumber": "123", "postalCode": "8000", "town": "Seldwyla", "country": "CH" } }
            """,
            TestContext.Current.CancellationToken);
        string[][] modes = [[], ["--incremental"]];
        var written = InvoicesToPay.Files.Where(file => Corpus.Get(file).Expect.ClaimsConformance is not null).SelectMany(file => modes.Select(mode => (File: file, Path: Append(file, mode)))).ToArray();

        var verdicts = await veraPdf.VerdictsAsync([.. written.Select(invoice => invoice.Path)]);

        written.Should().NotBeEmpty();
        verdicts.Should().Equal(written.Select(invoice => new VeraPdfVerdict(Corpus.Get(invoice.File).Expect.ClaimsConformance!, true)));
        var accessible = written.Where(invoice => invoice.File == InvoicesToPay.Accessible).Select(invoice => invoice.Path);
        (await veraPdf.FailedRulesAsync("ua1", [.. accessible])).Should().HaveCount(modes.Length).And.OnlyContain(failed => failed.Count == 0);

        string Append(string file, string[] mode)
        {
            var path = output.PathOf($"slip{string.Concat(mode)}-{Path.GetFileName(file)}");
            using var said = new MemoryStream();
            using var console = new ToolConsole(said, said);
            ToolApplication.CreateDefault().Run(["qrbill", bill, "--language", "de", "--append-to", Corpus.PathOf(file), "-o", path, .. mode], console, TestContext.Current.CancellationToken).Should().Be(ToolExitCode.Success);
            return path;
        }
    }

    [Theory]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf")]
    [InlineData("vendor/pdf-association/indesign15-pdfua1-form.pdf")]
    public async Task Stamped_codes_keep_tagged_documents_valid(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf($"codes-{Path.GetFileName(file)}");

        using (var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            var stamper = new PdfStamper();
            stamper.Stamp(document, PdfStamp.CreateBuilder().Barcode(Pdf417.Create("Received"), 90).AtTopRight().Build());
            _ = stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("ABC").Barcode(page => Code128.Create(page.Bates), 144, 40).Build(), PdfBatesNumber.First);
            _ = document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
        }

        var failed = await new VeraPdfReferee(referee).FailedRulesAsync("ua1", [Corpus.PathOf(file), path], ofInput: true);

        failed[1].Keys.Should().BeSubsetOf(failed[0].Keys);
    }
}
