using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures a stamp on pages that share what the save would else read, or write, once for each: a background of 200 KB beside each page's own
/// content (#1338), and one <c>/Resources</c> that names the image of every page (#1340).
/// </summary>
[MemoryDiagnoser]
public class SharedPageBenchmarks
{
    private readonly PdfStamper _stamper = new();
    private readonly PdfStamp _stamp = PdfStamp.CreateBuilder().Line("COPY").Build();
    private readonly PdfReader _reader = new();
    private byte[] _background = null!;
    private byte[] _resources = null!;

    /// <summary>How many pages the document has.</summary>
    [Params(2_000, 100_000)]
    public int Pages { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var heavy = string.Concat(Enumerable.Range(0, 10_000).Select(static i => string.Create(CultureInfo.InvariantCulture, $"{i % 600} {i % 800} m 9 9 l S\n")));
        _background = Document(page => $"/Contents [3 0 R {10 + page} 0 R]", heavy, string.Empty);
        _resources = Document(page => $"/Contents {10 + page} 0 R", string.Empty, string.Concat(Enumerable.Range(0, Pages).Select(static page => string.Create(CultureInfo.InvariantCulture, $"/Im{page} 3 0 R "))));
    }

    [Benchmark]
    public long SharedBackground() => Save(_background);

    [Benchmark]
    public long SharedResources() => Save(_resources);

    private long Save(byte[] file)
    {
        using var document = _reader.Open(file);
        _stamper.Stamp(document, _stamp);
        return document.Save(Stream.Null).BytesWritten;
    }

    private byte[] Document(Func<int, string> entries, string shared, string images)
    {
        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        Add("<< /Type /Catalog /Pages 2 0 R >>");
        Add($"<< /Type /Pages /Count {Pages} /MediaBox [0 0 600 800] /Resources 4 0 R /Kids [{string.Concat(Enumerable.Range(0, Pages).Select(page => string.Create(CultureInfo.InvariantCulture, $"{10 + Pages + page} 0 R ")))}] >>");
        Add(StreamOf(shared));
        Add($"<< /XObject << {images} >> >>");

        while (offsets.Count < 9)
        {
            Add("null");
        }

        for (var page = 0; page < Pages; page++)
        {
            Add(StreamOf("q 1 0 0 1 0 0 cm Q"));
        }

        for (var page = 0; page < Pages; page++)
        {
            Add($"<< /Type /Page /Parent 2 0 R {entries(page)} >>");
        }

        var start = file.Length;
        _ = file.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");

        foreach (var offset in offsets)
        {
            _ = file.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        _ = file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());

        void Add(string value)
        {
            offsets.Add(file.Length);
            _ = file.Append(CultureInfo.InvariantCulture, $"{offsets.Count} 0 obj\n{value}\nendobj\n");
        }

        static string StreamOf(string content) => string.Create(CultureInfo.InvariantCulture, $"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
    }
}
