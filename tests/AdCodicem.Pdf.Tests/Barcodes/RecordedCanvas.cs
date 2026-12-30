using System.Buffers;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>A canvas that keeps each text it is asked to draw, and the operators written on it.</summary>
internal sealed class RecordedCanvas : IPdfCanvas
{
    private readonly ArrayBufferWriter<byte> _output = new();

    public RecordedCanvas(IPdfFontRegistry fonts) => (Fonts, Content) = (fonts, new(_output));

    public PdfContentWriter Content { get; }

    public IPdfFontRegistry Fonts { get; }

    public List<Text> Texts { get; } = [];

    /// <summary>Gives the operators written so far, each with its operands.</summary>
    public string[] Operators() => Encoding.ASCII.GetString(_output.WrittenSpan).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public void DrawText(string text, double x, double y, PdfTextStyle style)
    {
        var font = style.Font.Should().BeOfType<PdfFamilyTextFont>().Subject;
        font.SynthesizeStyles.Should().BeFalse();
        style.Color.Should().Be(PdfColor.Black);
        Texts.Add(new(text, x, y, style.Size, font.Weight == PdfFontWeight.Bold, font.Families.Should().ContainSingle().Which));
    }

    public PdfTextFit DrawText(string text, PdfRectangle rectangle, PdfTextStyle style, PdfTextBlockOptions? block = null) => throw new NotSupportedException();

    public PdfTextFit DrawText(ReadOnlyMemory<char> text, PdfRectangle rectangle, PdfTextStyle style, PdfTextBlockOptions? block = null) => throw new NotSupportedException();

    public void DrawGlyphs(PdfGlyphRun run, double x, double y, PdfTextStyle style) => throw new NotSupportedException();

    /// <summary>A text drawn, its baseline's start in points.</summary>
    internal sealed record Text(string Value, double X, double Y, double Size, bool Bold, PdfFontFamily Family);
}
