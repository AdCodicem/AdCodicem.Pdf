using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A stamp as one save draws it, around the middle of its box: what every page shows alike, in a form written once, and on each page
/// the lines whose fields it fills, with the frame and the rules where these change how wide it is, and the drawings that know the page. A stamp that holds a page or an
/// image as large as each page lets it (<see cref="PdfFittedStampSize"/>) is laid out for each, its drawings alone written once.
/// </summary>
internal sealed class StampLayout : IMarkLayout
{
    /// <summary>The room above a rule, and under it.</summary>
    private const double RuleSpacing = 3;

    /// <summary>How far past its line a letter may reach, for its height: an accent over a capital, a tail, a slant.</summary>
    private const double Overhang = 0.25;

    private readonly StampLook _stamp;
    private readonly MarkFonts _fonts;
    private readonly MarkForms _forms;

    /// <summary>What says to assistive technology, and to the tools that extract or remove marks, what the stamp is.</summary>
    private readonly PdfDictionary _artifact;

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

    /// <summary>Whether something in it is drawn for each page, whatever its size.</summary>
    private readonly bool _isDrawnByPage;

    /// <summary>Whether something in it is drawn by the caller, for each page or once.</summary>
    private readonly bool _hasDrawing;
    private readonly PdfFormReference? _fixed;

    /// <summary>Lays <paramref name="stamp"/>, and writes what every page shows of it.</summary>
    /// <param name="stamp">What is drawn.</param>
    /// <param name="brought">The form each of its pages and images became, in their order.</param>
    /// <param name="fonts">The fonts it is drawn with.</param>
    /// <param name="forms">What writes its forms.</param>
    /// <param name="judge">What judges what its drawings draw by what the document claims.</param>
    public StampLayout(StampLook stamp, PageForm[] brought, MarkFonts fonts, MarkForms forms, ClaimJudge judge)
    {
        (_stamp, _fonts, _forms) = (stamp, fonts, forms);
        var rows = new Row[stamp.Parts.Count];
        var next = 0;
        var hasFields = false;

        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i] = Lay(stamp.Parts[i], stamp.Style, brought, ref next, fonts.WidthOf);

            if (row.Element is PdfStampDrawing drawing)
            {
                rows[i] = row with { Form = forms.FormOf(drawing, fonts, judge) };
            }

            hasFields |= row.IsFilled;
            _isFitted |= row.IsFitted;
            _isDrawnByPage |= row.IsDrawnByPage;
            _hasDrawing |= row.IsDrawing;
            _reach = Math.Max(_reach, stamp.Parts[i] is PdfStampLine ? row.Height : 0);
        }

        _laid = Laid.Of(rows);
        _isSizedByPage = hasFields || _isFitted;
        _artifact = MarkArtifact.Of(stamp, _isFitted, forms.Version);

        _border = FrameDrawing.BorderOf(stamp.Frame);

        // Without fields, all of it but what each page draws; with fields, what is as wide whatever they say; where there is any.
        if (_isSizedByPage
            ? !_isFitted && Array.Exists(rows, static row => row is { IsFilled: false, IsDrawnByPage: false, Element: not PdfStampRule })
            : stamp.Frame is PdfLineFrame || Array.Exists(rows, static row => !row.IsDrawnByPage))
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

    /// <inheritdoc/>
    public double Draw(PdfPage page, IMarkFields fields, MarkRole role, ClaimJudge judge, PdfContentWriter content) => Draw(page, fields, PiecePlace.None, role, judge, content);

    /// <summary>Draws it on <paramref name="page"/>, whose place in a piece <paramref name="piece"/> is.</summary>
    /// <returns>As <see cref="IMarkLayout.Draw"/>.</returns>
    public double Draw(PdfPage page, IMarkFields fields, PiecePlace piece, MarkRole role, ClaimJudge judge, PdfContentWriter content)
    {
        var (laid, texts) = _laid.On(page, _stamp, fields, piece, _fonts.WidthOf);
        var drawings = _isDrawnByPage ? new Drawings(fields.PageOf(page.Index), piece, judge) : null;
        var isFaded = _stamp.Opacity != PdfOpacity.Opaque;

        // Taken as one object: drawn apart, what overlaps would show through.
        var whole = isFaded && (_isSizedByPage || _isDrawnByPage) ? Write(laid, canvas => DrawOn(canvas.On, canvas.Drawn, laid, texts, drawings, inherits: true)) : null;
        _forms.Begin(content, role, _artifact, _stamp.Opacity);

        var (place, scale) = MatrixOn(page, _stamp.Place, _stamp.Angle, laid.Width + (2 * _border), laid.Height + (2 * _border));
        place.ApplyTo(content);

        if (whole is not null)
        {
            _ = content.DrawForm(whole);
        }
        else
        {
            DrawOn(new MarkCanvas(_fonts, content, inherits: false, ClaimJudge.None), content, laid, texts, drawings, inherits: false);
        }

        MarkForms.End(content, role);
        _ = content.Finish();
        return _hasDrawing ? scale : 1;
    }

    /// <summary>
    /// Gives the upright box <paramref name="stamp"/> takes on <paramref name="page"/>, in the page's coordinates, with the room its letters may take
    /// past their lines, and what its drawing is scaled by to fit there, as <see cref="Draw(PdfPage, IMarkFields, MarkRole, ClaimJudge, PdfContentWriter)"/> does.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="stamp">The stamp.</param>
    /// <param name="brought">The form each of its pages and images became, in their order.</param>
    /// <param name="fields">What fills the fields.</param>
    /// <param name="widthOf">Gives how wide a text is on one line.</param>
    public static (PdfRectangle Box, double Scale) BoxOn(PdfPage page, StampLook stamp, PageForm[] brought, IMarkFields fields, Func<string, PdfTextStyle, double> widthOf)
    {
        var next = 0;
        var rows = new Row[stamp.Parts.Count];
        var reach = 0d;

        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = Lay(stamp.Parts[i], stamp.Style, brought, ref next, widthOf);
            reach = Math.Max(reach, stamp.Parts[i] is PdfStampLine ? rows[i].Height * Overhang : 0);
        }

        var (laid, _) = Laid.Of(rows).On(page, stamp, fields, PiecePlace.None, widthOf);
        var border = FrameDrawing.BorderOf(stamp.Frame);
        var (across, up) = ((laid.Width / 2) + border, (laid.Height / 2) + border);
        var (matrix, scale) = MatrixOn(page, stamp.Place, stamp.Angle, 2 * across, 2 * up);

        // What a frame leaves of the room around the lines is enough; a point is what a stroke at the edge may be smoothed over.
        var past = Math.Max(1, reach - border);
        (across, up) = (across + past, up + past);
        return (
            matrix.BoundsOf(new PdfRectangle(-across, -up, across, up)),
            Array.Exists(rows, static row => row.IsDrawing) ? scale : 1);
    }

    /// <summary>
    /// Gives what takes a mark, <paramref name="width"/> by <paramref name="height"/> around the origin, turned by <paramref name="angle"/>, to
    /// its <paramref name="place"/> on <paramref name="page"/>, and what that scales it by, 1 at most, to fit there.
    /// </summary>
    internal static (PageMatrix Matrix, double Scale) MatrixOn(PdfPage page, PdfMarkPlace place, PdfMarkAngle angle, double width, double height)
    {
        var box = place.Area switch
        {
            PdfMarkArea.TrimBox => page.TrimBox,
            PdfMarkArea.MediaBox => page.MediaBox,
            _ => page.CropBox,
        };
        var area = PageMatrix.ToDisplay(box, page.Rotate, page.UserUnit).Apply(box);
        var (sine, cosine) = double.SinCosPi(angle.Value / 180);

        // The upright box that holds the stamp turned, brought within the room its place leaves it where it is larger.
        var (across, up) = Turned(width, height, angle);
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

        return (new PageMatrix(scale * cosine, scale * sine, -scale * sine, scale * cosine, x, y).Then(PageMatrix.FromDisplay(box, page.Rotate, page.UserUnit)), scale);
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
    internal static double Room(double length, double offset, bool isAtEdge)
    {
        var room = length - (isAtEdge ? Math.Max(offset, 0) : 2 * Math.Abs(offset));
        return room > 0 ? room : length;
    }

    /// <summary>Lays one part of a stamp whose lines look as <paramref name="style"/> says, but for what a drawing draws.</summary>
    private static Row Lay(StampPart part, PdfTextStyle style, PageForm[] brought, ref int next, Func<string, PdfTextStyle, double> widthOf) => part switch
    {
        PdfStampLine line => LayLine(line, line.Style ?? style, widthOf),
        PdfStampRule rule => new Row(rule, 0, rule.Thickness + (2 * RuleSpacing)),
        PdfStampDrawing drawing => new Row(drawing, drawing.Width, drawing.Height),
        PdfStampPerPageDrawing drawing => new Row(drawing, drawing.Width, drawing.Height),
        PdfExhibitDrawing drawing => new Row(drawing, drawing.Width, drawing.Height),
        PdfStampPage page => LayForm(page, page.Size, brought[next++]),
        PdfStampImage image => LayForm(image, image.Size, brought[next++]),
        null => throw new System.Diagnostics.UnreachableException("A stamp holds no null."),
    };

    /// <summary>Lays a page or an image: what is as large as the page takes its room there (<see cref="Laid.FittedTo"/>).</summary>
    private static Row LayForm(PdfStampElement element, PdfStampSize size, PageForm form) =>
        size is PdfFittedStampSize ? new Row(element, 0, 0, Fitted: form) : new Row(element, 0, 0).With(form, form.ScaleAt(size, 0, 0));

    private static Row LayLine(PdfStampLine line, PdfTextStyle style, Func<string, PdfTextStyle, double> widthOf)
    {
        var height = style.Size * PdfTextBlockOptions.Default.LineSpacing;

        return MarkFields.Constant(line.Text) is { } text
            ? new Row(line, widthOf(text, style), height, text)
            : new Row(line, 0, height, IsFilled: true);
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

        draw((new MarkCanvas(_fonts, form.Content, inherits: true, ClaimJudge.None), form.Content));
        return _forms.Write(form);
    }

    /// <summary>Draws the stamp, laid as <paramref name="laid"/> says, its fields filled with <paramref name="texts"/>, and what <paramref name="drawings"/> has it draw for the page.</summary>
    private void DrawOn(MarkCanvas canvas, PdfContentWriter content, Laid laid, string?[] texts, Drawings? drawings, bool inherits)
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
                canvas.DrawCentered(text, 0, top, laid.Rows[i].Height, StyleOf((PdfStampLine)laid.Rows[i].Element.Value!));
            }

            drawings?.Draw(laid.Rows[i], top, content, _fonts, inherits);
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
            FrameDrawing.Draw(content, frame, (laid.Width / 2) + _border, (laid.Height / 2) + _border);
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

    /// <summary>What draws the rows each page draws, on one page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="piece">Its place in a piece.</param>
    /// <param name="judge">What judges what they draw by what the document claims.</param>
    private sealed class Drawings(PdfMarkPage page, PiecePlace piece, ClaimJudge judge)
    {
        /// <summary>Draws <paramref name="row"/> where it is such a one, in the middle of its stamp, from <paramref name="bottom"/>.</summary>
        public void Draw(Row row, double bottom, PdfContentWriter content, MarkFonts fonts, bool inherits)
        {
            Action<IPdfCanvas>? draw = row.Element switch
            {
                PdfStampPerPageDrawing drawing => canvas => drawing.Draw(canvas, page),
                PdfExhibitDrawing drawing when piece is PiecePlace.Page own =>
                    canvas => drawing.Draw(canvas, new PdfExhibitPage(page.Number, page.Count, page.Label, own.Piece, own.Place, own.Count)),
                PdfExhibitDrawing or PdfStampLine or PdfStampRule or PdfStampDrawing or PdfStampPage or PdfStampImage or null => null,
            };

            if (draw is not null)
            {
                MarkCanvas.DrawIn(content, -row.Width / 2, bottom, row.Width, row.Height, draw, fonts, inherits, judge);
            }
        }
    }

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
        StampPart Element, double Width, double Height, string? Text = null, bool IsFilled = false, PdfFormReference? Form = null, double Scale = 1, PageForm? Fitted = null)
    {
        /// <summary>Gets whether each page says how large it is.</summary>
        public bool IsFitted => Fitted is not null;

        /// <summary>Gets whether it is drawn for each page.</summary>
        public bool IsDrawnByPage => Element is PdfStampPerPageDrawing or PdfExhibitDrawing;

        /// <summary>Gets whether the caller draws it.</summary>
        public bool IsDrawing => IsDrawnByPage || Element is PdfStampDrawing;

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

        /// <summary>Gives what it takes on <paramref name="page"/>, and what its lines whose fields <paramref name="fields"/> fills say there; null for the other rows.</summary>
        public (Laid Laid, string?[] Texts) On(PdfPage page, StampLook stamp, IMarkFields fields, PiecePlace piece, Func<string, PdfTextStyle, double> widthOf)
        {
            var laid = Array.Exists(Rows, static row => row.IsFitted) ? FittedTo(page, stamp.Angle) : this;
            var texts = new string?[laid.Rows.Length];

            for (var i = 0; i < texts.Length; i++)
            {
                if (laid.Rows[i] is { IsFilled: true, Element: PdfStampLine line })
                {
                    texts[i] = fields.Fill(line.Text, page.Index, piece);
                    laid = laid with { Width = Math.Max(laid.Width, widthOf(texts[i]!, line.Style ?? stamp.Style)) };
                }
            }

            return (laid, texts);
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
