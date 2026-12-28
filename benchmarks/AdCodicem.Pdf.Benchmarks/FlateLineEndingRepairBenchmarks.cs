using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what decoding a Flate stream whose checksum disagrees costs, the search for an end-of-line edit that makes it agree
/// included (#142, #810).
/// </summary>
/// <remarks>
/// The first two are streams of the damaged Word document of the corpus, the Iraq legal history, which a transfer turned a CR LF
/// of into LF: object 3, whose edit lies half-way through incompressible data, and object 9, a page. The others are made: a
/// megabyte and sixteen of text, whose checksum no edit makes agree, so that every edit is tried; and 64 MB of zeros after
/// stored line feeds, whose edits never fall back in step.
/// </remarks>
[MemoryDiagnoser]
public class FlateLineEndingRepairBenchmarks
{
    private PdfStream _stream = null!;

    [Params("word object 3", "word object 9", "text 1 MB", "text 16 MB", "zeros 64 MB")]
    public string Data { get; set; } = "word object 3";

    [GlobalSetup]
    public void Setup()
    {
        if (Data.StartsWith("word", StringComparison.Ordinal))
        {
            var file = File.ReadAllBytes(Path.Combine(
                Corpus.Root, "vendor", "opf-format-corpus", "pdfmaker707-word-law-library-iraq-legal-history.pdf"));
            using var document = new PdfReader().Open(file);
            _stream = Flate(((PdfStream)document.GetObject(new PdfObjectId(Data == "word object 3" ? 3 : 9))!).GetRawBytes().ToArray());
            return;
        }

        _stream = Flate(Data == "zeros 64 MB" ? LineFeedsThenZeros() : WrongChecksum(Data == "text 1 MB" ? 1024 * 1024 : 16 * 1024 * 1024));
    }

    [Benchmark(Description = "Decode Flate data whose checksum disagrees")]
    public int Decode() => _stream.Decode(new PdfDiagnostics()).Length;

    private static PdfStream Flate(byte[] data)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
        return new PdfStream(dictionary, PdfStreamData.FromMemory(data));
    }

    private static byte[] WrongChecksum(int length)
    {
        using var compressed = new MemoryStream();

        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(Text(length));
        }

        var data = compressed.ToArray();
        data[^1] ^= 0x55;
        return data;
    }

    private static byte[] LineFeedsThenZeros()
    {
        using var compressed = new MemoryStream();
        compressed.Write([0x78, 0x01, 0, 0x60, 0xEA, 0x9F, 0x15]);
        compressed.Write([.. Enumerable.Repeat((byte)'\n', 60_000)]);

        using (var deflate = new DeflateStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(new byte[64 * 1024 * 1024]);
        }

        compressed.Write([1, 2, 3, 4]);
        return compressed.ToArray();
    }

    private static byte[] Text(int length)
    {
        var random = new Random(810);
        var text = new StringBuilder(length + 80);

        while (text.Length < length)
        {
            text.Append("BT /F1 12 Tf ").Append(random.Next(700)).Append(" 72 Td (Line ").Append(random.Next()).Append(") Tj ET\n");
        }

        return Encoding.ASCII.GetBytes(text.ToString(0, length));
    }
}
