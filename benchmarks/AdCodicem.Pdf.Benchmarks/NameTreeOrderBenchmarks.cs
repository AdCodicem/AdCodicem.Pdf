using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what sorting a merged name tree's keys by their text costs (#931): ten thousand keys as a named destination tree
/// holds them, shuffled, sorted by <see cref="NameTreeWriter.Sort"/>, against the order of their bytes the trees were sorted by
/// before.
/// </summary>
/// <remarks>
/// Keys in PDFDocEncoding take the comparison's path for two such keys, which compares their bytes; keys in UTF-16BE take
/// its path for two such keys, which compares their units. Keys of both encodings, every other one in UTF-16BE as an
/// Acrobat attachment's beside keys added in PDFDocEncoding, and keys in UTF-16BE that start with <c>Ü</c>, whose unit
/// holds the byte DC of a surrogate, are decoded a character at a time. Each invocation sorts a copy of the same shuffled
/// list.
/// </remarks>
[MemoryDiagnoser]
public class NameTreeOrderBenchmarks
{
    private const int Count = 10_000;

    private List<(PdfString Key, PdfObject Value)> _plain = [];
    private List<(PdfString Key, PdfObject Value)> _utf16 = [];
    private List<(PdfString Key, PdfObject Value)> _mixed = [];
    private List<(PdfString Key, PdfObject Value)> _umlaut = [];
    private List<(PdfString Key, PdfObject Value)> _sorting = [];

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(931);
        var texts = new string[Count];

        for (var i = 0; i < Count; i++)
        {
            texts[i] = string.Create(CultureInfo.InvariantCulture, $"G{i % 97:D2}.chapter-{i:D5}");
        }

        random.Shuffle(texts);
        _plain = [.. texts.Select(text => (new PdfString(Encoding.ASCII.GetBytes(text)), (PdfObject)PdfNull.Instance))];
        _utf16 = [.. texts.Select(text => (Utf16(text), (PdfObject)PdfNull.Instance))];
        _mixed = [.. _plain.Select((pair, i) => i % 2 == 0 ? pair : _utf16[i])];
        _umlaut = [.. texts.Select(text => (Utf16("\u00DC" + text), (PdfObject)PdfNull.Instance))];
    }

    [IterationSetup(Target = nameof(MixedByText))]
    public void CopyMixedForText() => _sorting = [.. _mixed];

    [IterationSetup(Target = nameof(UmlautByText))]
    public void CopyUmlautForText() => _sorting = [.. _umlaut];

    [IterationSetup(Target = nameof(PlainByBytes))]
    public void CopyPlainForBytes() => _sorting = [.. _plain];

    [IterationSetup(Target = nameof(PlainByText))]
    public void CopyPlainForText() => _sorting = [.. _plain];

    [IterationSetup(Target = nameof(Utf16ByBytes))]
    public void CopyUtf16ForBytes() => _sorting = [.. _utf16];

    [IterationSetup(Target = nameof(Utf16ByText))]
    public void CopyUtf16ForText() => _sorting = [.. _utf16];

    [Benchmark(Baseline = true, Description = "PDFDocEncoding keys, by bytes (before)"), InvocationCount(1)]
    public int PlainByBytes()
    {
        _sorting.Sort(static (left, right) => left.Key.Bytes.Span.SequenceCompareTo(right.Key.Bytes.Span));
        return _sorting.Count;
    }

    [Benchmark(Description = "PDFDocEncoding keys, by text"), InvocationCount(1)]
    public int PlainByText()
    {
        NameTreeWriter.Sort(_sorting);
        return _sorting.Count;
    }

    [Benchmark(Description = "UTF-16BE keys, by bytes (before)"), InvocationCount(1)]
    public int Utf16ByBytes()
    {
        _sorting.Sort(static (left, right) => left.Key.Bytes.Span.SequenceCompareTo(right.Key.Bytes.Span));
        return _sorting.Count;
    }

    [Benchmark(Description = "UTF-16BE keys, by text"), InvocationCount(1)]
    public int Utf16ByText()
    {
        NameTreeWriter.Sort(_sorting);
        return _sorting.Count;
    }

    [Benchmark(Description = "Keys of both encodings, by text"), InvocationCount(1)]
    public int MixedByText()
    {
        NameTreeWriter.Sort(_sorting);
        return _sorting.Count;
    }

    [Benchmark(Description = "UTF-16BE keys starting with U+00DC, by text"), InvocationCount(1)]
    public int UmlautByText()
    {
        NameTreeWriter.Sort(_sorting);
        return _sorting.Count;
    }

    private static PdfString Utf16(string text) => new((byte[])[0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)]);
}
