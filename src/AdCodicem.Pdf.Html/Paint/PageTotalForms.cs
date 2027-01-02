using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Html.Paint;

/// <summary>The forms that pages show for how many pages there are, each drawn once that is known (ADR 39). Two places whose number looks the same have one.</summary>
/// <param name="document">The document.</param>
internal sealed class PageTotalForms(GeneratedDocument document)
{
    /// <summary>How far around its room a letter may go, in sizes of its font: what is past it is not shown.</summary>
    private const double Around = 2;

    private readonly Dictionary<PageTotal, PdfReservedForm> _forms = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gives the form of a number, whose origin is the left and the top of its room.</summary>
    /// <param name="fragment">That room.</param>
    /// <returns>The form.</returns>
    internal PdfFormReference Of(PageTotalFragment fragment)
    {
        var total = fragment.Total;

        if (!_forms.TryGetValue(total, out var form))
        {
            var around = Around * total.Reserved.Style.Font.FontSize;
            form = document.ReserveForm(new PdfRectangle(
                PointsOf(-around),
                PointsOf(-fragment.Height.Pixels - around),
                PointsOf(fragment.Width.Pixels + around),
                PointsOf(around)));
            _forms.Add(total, form);
        }

        return form.Form;
    }

    /// <summary>Draws the forms whose number is known, which are let go of.</summary>
    /// <param name="ended">Their numbers.</param>
    /// <param name="fill">Lays out a number.</param>
    /// <param name="cancellationToken">Checked as they are drawn.</param>
    internal void Fill(IReadOnlyList<EndedTotal> ended, Func<EndedTotal, FilledTotal> fill, CancellationToken cancellationToken)
    {
        foreach (var total in ended)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // One may have had no room on any page.
            if (!_forms.Remove(total.Total, out var reserved))
            {
                continue;
            }

            var (fragment, left, scale) = fill(total);

            reserved.Fill(drawn =>
            {
                var form = (GeneratedCanvas)drawn;

                if (scale < 1)
                {
                    form.Shapes.Transform(scale, 0, 0, 1, 0, 0);
                }

                new FragmentPainter(form, left: 0, top: 0, backdrop: null, this, cancellationToken).Paint(new PlacedFragment(left, LayoutUnit.Zero, fragment));
            });
        }
    }

    private static double PointsOf(double pixels) => pixels / CssMedia.PixelsPerPoint;
}
