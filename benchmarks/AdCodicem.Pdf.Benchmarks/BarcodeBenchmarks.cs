using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What encoding a code and drawing it cost: the code's own objects to encode it, and nothing for a bar to draw it.</summary>
[MemoryDiagnoser]
public class BarcodeBenchmarks
{
    private static readonly LinearBarcodeStyle Bars = LinearBarcodeStyle.CreateBuilder().HideText().Build();

    private readonly string _number = "ABC-000123";
    private readonly string _article = "4006381333931";
    private readonly string _shortArticle = "73513537";
    private readonly string _americanArticle = "036000291452";
    private readonly string _compressedArticle = "04252614";
    private readonly string _label = "(01)09506000134352(17)201231(10)ABC123";
    private readonly Gs1Data _data = Gs1Data.Parse("(01)09506000134352(17)201231(10)ABC123");
    private readonly string _digits = new('7', 250);
    private readonly string _address = "https://example.com/i/2026-118";
    private readonly string _bytes = new('e', 2953);
    private readonly string _mixed = string.Concat(Enumerable.Repeat("abc 12", 389));
    private readonly string _letters = new('A', 1850);
    private readonly Code128 _short = Code128.Create("ABC-000123");
    private readonly Code128 _long = Code128.Create(new string('7', 250));
    private readonly Ean13 _product = Ean13.Create("4006381333931");
    private readonly Ean8 _shortProduct = Ean8.Create("73513537");
    private readonly UpcA _american = UpcA.Create("036000291452");
    private readonly UpcE _compressed = UpcE.Create("04252614");
    private readonly QrCode _link = QrCode.Create("https://example.com/i/2026-118");
    private readonly QrCode _largest = QrCode.Create(new string('e', 2953), options => options.CorrectLow());
    private readonly DataMatrix _small = DataMatrix.Create("https://example.com/i/2026-118");
    private readonly Pdf417 _stacked = Pdf417.Create("https://example.com/i/2026-118");
    private readonly PdfGenerator _generator = new();
    private readonly string _journal = Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf");
    private readonly PdfStamper _stamper = new();
    private readonly PdfStamp _shared = PdfStamp.CreateBuilder().Barcode(Code128.Create("CASE-24-118"), 100, 40).AtBottomRight().Build();
    private readonly PdfStamp _apart = PdfStamp.CreateBuilder().Barcode(page => Code128.Create($"CASE-24-{page.Number:0000}"), 100, 40).AtBottomRight().Build();
    private readonly PdfBatesNumbering _numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").Barcode(page => Code128.Create(page.Bates), 144, 28).Build();

    /// <summary>Encodes a Bates number, which changes sets once.</summary>
    [Benchmark]
    public Code128 EncodeCode128() => Code128.Create(_number);

    /// <summary>Encodes the longest text a Code 128 holds.</summary>
    [Benchmark]
    public Code128 EncodeLongestCode128() => Code128.Create(_digits);

    /// <summary>Encodes an EAN-13 whose check digit is given.</summary>
    [Benchmark]
    public Ean13 EncodeEan13() => Ean13.Create(_article);

    /// <summary>Encodes an EAN-8.</summary>
    [Benchmark]
    public Ean8 EncodeEan8() => Ean8.Create(_shortArticle);

    /// <summary>Encodes a UPC-A.</summary>
    [Benchmark]
    public UpcA EncodeUpcA() => UpcA.Create(_americanArticle);

    /// <summary>Encodes a UPC-E, whose check digit is that of its UPC-A.</summary>
    [Benchmark]
    public UpcE EncodeUpcE() => UpcE.Create(_compressedArticle);

    /// <summary>Encodes a link in a QR Code: version 3.</summary>
    [Benchmark]
    public QrCode EncodeQrCode() => QrCode.Create(_address);

    /// <summary>Encodes as many bytes as a QR Code holds: version 40.</summary>
    [Benchmark]
    public QrCode EncodeLargestQrCode() => QrCode.Create(_bytes, options => options.CorrectLow());

    /// <summary>Encodes a link as a Data Matrix: 22 by 22.</summary>
    [Benchmark]
    public DataMatrix EncodeDataMatrix() => DataMatrix.Create(_address);

    /// <summary>Encodes a text in as much room as a Data Matrix has: 144 by 144.</summary>
    [Benchmark]
    public DataMatrix EncodeLargestDataMatrix() => DataMatrix.Create(_mixed);

    /// <summary>Encodes a link in a PDF417.</summary>
    [Benchmark]
    public Pdf417 EncodePdf417() => Pdf417.Create(_address);

    /// <summary>Encodes as many letters as a PDF417 holds, at the lowest correction.</summary>
    [Benchmark]
    public Pdf417 EncodeLargestPdf417() => Pdf417.Create(_letters, options => options.CorrectAtLevel(0));

    /// <summary>Reads and checks a trade item's number, expiry date and batch.</summary>
    [Benchmark]
    public Gs1Data ParseGs1() => Gs1Data.Parse(_label);

    /// <summary>Encodes them in a GS1-128.</summary>
    [Benchmark]
    public Code128 EncodeGs1Code128() => Code128.Create(_data);

    /// <summary>Encodes them in a GS1 QR code.</summary>
    [Benchmark]
    public QrCode EncodeGs1QrCode() => QrCode.Create(_data);

    /// <summary>Encodes them in a GS1 DataMatrix.</summary>
    [Benchmark]
    public DataMatrix EncodeGs1DataMatrix() => DataMatrix.Create(_data);

    /// <summary>Begins a document of a page and finishes it: what those below have beside their codes.</summary>
    [Benchmark(Baseline = true)]
    public long EmptyPage() => Draw(static (_, _) => { });

    /// <summary>Draws a hundred codes of 34 bars on a page.</summary>
    [Benchmark]
    public long DrawHundredShort() => Draw((page, place) => page.DrawBarcode(_short, 10, place * 8, 200, 7, Bars));

    /// <summary>Draws a hundred codes of 385 bars on a page.</summary>
    [Benchmark]
    public long DrawHundredLong() => Draw((page, place) => page.DrawBarcode(_long, 10, place * 8, 500, 7, Bars));

    /// <summary>Draws a hundred EAN-13 on a page, their bars alone.</summary>
    [Benchmark]
    public long DrawHundredEan13() => Draw((page, place) => page.DrawBarcode(_product, 10, place * 8, 106, 60, Bars));

    /// <summary>Draws a hundred EAN-13 on a page, their digits under their bars: the text and its font beside the bars.</summary>
    [Benchmark]
    public long DrawHundredEan13WithDigits() => Draw((page, place) => page.DrawBarcode(_product, 10, place * 8, 106, 60));

    /// <summary>Draws a hundred EAN-8 on a page, their bars alone.</summary>
    [Benchmark]
    public long DrawHundredEan8() => Draw((page, place) => page.DrawBarcode(_shortProduct, 10, place * 8, 76, 60, Bars));

    /// <summary>Draws a hundred UPC-A on a page, their bars alone.</summary>
    [Benchmark]
    public long DrawHundredUpcA() => Draw((page, place) => page.DrawBarcode(_american, 10, place * 8, 106, 60, Bars));

    /// <summary>Draws a hundred UPC-E on a page, their bars alone.</summary>
    [Benchmark]
    public long DrawHundredUpcE() => Draw((page, place) => page.DrawBarcode(_compressed, 10, place * 8, 63, 60, Bars));

    /// <summary>Draws a hundred QR Codes of a link on a page.</summary>
    [Benchmark]
    public long DrawHundredQrCode() => Draw((page, place) => page.DrawBarcode(_link, 10, place * 7, 80));

    /// <summary>Draws the largest QR Code a hundred times on a page.</summary>
    [Benchmark]
    public long DrawHundredLargestQrCode() => Draw((page, place) => page.DrawBarcode(_largest, 10, place * 4, 400));

    /// <summary>Draws a hundred Data Matrix of a link on a page.</summary>
    [Benchmark]
    public long DrawHundredDataMatrix() => Draw((page, place) => page.DrawBarcode(_small, 10, place * 7, 80));

    /// <summary>Draws a hundred PDF417 of a link on a page.</summary>
    [Benchmark]
    public long DrawHundredPdf417() => Draw((page, place) => page.DrawBarcode(_stacked, 10, place * 7, 200));

    /// <summary>Rewrites the corpus's journal of 1,000 pages: what those below have beside their codes.</summary>
    [Benchmark]
    public long RewriteJournal() => Marked(static document => document.SetInfo(new()));

    /// <summary>Stamps one code on every page of the journal.</summary>
    [Benchmark]
    public long StampJournal() => Marked(document => _stamper.Stamp(document, _shared));

    /// <summary>Stamps a code of its own on every page of the journal.</summary>
    [Benchmark]
    public long StampJournalPageByPage() => Marked(document => _stamper.Stamp(document, _apart));

    /// <summary>Numbers the pages of the journal, each number with its code.</summary>
    [Benchmark]
    public long NumberJournal() => Marked(document => _ = _stamper.Number(document, _numbering, PdfBatesNumber.First));

    private long Marked(Action<PdfDocument> mark)
    {
        using var document = new PdfReader().Open(_journal);
        mark(document);
        return document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite }).BytesWritten;
    }

    private long Draw(Action<IPdfPageWriter, int> draw)
    {
        using var document = _generator.Begin(Stream.Null);
        var page = document.AddPage(PdfPageSize.A4);

        for (var place = 0; place < 100; place++)
        {
            draw(page, place);
        }

        return document.Finish().Entries.Count;
    }
}
