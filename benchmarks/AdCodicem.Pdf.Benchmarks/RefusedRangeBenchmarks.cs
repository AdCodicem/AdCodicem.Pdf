using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what opening costs when every row of an older table is looked for among the numbers a newer cross-reference
/// stream refused, its rows lost: 4,096 ranges, or one (#208).
/// </summary>
/// <remarks>
/// A stream of <c>/Type /XRef</c> whose <c>/W</c> gives a negative width loses its rows, and refuses to the older sections
/// the numbers its <c>/Index</c> declares: here 4,096 one-row subsections, every other number, which stay 4,096 ranges, or
/// one after the other, which meet in one. The older table holds 262,144 rows, and the ranges start halfway up it, so that
/// half its rows are numbered below every range and half above. Each row's number is looked for among the ranges by halves,
/// so that 4,096 ranges cost about what one does; a search from either end of the ranges would look at all of them for each
/// row of one half. The file is read from memory, so that the search shows beside the reading of the rows.
/// </remarks>
[MemoryDiagnoser]
public class RefusedRangeBenchmarks
{
    private static readonly PdfReader Reader = new();

    private const int Rows = 262_144;
    private const int Ranges = 4096;

    private byte[] _document = [];

    /// <summary>How the refused numbers lie.</summary>
    public enum RefusedShape
    {
        /// <summary>4,096 one-row subsections, every other number: 4,096 ranges.</summary>
        Apart,

        /// <summary>4,096 one-row subsections, one after the other: one range.</summary>
        Joined,
    }

    [Params(RefusedShape.Apart, RefusedShape.Joined)]
    public RefusedShape Shape { get; set; }

    [GlobalSetup]
    public void Setup() => _document = OverOlderRows(Shape == RefusedShape.Apart);

    [Benchmark(Description = "Open a table of 262,144 rows under a lost stream's refused numbers")]
    public int Open()
    {
        using var document = Reader.Open(_document);
        return document.ObjectCount;
    }

    /// <summary>
    /// Writes a classic table of <see cref="Rows"/> rows, all free but object 3's, then a cross-reference stream whose
    /// <c>/W</c> gives a negative width and whose <c>/Index</c> declares <see cref="Ranges"/> one-row subsections from the
    /// table's middle number, every other number when <paramref name="apart"/>, its <c>/Prev</c> naming the table, then a
    /// table indexing the catalog and an empty page tree, its <c>/Prev</c> naming the stream.
    /// </summary>
    private static byte[] OverOlderRows(bool apart)
    {
        var text = new StringBuilder("%PDF-1.5\n");
        var three = text.Length;
        text.Append("3 0 obj\n(only in the oldest)\nendobj\n");
        var oldest = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 {Rows}\n0000000000 65535 f \n");

        for (var number = 1; number < Rows; number++)
        {
            text.Append(number == 3 ? Row(three) : "0000000000 00000 f \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {Rows} >>\n");
        var stream = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"1000000 0 obj\n<< /Type /XRef /Size {Rows} /W [1 -4 2] /Index [");

        for (var i = 0; i < Ranges; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{(Rows / 2) + ((apart ? 2 : 1) * i)} 1 ");
        }

        text.Append(CultureInfo.InvariantCulture, $"] /Prev {oldest} /Length 0 >>\nstream\n\nendstream\nendobj\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var newest = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}");
        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {Rows} /Root 1 0 R /Prev {stream} >>\nstartxref\n{newest}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>Writes a classic table's row placing an object in use at <paramref name="offset"/>.</summary>
    private static string Row(long offset) => string.Create(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
}
