using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The codes of the corpus and ours: each document that carries one is drawn again from what its code says, and the codes put on its documents read back, whatever the page
/// shows beside them.
/// </summary>
[Collection(BarcodeRefereeCollection.Name)]
public partial class CorpusBarcodeTests(BarcodeRefereeContainer container, RefereeOutput output)
{
    private const string OfSwissQrBill = "vendor/swissqrbill/pdfbox-swiss-qr-bill-a4.pdf";

    /// <summary>
    /// The documents with no code to read on their first page: two cut short of their pages, one whose first page is no object of its own, one where the
    /// rasterizers find no page, and one whose image stamp, an annotation shown over the page's content, covers the whole page.
    /// </summary>
    private static readonly string[] Unread =
    [
        "documents/damaged/reportlab-subscription-form-truncated-tail.pdf",
        "documents/damaged/finereader8-frb-sr0115-examiner-guidance-truncated-tail.pdf",
        "vendor/pdf-association/handwritten-dict-is-stream.pdf",
        "vendor/pikepdf/handwritten-cyclic-toc.pdf",
        "vendor/pdfjs/acrobat24-image-stamp-locked.pdf",
    ];

    /// <summary>The documents with a form field or an annotation in the top right corner of their first page: viewers show it over the page, a stamp included.</summary>
    private static readonly string[] AnnotatedAtTopRight =
    [
        "vendor/pyhanko/acrobat-reader-signed-twice.pdf",
        "vendor/fr-licence-ouverte/livecycle-es9-cerfa-14880-xfa-form.pdf",
        "documents/contract/pdfjs-contract-fr-annotated-in-editor.pdf",
    ];

    [Fact]
    public async Task The_swiss_qr_bill_is_rebuilt_from_its_own_code()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var theirs = Corpus.PathOf(OfSwissQrBill);
        var ours = await RebuildAsync(theirs, SwissQrLanguage.English);

        var (drawn, expected) = (await WordsAsync(ours, 1), await WordsAsync(theirs, 1));
        drawn.Select(word => word.Text).Should().Equal(expected.Select(word => word.Text)).And.HaveCountGreaterThan(90);
        drawn.Zip(expected).Where(pair => pair.First.Sides.Zip(pair.Second.Sides).Any(side => Math.Abs(side.First - side.Second) > 72 / 25.4)).Should().BeEmpty();

        // The slip is at the foot of an A4 page, 297 mm high: its code lies from 67 mm and 209 mm, and the cross over the middle of it.
        var referee = new BarcodeReferee(container);
        Sides(await referee.RenderAsync(ours, 65, 207, 50, 50)).Zip(Sides(await referee.RenderAsync(theirs, 65, 207, 50, 50)))
            .Should().AllSatisfy(side => side.First.Should().BeCloseTo(side.Second, 2));
        AlikeWithin(2, await referee.RenderAsync(ours, 86.5, 228.5, 7, 7), await referee.RenderAsync(theirs, 86.5, 228.5, 7, 7)).Should().BeTrue();
    }

    /// <summary>The slips qrbill draws, which has not the last language, prints a country before every postal code and leaves the billing information out.</summary>
    [Fact]
    public async Task Every_qr_bill_variant_is_rebuilt_from_its_own_code()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var theirs = Corpus.PathOf("documents/invoice/chromium-swiss-qr-bills.pdf");
        SwissQrLanguage[] languages = [SwissQrLanguage.German, SwissQrLanguage.French, SwissQrLanguage.Italian, SwissQrLanguage.English, SwissQrLanguage.German];
        var ours = await RebuildAsync(theirs, languages);

        for (var page = 1; page <= languages.Length; page++)
        {
            var drawn = (await WordsAsync(ours, page)).Select(word => CountryPattern().Replace(word.Text, string.Empty)).Where(word => !word.StartsWith("//S1/", StringComparison.Ordinal));
            var expected = await WordsAsync(theirs, page);

            // Its first line says to cut along it.
            var top = expected.Min(word => word.Sides[1]) + 5;
            drawn.Should().BeEquivalentTo(expected.Where(word => word.Sides[1] > top).Select(word => CountryPattern().Replace(word.Text, string.Empty)));
        }
    }

    /// <summary>Encrypted documents, which no save writes yet, and those whose pages are lost, are not among <see cref="StampedOutput.Documents"/>.</summary>
    [Fact]
    public async Task A_code_stamped_on_every_committed_document_reads_back()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        string[] files = [.. StampedOutput.Documents.Select(row => row.Data).Where(file => Corpus.Get(file).Origin != "remote").Except(Unread)];

        var readings = await new BarcodeReferee(container).ReadFirstPagesAsync(files.Select(Stamp));

        readings.Should().HaveCount(files.Length).And.OnlyContain(document => document.Length == 2 * BarcodeReferee.Resolutions.Count);
        string.Join('\n', files.Zip(readings).SelectMany(document => document.Second.Where(reading => !reading.Zxing.Any(code => code.Bytes == Said(document.First) && code.Upright))
            .Select(reading => $"{document.First}, {reading.Rasterizer} at {reading.Resolution} dpi: {string.Join(", ", reading.Zxing)}"))).Should().BeEmpty();

        string Stamp(string file)
        {
            var path = output.PathOf($"code-{file.Replace('/', '_')}");
            using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            var code = QrCode.Create(DigestOf(file));
            var stamp = PdfStamp.CreateBuilder().Barcode(code, code.WidthAt(1.2)).OnPages(PdfPageSelection.Create(0..1));
            _ = AnnotatedAtTopRight.Contains(file) ? stamp.AtBottomRight() : stamp.AtTopRight();
            new PdfStamper(options => options.RemoveBrokenClaims()).Stamp(document, stamp.Build());
            _ = document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
            return path;
        }

        static string Said(string file) => Convert.ToHexStringLower(Encoding.ASCII.GetBytes(DigestOf(file)));

        static string DigestOf(string file) => Convert.ToHexString(SHA256.HashData(Corpus.Read(file)));
    }

    /// <summary>What segno makes of the same data, zxing-cpp reads on the invoice; the code's other claims are <see cref="VeraPdfBarcodeTests"/>'.</summary>
    [Fact]
    public async Task A_sepa_code_stamped_on_an_invoice_reads_back()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var transfer = InvoicesToPay.Transfer;
        var data = output.PathOf("sepa-invoices.json");
        await File.WriteAllTextAsync(
            data,
            JsonSerializer.Serialize(new[] { new { name = transfer.Name, iban = transfer.Iban.Value, amount = "12.3", reference = ((SepaReferenceRemittance)transfer.Remittance!).Reference.Value } }),
            TestContext.Current.CancellationToken);
        var referee = new BarcodeReferee(container);
        var expected = (await referee.ReadSepaCodesOfSegnoAsync(data)).Should().ContainSingle().Subject;

        foreach (var file in InvoicesToPay.Files)
        {
            var path = output.PathOf($"sepa-{Path.GetFileName(file)}");
            InvoicesToPay.Stamp(file, document => document.Save(path));

            var readings = await referee.ReadAsync(path);

            readings.Should().HaveCount(2 * BarcodeReferee.Resolutions.Count, file);
            readings.Where(reading => !reading.Zxing.Any(code => code.Symbology == "QR Code" && code.Bytes == expected && code.Upright)).Should().BeEmpty(file);
        }
    }

    [Fact]
    public async Task Bates_codes_read_back_on_every_page()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var paths = new List<string>();
        var map = BatesSet.Write(
            (file, document) =>
            {
                paths.Add(output.PathOf($"bates-codes-{Path.GetFileName(file)}"));
                _ = document.Save(paths[^1], cancellationToken: TestContext.Current.CancellationToken);
            },
            numbering => numbering.Barcode(page => Code128.Create(page.Bates), 144, 28, style => style.HideText()));

        foreach (var (entry, path) in map.Entries.Zip(paths))
        {
            var readings = await new BarcodeReferee(container).ReadAsync(path);

            readings.Should().HaveCount(entry.Range.Count * 2 * BarcodeReferee.Resolutions.Count, entry.Name);
            readings.Where(reading => !reading.Zxing.Any(code => code.Identifier == "]C0" && code.Bytes == Number(entry, reading.Page))).Should().BeEmpty(entry.Name);
        }

        static string Number(PdfBatesMapEntry entry, int page) =>
            Convert.ToHexStringLower(Encoding.ASCII.GetBytes(entry.Range.TextOf(PdfBatesNumber.Create(entry.Range.First.Value + page - 1))));
    }

    /// <summary>Draws the bill the code of each page holds, and gives the document once its own codes read back as the same texts.</summary>
    private async Task<string> RebuildAsync(string theirs, params SwissQrLanguage[] languages)
    {
        var texts = await TextsAsync(theirs);
        texts.Should().HaveCount(languages.Length);
        var path = output.PathOf($"rebuilt-{Path.GetFileName(theirs)}");

        await using (var file = File.Create(path))
        {
            var document = new PdfGenerator(fonts: new PdfFontRegistry(options => options.AddLiberationFonts())).Begin(file);

            foreach (var (text, language) in texts.Zip(languages))
            {
                document.AddPage(PdfPageSize.A4).DrawSwissQrBill(SwissQrBill.FromPayload(text), language);
            }

            document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        }

        (await TextsAsync(path)).Should().Equal(texts.Select(text => text.ReplaceLineEndings("\n")));
        return path;
    }

    /// <summary>Gives the text of the one code of each page, which zxing-cpp reads the same however the page is rendered.</summary>
    private async Task<string[]> TextsAsync(string path) =>
    [
        .. (await new BarcodeReferee(container).ReadAsync(path)).GroupBy(reading => reading.Page).OrderBy(page => page.Key)
            .Select(page => page.Select(reading => Encoding.UTF8.GetString(Convert.FromHexString(reading.Zxing.Should().ContainSingle(reading.ToString()).Which.Bytes)))
                .Distinct().Should().ContainSingle().Which),
    ];

    /// <summary>Gives the first and the last row that has a dark pixel, then the first and the last column.</summary>
    private static int[] Sides(IReadOnlyList<string> rows)
    {
        var dark = rows.Index().Where(row => row.Item.Contains('1', StringComparison.Ordinal)).ToArray();
        return
        [
            dark[0].Index, dark[^1].Index,
            dark.Min(row => row.Item.IndexOf('1', StringComparison.Ordinal)), dark.Max(row => row.Item.LastIndexOf('1')),
        ];
    }

    /// <summary>Tells whether each pixel of either has its like in the other at most so many pixels away.</summary>
    private static bool AlikeWithin(int distance, IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        return first.Count == second.Count && Covers(first, second) && Covers(second, first);

        bool Covers(IReadOnlyList<string> these, IReadOnlyList<string> those) =>
            these.Index().All(row => row.Item.Index().All(pixel =>
                those.Skip(row.Index - distance).Take(int.Min(row.Index, distance) + distance + 1)
                    .Any(line => line.AsSpan()[int.Max(0, pixel.Index - distance)..int.Min(line.Length, pixel.Index + distance + 1)].Contains(pixel.Item))));
    }

    /// <summary>Gives the words of a page, by their text and then from the left, and the sides of each in points.</summary>
    private async Task<Word[]> WordsAsync(string path, int page)
    {
        var number = page.ToString(CultureInfo.InvariantCulture);
        var (exitCode, words, errors) = await container.RunAsync("pdftotext", "-f", number, "-l", number, "-bbox", container.Map(path), "-");
        exitCode.Should().Be(0, errors);

        return
        [
            .. WordPattern().Matches(words)
                .Select(word => new Word(
                    WebUtility.HtmlDecode(word.Groups[5].Value),
                    [.. Enumerable.Range(1, 4).Select(side => double.Parse(word.Groups[side].Value, CultureInfo.InvariantCulture))]))
                .OrderBy(word => word.Text, StringComparer.Ordinal).ThenBy(word => word.Sides[0]).ThenBy(word => word.Sides[1]),
        ];
    }

    [GeneratedRegex("""<word xMin="([\d.]+)" yMin="([\d.]+)" xMax="([\d.]+)" yMax="([\d.]+)">(.*?)</word>""")]
    private static partial Regex WordPattern();

    [GeneratedRegex("^[A-Z]{2}-(?=[0-9])")]
    private static partial Regex CountryPattern();

    private sealed record Word(string Text, double[] Sides);
}
