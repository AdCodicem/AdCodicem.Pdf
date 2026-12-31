using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Measures the texts of an annotation as it is drafted, before the save that embeds their fonts and draws them.</summary>
/// <param name="registry">The fonts they are drawn with, read only where there is a text.</param>
internal sealed class AnnotationFonts(Lazy<PdfFontRegistry> registry)
{
    /// <summary>Gives how wide <paramref name="text"/> is on one line.</summary>
    public double WidthOf(string text, PdfTextStyle style)
    {
        using var host = new Host(registry.Value);
        return host.WidthOf(text, style);
    }

    private sealed class Host(PdfFontRegistry fonts) : DrawingHost(PdfGenerationOptions.Default, fonts), IDisposable
    {
        public override void ThrowIfOver()
        {
        }

        public override void Fail()
        {
        }

        public void Dispose() => ReleaseFonts();

        /// <remarks>Measuring names no font in a content.</remarks>
        protected override PdfReference Give() => throw new InvalidOperationException("A text that is measured is not drawn.");
    }
}
