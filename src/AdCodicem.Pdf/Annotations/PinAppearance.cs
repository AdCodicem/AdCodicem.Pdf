using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Draws the icon of a file pinned on a page.</summary>
internal static class PinAppearance
{
    /// <summary>How wide and high the icons are drawn (<see cref="AnnotationIcons"/>).</summary>
    private const double Side = 20;

    /// <summary>In gray, which every PDF/A document with an output intent has.</summary>
    private static readonly PdfColor Metal = new PdfGrayColor(0.8);

    private static readonly PdfRectangle Placeholder = new(0, 0, 1, 1);

    /// <summary>
    /// Draws <paramref name="icon"/> as large as <paramref name="area"/> holds it, in its middle, upright on a page that is shown turned: nothing where
    /// the area is a line, and null where it is a point, which needs no appearance (ISO 32000-2, 12.5.2).
    /// </summary>
    public static PdfStream? Of(PdfAttachmentIcon icon, PdfRectangle area, PdfPageRotation rotation)
    {
        if (area.Width <= 0 && area.Height <= 0)
        {
            return null;
        }

        if (area.IsEmpty)
        {
            return new PdfFormWriter(Placeholder).Finish();
        }

        var form = new PdfFormWriter(area);
        var scale = Math.Min(area.Width, area.Height) / Side;
        var (cos, sin) = rotation.Value switch
        {
            90 => (0, 1),
            180 => (-1, 0),
            270 => (0, -1),
            _ => (1, 0),
        };

        // The middle of the icon on the middle of the area, turned the other way from the page.
        var half = scale * Side / 2;
        _ = form.Content.Transform(
            scale * cos,
            scale * sin,
            -scale * sin,
            scale * cos,
            area.Left + (area.Width / 2) - (half * (cos - sin)),
            area.Bottom + (area.Height / 2) - (half * (sin + cos)));
        AnnotationIcons.Draw(form.Content, icon, Metal);
        return form.Finish();
    }
}
