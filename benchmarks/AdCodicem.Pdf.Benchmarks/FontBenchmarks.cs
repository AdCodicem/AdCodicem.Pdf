using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What reading a font program costs: opening a face, stating what it is, and mapping characters to glyphs, their advances and their boxes, and writing a subset.</summary>
/// <remarks>Mapping a character is done for each one a document writes: it allocates nothing once the face is warm, nor does a glyph's box, which runs its charstring in a font of CFF.</remarks>
[MemoryDiagnoser]
public class FontBenchmarks
{
    private const string Text = "Le contrat n° 2026-117 prend effet à la signature des deux parties, sous réserve de l’article 12 ci-après.";

    private byte[] _font = [];
    private PdfFontProgram _program = null!;

    /// <summary>The font: TrueType with a map of format 4, or CFF with one of format 12.</summary>
    [Params("NotoSans-Regular.ttf", "STIX-Regular.otf")]
    public string Font { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        _font = File.ReadAllBytes(Path.Combine(Corpus.Root, "..", "fonts", Font));
        _program = OpenProgram();
        _ = MapAndMeasure();
        _ = MeasureBoxes();
    }

    [Benchmark]
    public object Open() => OpenProgram();

    [Benchmark]
    public PdfFontFace ReadFace() => OpenProgram().ReadFace();

    [Benchmark(OperationsPerInvoke = 106)]
    public int MapAndMeasure()
    {
        var width = 0;

        foreach (var character in Text)
        {
            width += _program.AdvanceOf(_program.GlyphOf(character));
        }

        return width;
    }

    [Benchmark(OperationsPerInvoke = 106)]
    public double MeasureBoxes()
    {
        var height = 0.0;

        foreach (var character in Text)
        {
            height += _program.BoxOf(_program.GlyphOf(character))?.Height ?? 0;
        }

        return height;
    }

    /// <summary>The subset of the text's glyphs, the font open: numbered, then written.</summary>
    [Benchmark]
    public object Subset()
    {
        var subsetter = new FontSubsetter(_program);

        for (var i = 0; i < Text.Length; i++)
        {
            _ = subsetter.TryAdd(_program.GlyphOf(Text[i]), Text.AsSpan(i, 1), out _);
        }

        return subsetter.Finish();
    }

    private PdfFontProgram OpenProgram() => PdfFontProgram.Open(PdfFileSource.FromMemory(_font), PdfLimitGuard.Default, new PdfDiagnostics());
}
