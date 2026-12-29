using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a mark is drawn on: the content put around a page's, or a form.</summary>
/// <param name="fonts">The fonts it is drawn with.</param>
/// <param name="writer">What writes the content.</param>
/// <param name="inherits">Whether the content starts with what was set where it is shown, as a form's does.</param>
internal sealed class MarkCanvas(MarkFonts fonts, PdfContentWriter writer, bool inherits) : GeneratedCanvas(fonts, "drawing", inherits)
{
    /// <inheritdoc/>
    protected override PdfContentWriter Writer { get; } = writer;
}
