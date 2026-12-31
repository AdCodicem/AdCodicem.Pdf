using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A header and a footer as one save draws them: on each page, each an artifact, its texts placed on what the reader sees of the page.</summary>
internal sealed class HeaderFooterLayout : IMarkLayout
{
    private readonly PdfHeaderFooter _mark;
    private readonly MarkFonts _fonts;
    private readonly MarkForms _forms;
    private readonly double _height;
    private readonly Slot[] _header;
    private readonly Slot[] _footer;

    /// <summary>Lays <paramref name="mark"/>: the texts that have no field are measured once.</summary>
    public HeaderFooterLayout(PdfHeaderFooter mark, MarkFonts fonts, MarkForms forms)
    {
        (_mark, _fonts, _forms) = (mark, fonts, forms);
        _height = mark.Style.Size * PdfTextBlockOptions.Default.LineSpacing;
        (_header, _footer) = (Lay(mark.Header), Lay(mark.Footer));
    }

    /// <inheritdoc/>
    public double Draw(PdfPage page, IMarkFields fields, MarkRole role, ClaimJudge judge, PdfContentWriter content)
    {
        Draw(_header, isHeader: true, page, fields, role, content);
        Draw(_footer, isHeader: false, page, fields, role, content);
        _ = content.Finish();
        return 1;
    }

    private void Draw(Slot[] slots, bool isHeader, PdfPage page, IMarkFields fields, MarkRole role, PdfContentWriter content)
    {
        var said = new List<(PdfTextAlignment At, string Text, double Width)>(slots.Length);

        foreach (var slot in slots)
        {
            var text = slot.Said ?? fields.Fill(slot.Text, page.Index, PiecePlace.None);

            if (!string.IsNullOrWhiteSpace(text))
            {
                said.Add((slot.At, text, slot.Said is null ? _fonts.WidthOf(text, _mark.Style) : slot.Width));
            }
        }

        if (said.Count == 0)
        {
            return;
        }

        var toPage = PageMatrix.FromDisplay(page.CropBox, page.Rotate, page.UserUnit);
        var area = PageMatrix.ToDisplay(page.CropBox, page.Rotate, page.UserUnit).Apply(page.CropBox);

        // Margins that leave no room between them are not kept.
        var across = StampLayout.Room(area.Width, 2 * _mark.SideMargin, isAtEdge: true);
        var side = (area.Width - across) / 2;

        // Each keeps to its half of the page, its margin smaller where the page is too low for it, then the line.
        var half = area.Height / 2;
        var edge = Math.Min(_mark.EdgeMargin, Math.Max(0, half - _height));
        var wide = Across(said);
        var scale = Math.Min(Math.Min(1, half / _height), wide > across ? across / wide : 1);
        var middle = edge + (_height * scale / 2);
        var y = isHeader ? area.Height - middle : middle;

        _forms.Begin(content, role, MarkArtifact.Of(isHeader, _forms.Version), _mark.Opacity);
        var canvas = new MarkCanvas(_fonts, content, inherits: false, ClaimJudge.None);

        foreach (var (at, text, width) in said)
        {
            var reach = width * scale / 2;
            var x = at switch
            {
                PdfTextAlignment.Left => side + reach,
                PdfTextAlignment.Right => area.Width - side - reach,
                _ => area.Width / 2,
            };

            // Around the origin, however far the page is from its own.
            _ = content.Save();
            new PageMatrix(scale, 0, 0, scale, x, y).Then(toPage).ApplyTo(content);
            canvas.DrawCentered(text, 0, -_height / 2, _height, _mark.Style);
            _ = content.Restore();
        }

        MarkForms.End(content, role);
    }

    /// <summary>
    /// Gives how wide a line is that holds what is <paramref name="said"/> side by side, a letter's size apart, the one in the center in
    /// its middle: twice the wider side of it, where there is one.
    /// </summary>
    private double Across(List<(PdfTextAlignment At, string Text, double Width)> said)
    {
        double left = 0, right = 0;
        double? center = null;

        foreach (var (at, _, width) in said)
        {
            _ = at switch
            {
                PdfTextAlignment.Left => left = width + _mark.Style.Size,
                PdfTextAlignment.Right => right = width + _mark.Style.Size,
                _ => center = width,
            };
        }

        return center is { } middle ? middle + (2 * Math.Max(left, right)) : left + right - _mark.Style.Size;
    }

    private Slot[] Lay(PdfHeaderFooterSlots slots)
    {
        var laid = new List<Slot>(3);
        Add(PdfTextAlignment.Left, slots.Left);
        Add(PdfTextAlignment.Center, slots.Center);
        Add(PdfTextAlignment.Right, slots.Right);
        return [.. laid];

        void Add(PdfTextAlignment at, PdfStampText? slot)
        {
            if (slot is { } text)
            {
                var said = MarkFields.Constant(text);
                laid.Add(new Slot(at, text, said, said is null ? 0 : _fonts.WidthOf(said, _mark.Style)));
            }
        }
    }

    /// <summary>A text of the header or of the footer.</summary>
    /// <param name="At">Where it stands.</param>
    /// <param name="Text">The text.</param>
    /// <param name="Said">What it says on every page, or null where each fills its fields.</param>
    /// <param name="Width">How wide that is.</param>
    private readonly record struct Slot(PdfTextAlignment At, PdfStampText Text, string? Said, double Width);
}
