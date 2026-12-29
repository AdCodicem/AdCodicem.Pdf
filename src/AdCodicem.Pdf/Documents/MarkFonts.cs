using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>The fonts one save draws the marks of one registry with, each written once, after the pages.</summary>
/// <param name="fonts">The registry.</param>
/// <param name="writer">What writes them.</param>
/// <param name="options">What says how they are embedded, for what the document claims.</param>
internal sealed class MarkFonts(PdfFontRegistry fonts, PdfWriter writer, PdfGenerationOptions options) : DrawingHost(options, fonts), IDisposable
{
    private readonly PdfWriter _writer = writer;
    private bool _failed;

    /// <summary>Gets the registry.</summary>
    public PdfFontRegistry Registry { get; } = fonts;

    /// <inheritdoc/>
    /// <remarks>Nothing is drawn but by the save, which ends with its marks; a caller's drawing may go on past a failure it caught.</remarks>
    public override void ThrowIfOver()
    {
        if (_failed)
        {
            throw new InvalidOperationException("A text was left half drawn, a font's file being no longer readable: the save cannot go on.");
        }
    }

    /// <inheritdoc/>
    /// <remarks>What was left half drawn ends the save, which throws.</remarks>
    public override void Fail() => _failed = true;

    /// <summary>Writes the fonts drawn with, and says what they lacked.</summary>
    /// <param name="grouped">Whether the objects that are no stream go in object streams.</param>
    /// <param name="diagnostics">Receives what they lacked.</param>
    public void Write(bool grouped, PdfDiagnostics diagnostics)
    {
        WriteFonts(_writer, grouped);
        ReportTo(diagnostics);
    }

    /// <inheritdoc/>
    public void Dispose() => ReleaseFonts();

    /// <inheritdoc/>
    protected override PdfReference Give() => PdfObjectCopier.Own(_writer.Reserve());
}
