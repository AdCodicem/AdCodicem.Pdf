using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A stamp as one save draws it, around the middle of its box: what every page shows alike, in a form written once, and on each page
/// the lines whose fields it fills, with the frame and the rules where these change how wide it is. A stamp that holds a page or an
/// image as large as each page lets it (<see cref="PdfFittedStampSize"/>) is laid out for each, its drawings alone written once.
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

    /// <summary>What the stamp takes, but for the fields each page fills and what is as large as it.</summary>
    private readonly Laid _laid;

    /// <summary>The room the frame takes on each side, its lines and its padding.</summary>
    private readonly double _border;

    /// <summary>How far past their lines letters may reach, at most.</summary>
    private readonly double _reach;

    /// <summary>Whether something in it is as large as each page lets it.</summary>
    private readonly bool _isFitted;

    /// <summary>Whether its frame and its rules are drawn on each page: how large they are is known there.</summary>
    private readonly bool _isSizedByPage;
    private readonly PdfFormReference? _fixed;

    /// <summary>Lays <paramref name="stamp"/>, and writes what every page shows of it.</summary>
    /// <param name="stamp">The stamp.</param>
    /// <param name="brought">The form each of its pages and images became, in their order.</param>
    /// <param name="fonts">The fonts it is drawn with.</param>
    /// <param name="forms">What writes its forms.</param>
    public StampLayout(PdfStamp stamp, PageForm[] brought, MarkFonts fonts, MarkForms forms)
    {
        (_stamp, _fonts, _forms) = (stamp, fonts, forms);
        var rows = new Row[stamp.Elements.Count];
        var next = 0;
        var hasFields = false;

        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i] = Lay(stamp.Elements[i], brought, ref next);
            hasFields |= row.IsFilled;
            _isFitted |= row.IsFitted;
            _reach = Math.Max(_reach, stamp.Elements[i] is PdfStampLine ? row.Height : 0);
        }

        _laid = Laid.Of(rows);
        _isSizedByPage = hasFields || _isFitted;

        _border = stamp.Frame switch
        {
            PdfNoFrame => 0,
            PdfLineFrame frame => frame.Padding + LinesOf(frame),
        };

        // Without fields, all of it; with fields, what is as wide whatever they say, where there is any.
        if (!_isSizedByPage || (!_isFitted && Array.Exists(rows, static row => row is { IsFilled: false, Element: not PdfStampRule })))
        {
            _fixed = Write(_laid, canvas =>
            {
                if (!_isSizedByPage)
                {
                    DrawBox(canvas.Drawn, _laid);
                }

                DrawFixed(canvas.On, canvas.Drawn, _laid);
            });
        }
    }

    /// <summary>Draws the stamp on <paramref name="page"/>, as an artifact: what assistive technology passes over, and no part of what the document says.</summary>
    /// <param name="page">The page, as the save leaves it.</param>
    /// <param name="fields">What fills the fields.</param>
    /// <param name="content">What writes the content put around the page's.</param>
    public void Draw(PdfPage page, MarkFields fields, PdfContentWriter content)
    {
        var laid = _isFitted ? _laid.FittedTo(page, _stamp.Angle) : _laid;
        var texts = new string?[laid.Rows.Length];

        for (var i = 0; i < texts.Length; i++)
        {
            if (laid.Rows[i] is { IsFilled: true, Element: PdfStampLine line })
            {
                texts[i] = fields.Fill(line.Text, page.Index);
                laid = laid with { Width = Math.Max(laid.Width, _fonts.WidthOf(texts[i]!, StyleOf(line))) };
            }
        }

        var isFaded = _stamp.Opacity != PdfOpacity.Opaque;

        // Taken as one object: drawn apart, what overlaps would show through.
        var whole = isFaded && _isSizedByPage ? Write(laid, canvas => DrawOn(canvas.On, canvas.Drawn, laid, texts)) : null;
        var properties = new PdfDictionary(1);
        properties.Set(PdfName.Type, Pagination);
        _ = content.BeginMarkedContent(Artifact, properties).Save();

        if (isFaded)
        {
            _ = content.UseSharedGraphicsState(_forms.StateOf(_stamp.Opacity));
        }

        MatrixOn(page, laid.Width + (2 * _border), laid.Height + (2 * _border)).ApplyTo(content);

        if (whole is not null)
        {
            _ = content.DrawForm(whole);
        }
        else
        {
            DrawOn(new MarkCanvas(_fonts, content, inherits: false), content, laid, texts);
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
        var (across, up) = Turned(width, height, _stamp.Angle);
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

    /// <summary>Gives the size of the upright box that holds one of <paramref name="width"/> by <paramref name="height"/> turned by <paramref name="angle"/>.</summary>
    private static (double Across, double Up) Turned(double width, double height, PdfMarkAngle angle)
    {
        var (sine, cosine) = double.SinCosPi(angle.Value / 180);
        return (Math.Abs(width * cosine) + Math.Abs(height * sine), Math.Abs(width * sine) + Math.Abs(height * cosine));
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

    private Row Lay(PdfStampElement element, PageForm[] brought, ref int next) => element switch
    {
        PdfStampLine line => LayLine(line),
        PdfStampRule rule => new Row(rule, 0, rule.Thickness + (2 * RuleSpacing)),
        PdfStampDrawing drawing => new Row(drawing, drawing.Width, drawing.Height, Form: _forms.FormOf(drawing, _fonts)),
        PdfStampPage page => LayForm(page, page.Size, brought[next++]),
        PdfStampImage image => LayForm(image, image.Size, brought[next++]),
    };

    /// <summary>Lays a page or an image: what is as large as the page takes its room there (<see cref="Laid.FittedTo"/>).</summary>
    private static Row LayForm(PdfStampElement element, PdfStampSize size, PageForm form) =>
        size is PdfFittedStampSize ? new Row(element, 0, 0, Fitted: form) : new Row(element, 0, 0).With(form, form.ScaleAt(size, 0, 0));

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

    /// <summary>Writes a form of what <paramref name="draw"/> draws of the stamp, laid as <paramref name="laid"/> says.</summary>
    private PdfFormReference Write(Laid laid, Action<(MarkCanvas On, PdfContentWriter Drawn)> draw)
    {
        // Letters may reach past their line: what is past the form's box is not shown.
        var (across, up) = ((laid.Width / 2) + _border + _reach + 1, (laid.Height / 2) + _border + _reach + 1);
        var form = new PdfFormWriter(new PdfRectangle(-across, -up, across, up));

        if (_stamp.Opacity != PdfOpacity.Opaque)
        {
            _ = form.AsTransparencyGroup();
        }

        draw((new MarkCanvas(_fonts, form.Content, inherits: true), form.Content));
        return _forms.Write(form);
    }

    /// <summary>Draws the stamp, laid as <paramref name="laid"/> says, its fields filled with <paramref name="texts"/>.</summary>
    private void DrawOn(MarkCanvas canvas, PdfContentWriter content, Laid laid, string?[] texts)
    {
        if (_isSizedByPage)
        {
            DrawBox(content, laid);
        }

        if (_fixed is not null)
        {
            _ = content.DrawForm(_fixed);
        }
        else if (_isFitted)
        {
            DrawFixed(canvas, content, laid);
        }

        var top = laid.Height / 2;

        for (var i = 0; i < laid.Rows.Length; i++)
        {
            top -= laid.Rows[i].Height;

            if (texts[i] is { } text)
            {
                canvas.DrawCentered(text, 0, top, laid.Rows[i].Height, StyleOf((PdfStampLine)laid.Rows[i].Element));
            }
        }
    }

    /// <summary>Draws what no page fills, but what is as wide as the stamp.</summary>
    private void DrawFixed(MarkCanvas canvas, PdfContentWriter content, Laid laid)
    {
        var top = laid.Height / 2;

        foreach (var row in laid.Rows)
        {
            top -= row.Height;

            if (row is { Element: PdfStampLine line, Text: { } text })
            {
                canvas.DrawCentered(text, 0, top, row.Height, StyleOf(line));
            }
            else if (row.Form is { } form)
            {
                _ = content.Save().Transform(row.Scale, 0, 0, row.Scale, -row.Width / 2, top).DrawForm(form).Restore();
            }
        }
    }

    /// <summary>Draws the frame, then the rules, across a stamp laid as <paramref name="laid"/> says.</summary>
    private void DrawBox(PdfContentWriter content, Laid laid)
    {
        if (_stamp.Frame is PdfLineFrame frame)
        {
            var (right, top) = ((laid.Width / 2) + _border, (laid.Height / 2) + _border);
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

        var bottom = laid.Height / 2;

        foreach (var row in laid.Rows)
        {
            bottom -= row.Height;

            if (row.Element is PdfStampRule rule)
            {
                _ = content.Save().SetFillColor(rule.Color).Rectangle(-laid.Width / 2, bottom + RuleSpacing, laid.Width, rule.Thickness).Fill().Restore();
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
    /// <param name="Form">What a drawing, a page or an image draws; null where that is nothing.</param>
    /// <param name="Scale">What the form is scaled by.</param>
    /// <param name="Fitted">The page or the image, where it is as large as each page lets it.</param>
    private readonly record struct Row(
        PdfStampElement Element, double Width, double Height, string? Text = null, bool IsFilled = false, PdfFormReference? Form = null, double Scale = 1, PageForm? Fitted = null)
    {
        /// <summary>Gets whether each page says how large it is.</summary>
        public bool IsFitted => Fitted is not null;

        /// <summary>Gives the row of <paramref name="form"/> scaled by <paramref name="scale"/>, of nothing where that is 0.</summary>
        public Row With(PageForm form, double scale) =>
            this with { Width = form.Width * scale, Height = form.Height * scale, Form = scale > 0 ? form.Target : null, Scale = scale };
    }

    /// <summary>What a stamp takes within its frame.</summary>
    /// <param name="Rows">What each element takes.</param>
    /// <param name="Width">The width of the widest.</param>
    /// <param name="Height">The height of them all.</param>
    private readonly record struct Laid(Row[] Rows, double Width, double Height)
    {
        /// <summary>Stacks <paramref name="rows"/>.</summary>
        public static Laid Of(Row[] rows)
        {
            var (width, height) = (0d, 0d);

            foreach (var row in rows)
            {
                (width, height) = (Math.Max(width, row.Width), height + row.Height);
            }

            return new Laid(rows, width, height);
        }

        /// <summary>Gives what it takes on <paramref name="page"/>, whose visible part some of its rows fill once turned by <paramref name="angle"/>.</summary>
        public Laid FittedTo(PdfPage page, PdfMarkAngle angle)
        {
            var visible = PageMatrix.ToDisplay(page.CropBox, page.Rotate, page.UserUnit).Apply(page.CropBox);
            return Of(Array.ConvertAll(Rows, row => row.Fitted is { } form ? row.With(form, ScaleOf(form)) : row));

            double ScaleOf(PageForm form)
            {
                var (across, up) = Turned(form.Width, form.Height, angle);
                return (form with { Width = across, Height = up }).ScaleAt(PdfStampSize.FitPage, visible.Width, visible.Height);
            }
        }
    }
}
