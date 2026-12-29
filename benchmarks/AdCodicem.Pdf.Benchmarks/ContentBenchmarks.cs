using System.Buffers;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures content streams by the operator (#1242): what writing one costs, a table of ruled cells with a line of text each, and
/// reading what was written — as operators, as the names it holds, and as what it leaves open. None allocates per operator.
/// </summary>
/// <remarks>The writer is one kept from cell to cell, its resources named and its buffers sized: what a long page costs once begun.</remarks>
[MemoryDiagnoser]
public class ContentBenchmarks
{
    /// <summary>The cells an invocation writes or reads, and the operators each takes.</summary>
    private const int Cells = 1000;
    private const int OperatorsPerCell = 16;

    private static readonly PdfFontReference Font = new(new PdfReference(new PdfObjectId(5, 0)));
    private static readonly PdfName Tag = PdfName.Get("TD");

    private readonly ArrayBufferWriter<byte> _output = new(1 << 20);
    private readonly PdfDiagnostics _diagnostics = new();
    private readonly PdfRgbColor _color = new(0.9, 0.95, 1);
    private readonly PdfDictionary _properties = new();
    private PdfContentWriter _writer = null!;
    private byte[] _content = null!;

    [GlobalSetup]
    public void Setup()
    {
        _properties.Set(PdfName.Get("MCID"), PdfInteger.Create(12));
        _writer = new PdfContentWriter(_output);
        WriteOperators();
        _content = _output.WrittenSpan.ToArray();
    }

    [Benchmark(OperationsPerInvoke = Cells * OperatorsPerCell)]
    public int WriteOperators()
    {
        _output.ResetWrittenCount();

        for (var cell = 0; cell < Cells; cell++)
        {
            var (x, y) = (36 + (cell % 8 * 67.5), 800 - (cell / 8 * 5.25));

            _writer.BeginMarkedContent(Tag, _properties).Save().Transform(1, 0, 0, 1, x, y).SetLineWidth(0.5)
                .SetFillColor(_color).Rectangle(0, 0, 67.5, 14.4).FillAndStroke()
                .SetFillColor(PdfColor.Black).BeginText().SetFont(Font, 9.5).MoveText(2.25, 4.1).SetWordSpacing(0.125).ShowText("Pièce no. 12 (extract)"u8).EndText()
                .Restore().EndMarkedContent();
        }

        return _output.WrittenCount;
    }

    [Benchmark(OperationsPerInvoke = Cells * OperatorsPerCell)]
    public int ReadOperators()
    {
        using var reader = new PdfContentReader(_content, _diagnostics);
        var read = 0;

        while (reader.Read())
        {
            read += 1 + reader.Operands.Length;
        }

        return read;
    }

    [Benchmark(OperationsPerInvoke = Cells * OperatorsPerCell)]
    public int ScanNames()
    {
        var names = new PdfContentNames(_content, stackalloc byte[PdfContentNames.Room], stackalloc char[PdfContentNames.Room]);
        var read = 0;

        while (names.MoveNext())
        {
            read += names.Current.Length;
        }

        return read;
    }

    [Benchmark(OperationsPerInvoke = Cells * OperatorsPerCell)]
    public int AnalyzeBalance() => PdfContentBalance.Of(_content, _diagnostics).OpenSaves;
}
