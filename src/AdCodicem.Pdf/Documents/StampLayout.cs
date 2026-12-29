using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A stamp as one save draws it, around the middle of its box: what every page shows alike, in a form written once, and on each page
/// the lines whose fields it fills, with the frame and the rules where these change how wide it is.
/// </summary>
internal sealed class StampLayout
{
    /// <summary>The room above a rule, and under it.</summary>
    private const double RuleSpacing = 3;

    /// <summary>How thick a line of a frame is.</summary>
    private const double FrameLine = 1;

    /// <summary>The room between the two lines of a frame.</summary>
    private const double FrameGap = 1.5;

    /// <summary>The radius of a frame's rounded corners, on its outer line.</summary>
    private const double Radius = 8;

    /// <summary>How far the points that bend a curve into a quarter of a circle are, for a radius of 1.</summary>
    private const double Bend = 0.5522847498;

    private static readonly PdfName Artifact = PdfName.Get("Artifact");
    private static readonly PdfName Pagination = PdfName.Get("Pagination");

    private readonly PdfStamp _stamp;
    private readonly MarkFonts _fonts;
    private readonly MarkForms _forms;

    /// <summary>What each element takes, and the text of a line that has no field.</summary>
    private readonly Row[] _rows;

    /// <summary>The room the frame takes on each side, its lines and its padding.</summary>
    private readonly double _border;
    private readonly double _height;

    /// <summary>The width of the widest of the elements every page shows alike.</summary>
    private readonly double _width;

    /// <summary>How far past their lines letters may reach, at most.</summary>
    private readonly double _reach;
    private readonly bool _hasFields;
    private readonly PdfFormReference? _fixed;

    /// <summary>Lays <paramref name="stamp"/>, and writes what every page shows of it.</summary>
    public StampLayout(PdfStamp stamp, MarkFonts fonts, MarkForms forms)
    {
        (_stamp, _fonts, _forms) = (stamp, fonts, forms);
        _rows = new Row[stamp.Elements.Count];

        for (var i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i] = Lay(stamp.Elements[i]);
            _hasFields |= row.IsFilled;
            _height += row.Height;
            _width = Math.Max(_width, row.Width);
            _reach = Math.Max(_reach, stamp.Elements[i] is PdfStampLine ? row.Height : 0);
        }

        _border = stamp.Frame switch
        {
            PdfNoFrame => 0,
            PdfLineFrame frame => frame.Padding + LinesOf(frame),
        };

        // Without fields, all of it; with fields, what is as wide whatever they say, where there is any.
        if (!_hasFields || Array.Exists(_rows, static row => row is { IsFilled: false, Element: not PdfStampRule }))
        {
            _fixed = Write(_width, canvas =>
            {
                if (!_hasFields)
                {
                    DrawBox(canvas.Drawn, _width);
                }

                DrawFixed(canvas.On, canvas.Drawn);
            });
        }
    }

    /// <summary>Draws the stamp on <paramref name="page"/>, as an artifact: what assistive technology passes over, and no part of what the document says.</summary>
    /// <param name="page">The page, as the save leaves it.</param>
    /// <param name="fields">What fills the fields.</param>
    /// <param name="content">What writes the content put around the page's.</param>
    public void Draw(PdfPage page, MarkFields fields, PdfContentWriter content)
    {
        var texts = new string?[_rows.Length];
        var width = _width;

        for (var i = 0; i < texts.Length; i++)
        {
            if (_rows[i] is { IsFilled: true, Element: PdfStampLine line })
            {
                texts[i] = fields.Fill(line.Text, page.Index);
                width = Math.Max(width, _fonts.WidthOf(texts[i]!, StyleOf(line)));
            }
        }

        var isFaded = _stamp.Opacity != PdfOpacity.Opaque;

        // Taken as one object: drawn apart, what overlaps would show through.
        var whole = isFaded && _hasFields ? Write(width, canvas => DrawOn(canvas.On, canvas.Drawn, width, texts)) : null;
        var properties = new PdfDictionary(1);
        properties.Set(PdfName.Type, Pagination);
        _ = content.BeginMarkedContent(Artifact, properties).Save();

        if (isFaded)
        {
            _ = content.UseSharedGraphicsState(_forms.StateOf(_stamp.Opacity));
        }

        MatrixOn(page, width + (2 * _border), _height + (2 * _border)).ApplyTo(content);

        if (whole is not null)
        {
            _ = content.DrawForm(whole);
        }
        else
        {
            DrawOn(new MarkCanvas(_fonts, content, inherits: false), content, width, texts);
        }

        _ = content.Restore().EndMarkedContent();
        _ = content.Finish();
    }

    /// <summary>Gives what takes the stamp, <paramref name="width"/> by <paramref name="height"/> around the origin, to its place on <paramref name="page"/>.</summary>
    private PageMatrix MatrixOn(PdfPage page, double width, double height)
    {
        var place = _stamp.Place;
        var box = place.Area switch
        {
            PdfMarkArea.TrimBox => page.TrimBox,
            PdfMarkArea.MediaBox => page.MediaBox,
            _ => page.CropBox,
        };
        var area = PageMatrix.ToDisplay(box, page.Rotate, page.UserUnit).Apply(box);
        var (sine, cosine) = double.SinCosPi(_stamp.Angle.Value / 180);

        // The upright box that holds the stamp turned, brought within the room its place leaves it where it is larger.
        var (across, up) = (Math.Abs(width * cosine) + Math.Abs(height * sine), Math.Abs(width * sine) + Math.Abs(height * cosine));
        var isAtSide = place.Anchor is not (PdfMarkAnchor.TopCenter or PdfMarkAnchor.Center or PdfMarkAnchor.BottomCenter);
        var isAtEdge = place.Anchor is not (PdfMarkAnchor.MiddleLeft or PdfMarkAnchor.Center or PdfMarkAnchor.MiddleRight);
        var scale = Math.Min(1, Math.Min(Room(area.Width, place.HorizontalOffset, isAtSide) / across, Room(area.Height, place.VerticalOffset, isAtEdge) / up));
        var (halfAcross, halfUp) = (across * scale / 2, up * scale / 2);

        var x = place.Anchor switch
        {
            PdfMarkAnchor.TopLeft or PdfMarkAnchor.MiddleLeft or PdfMarkAnchor.BottomLeft => place.HorizontalOffset + halfAcross,
            PdfMarkAnchor.TopRight or PdfMarkAnchor.MiddleRight or PdfMarkAnchor.BottomRight => area.Width - place.HorizontalOffset - halfAcross,
            _ => (area.Width / 2) + place.HorizontalOffset,
        };
        var y = place.Anchor switch
        {
            PdfMarkAnchor.TopLeft or PdfMarkAnchor.TopCenter or PdfMarkAnchor.TopRight => area.Height - place.VerticalOffset - halfUp,
            PdfMarkAnchor.BottomLeft or PdfMarkAnchor.BottomCenter or PdfMarkAnchor.BottomRight => place.VerticalOffset + halfUp,
            _ => (area.Height / 2) + place.VerticalOffset,
        };

        return new PageMatrix(scale * cosine, scale * sine, -scale * sine, scale * cosine, x, y).Then(PageMatrix.FromDisplay(box, page.Rotate, page.UserUnit));
    }

    /// <summary>
    /// Gives the room a stamp <paramref name="offset"/> away from an edge, or from the middle, has in <paramref name="length"/>: all of
    /// it where the offset leaves none, or takes the stamp past the edge, as its caller asked.
    /// </summary>
    private static double Room(double length, double offset, bool isAtEdge)
    {
        var room = length - (isAtEdge ? Math.Max(offset, 0) : 2 * Math.Abs(offset));
        return room > 0 ? room : length;
    }

    private Row Lay(PdfStampElement element) => element switch
    {
        PdfStampLine line => LayLine(line),
        PdfStampRule rule => new Row(rule, 0, rule.Thickness + (2 * RuleSpacing)),
        PdfStampDrawing drawing => new Row(drawing, drawing.Width, drawing.Height),
    };

    private Row LayLine(PdfStampLine line)
    {
        var style = StyleOf(line);
        var height = style.Size * PdfTextBlockOptions.Default.LineSpacing;

        if (MarkFields.Holds(line.Text))
        {
            return new Row(line, 0, height, IsFilled: true);
        }

        // Its braces are written twice.
        var text = string.Concat(line.Text.ReadParts().Select(static part => ((StampTextLiteral)part).Text));
        return new Row(line, _fonts.WidthOf(text, style), height, text);
    }

    private PdfTextStyle StyleOf(PdfStampLine line) => line.Style ?? _stamp.Style;

    /// <summary>Writes a form of what <paramref name="draw"/> draws of the stamp, <paramref name="width"/> wide within its frame.</summary>
    private PdfFormReference Write(double width, Action<(MarkCanvas On, PdfContentWriter Drawn)> draw)
    {
        // Letters may reach past their line: what is past the form's box is not shown.
        var (across, up) = ((width / 2) + _border + _reach + 1, (_height / 2) + _border + _reach + 1);
        var form = new PdfFormWriter(new PdfRectangle(-across, -up, across, up));

        if (_stamp.Opacity != PdfOpacity.Opaque)
        {
            _ = form.AsTransparencyGroup();
        }

        draw((new MarkCanvas(_fonts, form.Content, inherits: true), form.Content));
        return _forms.Write(form);
    }

    /// <summary>Draws the stamp, <paramref name="width"/> wide within its frame, its fields filled with <paramref name="texts"/>.</summary>
    private void DrawOn(MarkCanvas canvas, PdfContentWriter content, double width, string?[] texts)
    {
        if (_hasFields)
        {
            DrawBox(content, width);
        }

        if (_fixed is not null)
        {
            _ = content.DrawForm(_fixed);
        }

        var top = _height / 2;

        for (var i = 0; i < _rows.Length; i++)
        {
            top -= _rows[i].Height;

            if (texts[i] is { } text)
            {
                canvas.DrawCentered(text, 0, top, _rows[i].Height, StyleOf((PdfStampLine)_rows[i].Element));
            }
        }
    }

    /// <summary>Draws what every page shows alike, but what is as wide as the stamp.</summary>
    private void DrawFixed(MarkCanvas canvas, PdfContentWriter content)
    {
        var top = _height / 2;

        foreach (var row in _rows)
        {
            top -= row.Height;

            switch (row.Element)
            {
                case PdfStampLine line when row.Text is { } text:
                    canvas.DrawCentered(text, 0, top, row.Height, StyleOf(line));
                    break;
                case PdfStampDrawing drawing:
                    _ = content.Save().Transform(1, 0, 0, 1, -row.Width / 2, top).DrawForm(_forms.FormOf(drawing, _fonts)).Restore();
                    break;
            }
        }
    }

    /// <summary>Draws the frame, then the rules, across a stamp <paramref name="width"/> wide within its frame.</summary>
    private void DrawBox(PdfContentWriter content, double width)
    {
        if (_stamp.Frame is PdfLineFrame frame)
        {
            var (right, top) = ((width / 2) + _border, (_height / 2) + _border);
            _ = content.Save();

            if (frame.Fill is { } fill)
            {
                _ = content.SetFillColor(fill);
                Outline(content, frame.Corners, right, top, Radius);
                _ = content.Fill();
            }

            _ = content.SetStrokeColor(frame.Color).SetLineWidth(FrameLine);
            Outline(content, frame.Corners, right - (FrameLine / 2), top - (FrameLine / 2), Radius);

            if (frame.Lines == PdfFrameLines.Two)
            {
                const double Within = FrameLine + FrameGap;
                Outline(content, frame.Corners, right - (FrameLine / 2) - Within, top - (FrameLine / 2) - Within, Radius - Within);
            }

            _ = content.Stroke().Restore();
        }

        var bottom = _height / 2;

        foreach (var row in _rows)
        {
            bottom -= row.Height;

            if (row.Element is PdfStampRule rule)
            {
                _ = content.Save().SetFillColor(rule.Color).Rectangle(-width / 2, bottom + RuleSpacing, width, rule.Thickness).Fill().Restore();
            }
        }
    }

    /// <summary>Adds to the path a rectangle around the origin, as far as <paramref name="right"/> and <paramref name="top"/>.</summary>
    private static void Outline(PdfContentWriter content, PdfFrameCorners corners, double right, double top, double radius)
    {
        if (corners == PdfFrameCorners.Squared)
        {
            _ = content.Rectangle(-right, -top, 2 * right, 2 * top);
            return;
        }

        radius = Math.Min(radius, Math.Min(right, top));
        var bend = radius * (1 - Bend);
        _ = content
            .MoveTo(-right + radius, -top)
            .LineTo(right - radius, -top).CurveTo(right - bend, -top, right, -top + bend, right, -top + radius)
            .LineTo(right, top - radius).CurveTo(right, top - bend, right - bend, top, right - radius, top)
            .LineTo(-right + radius, top).CurveTo(-right + bend, top, -right, top - bend, -right, top - radius)
            .LineTo(-right, -top + radius).CurveTo(-right, -top + bend, -right + bend, -top, -right + radius, -top)
            .ClosePath();
    }

    /// <summary>Gives the room the lines of <paramref name="frame"/> take on each side.</summary>
    private static double LinesOf(PdfLineFrame frame) => frame.Lines == PdfFrameLines.Two ? (2 * FrameLine) + FrameGap : FrameLine;

    /// <summary>What an element takes of its stamp.</summary>
    /// <param name="Element">The element.</param>
    /// <param name="Width">How wide it is; 0 where a page says, or where it is as wide as the stamp.</param>
    /// <param name="Height">How high it is.</param>
    /// <param name="Text">What a line without fields says.</param>
    /// <param name="IsFilled">Whether it is a line whose fields each page fills.</param>
    private readonly record struct Row(PdfStampElement Element, double Width, double Height, string? Text = null, bool IsFilled = false);
}
