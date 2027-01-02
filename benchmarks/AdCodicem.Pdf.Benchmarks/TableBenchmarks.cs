using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what a table costs: its boxes, its columns, its borders and its pages, with the rows of a ledger.</summary>
[MemoryDiagnoser]
public class TableBenchmarks
{
    private HtmlSource _table = null!;
    private PdfRenderer _renderer = null!;

    /// <summary>Gets or sets how many rows the table has.</summary>
    [Params(1_000)]
    public int Rows { get; set; }

    /// <summary>Gets or sets how the widths of its columns and its borders are found: from the first row and apart, from every cell, and from every cell with borders that are shared.</summary>
    [Params("table-layout: fixed", "", "border-collapse: collapse")]
    public string Style { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _renderer = new PdfRenderer(new PdfFontRegistry(static fonts => fonts.AddLiberationFonts()));
        _table = HtmlSource.FromText(
            $"<!DOCTYPE html><style>table {{ width: 100%; {Style} }} td {{ border: 1px solid; padding: 2px }}</style><table><thead><tr><th>Date<th>Entry<th>Account<th>Debit<th>Credit</thead>" +
            string.Concat(Enumerable.Range(0, Rows).Select(static row => $"<tr><td>2026-01-{1 + (row % 28)}<td>Entry number {row}<td>{600_000 + row}<td>{row}.00<td>")) + "</table>");
    }

    /// <summary>Lays the table out and writes its pages.</summary>
    /// <returns>How many there are.</returns>
    [Benchmark]
    public async Task<int> Render() => (await _renderer.RenderAsync(_table, Stream.Null)).PageCount;
}
