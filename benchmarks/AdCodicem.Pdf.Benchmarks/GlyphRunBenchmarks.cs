using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What a run of glyphs costs by the glyph (#1246): one the font has and the run leaves in its place, and one the run moves, as kerning does.</summary>
/// <remarks>The document has drawn the run before: what a long document costs once its characters were all met. A glyph then allocates nothing.</remarks>
[MemoryDiagnoser]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The runner calls Cleanup, not Dispose.")]
public class GlyphRunBenchmarks : IFontProgramSource
{
    private const int Glyphs = 1060;
    private const string Text = "Le contrat n° 2026-117 prend effet à la signature des deux parties, sous réserve de l’article 12 ci-après.";

    private static readonly PdfTextStyle Style = PdfTextStyle.CreateBuilder().OfSize(10).Build();

    private readonly ArrayBufferWriter<byte> _output = new(1 << 20);
    private byte[] _font = [];
    private GeneratedDocument _document = null!;
    private PdfContentWriter _content = null!;
    private PdfGlyphRun _run = null!;

    /// <summary>What is taken from each advance the font has, in its units.</summary>
    [Params(0, 5)]
    public int Kerning { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _font = File.ReadAllBytes(Path.Combine(Corpus.Root, "..", "fonts", "NotoSans-Regular.ttf"));
        var program = Open(new PdfDiagnostics());
        var text = string.Concat(Enumerable.Repeat(Text, 10));
        var glyphs = text.Select((character, i) => (Glyph: program.GlyphOf(character), Cluster: i)).Select(item => new PdfGlyph(item.Glyph, item.Cluster, program.AdvanceOf(item.Glyph) - Kerning));
        _run = new PdfGlyphRun(program.ReadFace(), text, [.. glyphs]);
        _document = new GeneratedDocument(Stream.Null, PdfGenerationOptions.Default, this);
        _content = new PdfContentWriter(_output);
        _ = Draw();
    }

    [GlobalCleanup]
    public void Cleanup() => _document.Dispose();

    [Benchmark(OperationsPerInvoke = Glyphs)]
    public int Draw()
    {
        _output.ResetWrittenCount();
        _content.Save();
        _document.Glyphs.Draw(_content, _document, _document.FaceOf(_run.Face), _run, 72, 700, Style, GlyphImitations.None, shared: false);
        _content.Restore();
        return _output.WrittenCount;
    }

    /// <inheritdoc/>
    OpenedFont IFontProgramSource.Open(PdfFontFace face)
    {
        var reports = new PdfDiagnostics();
        return new OpenedFont(Open(reports), reports, PdfFileSource.FromMemory(_font));
    }

    private PdfFontProgram Open(PdfDiagnostics diagnostics) => PdfFontProgram.Open(PdfFileSource.FromMemory(_font), PdfLimitGuard.Default, diagnostics);
}
