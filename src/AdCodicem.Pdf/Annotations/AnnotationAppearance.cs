using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What an annotation we write looks like, as its drafting gives it.</summary>
internal closed record AnnotationAppearance
{
    private AnnotationAppearance()
    {
    }

    /// <summary>Nothing: a link without a frame, or a window, which the viewer draws.</summary>
    internal sealed record None : AnnotationAppearance;

    /// <summary>A form drawn already, which has no text.</summary>
    /// <param name="Form">The form.</param>
    internal sealed record Drawn(PdfStream Form) : AnnotationAppearance
    {
        /// <summary>Gets how much the form hides of what is behind it, taken as one object: where it is not opaque, what it draws over itself does not show through.</summary>
        public PdfOpacity Opacity { get; init; } = PdfOpacity.Opaque;
    }

    /// <summary>A form the save draws, which has text.</summary>
    /// <param name="Box">Its box, in the page's coordinates.</param>
    /// <param name="Draw">What draws it, in the page's coordinates.</param>
    internal sealed record Saved(PdfRectangle Box, Action<IPdfCanvas> Draw) : AnnotationAppearance
    {
        /// <summary>Gets how much what it draws hides, composed together first; what draws it alone may set its own instead.</summary>
        public PdfOpacity Opacity { get; init; } = PdfOpacity.Opaque;

        /// <summary>
        /// Gets what is set, and draws nothing, beside what is composed together: pdf.js reads there the size and the color of the text it edits, and not in a
        /// form within the appearance. Null for nothing.
        /// </summary>
        public Action<GeneratedCanvas>? Settings { get; init; }

        /// <summary>Gives the same, its box at the origin rather than where it is on the page.</summary>
        public Saved AtOrigin()
        {
            var (box, draw) = (Box, Draw);
            return this with
            {
                Box = new PdfRectangle(0, 0, box.Width, box.Height),
                Draw = canvas =>
                {
                    _ = canvas.Content.Save().Transform(1, 0, 0, 1, -box.Left, -box.Bottom);
                    draw(canvas);
                    _ = canvas.Content.Restore();
                },
            };
        }
    }

    /// <summary>A mark of the stamper's, which the save draws with the code that draws it on a page.</summary>
    /// <param name="Box">What of the page it shows, in the page's coordinates.</param>
    /// <param name="Placed">The mark, with the fonts it is drawn with and what its call brought.</param>
    /// <param name="Page">The page it goes on.</param>
    /// <param name="Fields">The mark's fields, filled already; null where the save fills them.</param>
    internal sealed record OfMark(PdfRectangle Box, PageEdit.PlacedMark Placed, PdfPage Page, IMarkFields? Fields = null) : AnnotationAppearance;
}
