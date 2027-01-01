using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Drafts the annotations drawn with a line: their geometry, given to <see cref="ShapeDrawing"/>, and the entries that say it.</summary>
internal static class ShapeDrafts
{
    /// <summary>Drafts a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="judge">What judges what is drawn by what the document claims.</param>
    /// <param name="fonts">What measures the caption of a line.</param>
    /// <param name="rotation">How far the page is shown turned, for a caption to read upright.</param>
    public static AnnotationDraft Of(PdfShape shape, ClaimJudge judge, AnnotationFonts fonts, PdfPageRotation rotation)
    {
        var (subtype, noun) = shape switch
        {
            PdfSquare => (PdfAnnotationSubtype.Square, "a square annotation"),
            PdfCircle => (PdfAnnotationSubtype.Circle, "a circle annotation"),
            PdfLine => (PdfAnnotationSubtype.Line, "a line annotation"),
            PdfPolygon => (PdfAnnotationSubtype.Polygon, "a polygon annotation"),
            PdfPolyline => (PdfAnnotationSubtype.PolyLine, "a polyline annotation"),
            PdfInk => (PdfAnnotationSubtype.Ink, "an ink annotation"),
        };

        if (shape is PdfPolygon or PdfPolyline)
        {
            judge.Newer("a polygon or a polyline, kinds PDF 1.5 brought", "draw it as lines or as ink");
        }

        var pen = PenOf(shape);
        var figure = FigureOf(shape, pen, fonts, rotation);
        var area = shape switch
        {
            PdfSquare square => square.Area,
            PdfCircle circle => circle.Area,
            PdfLine or PdfPolygon or PdfPolyline or PdfInk => ShapeDrawing.BoundsOf(figure, pen.Width),
        };

        return new AnnotationDraft(subtype, area, AppearanceOf(figure, pen, area, shape.Opacity, judge))
        {
            Entries = EntriesOf(shape, figure, pen, area),
            Need = NeedOf(shape, figure, noun),
        };
    }

    /// <summary>Gives what a figure looks like, from its geometry and its pen alone.</summary>
    /// <param name="figure">The figure.</param>
    /// <param name="pen">What it is drawn with.</param>
    /// <param name="box">The form's box, past which nothing shows: the annotation's <c>/Rect</c>.</param>
    /// <param name="opacity">How much it hides of what is behind it.</param>
    /// <param name="judge">What judges what is drawn by what the document claims.</param>
    /// <param name="isAtOrigin">Whether the box of a form drawn already is at the origin, its drawing moved there, rather than where it is on the page.</param>
    public static AnnotationAppearance AppearanceOf(ShapeFigure figure, ShapePen pen, PdfRectangle box, PdfOpacity opacity, ClaimJudge judge, bool isAtOrigin = false)
    {
        if (figure is ShapeFigure.Line { Caption: { } caption } line)
        {
            // The save judges it again as it draws it: what it would refuse, a number no reader holds included, is refused before the first edit.
            ShapeDrawing.Draw(new PdfFormWriter(box) { Judge = judge }.Content, line, pen);
            judge.Text(caption.Style, "the line's caption");

            return new AnnotationAppearance.Saved(box, canvas =>
            {
                ShapeDrawing.Draw(canvas.Content, line, pen);
                caption.Draw(canvas, line, pen.Width);
            })
            {
                Opacity = opacity,
            };
        }

        var form = new PdfFormWriter(isAtOrigin ? new PdfRectangle(0, 0, box.Width, box.Height) : box) { Judge = judge };

        if (opacity != PdfOpacity.Opaque)
        {
            _ = form.AsTransparencyGroup();
        }

        if (isAtOrigin)
        {
            _ = form.Content.Transform(1, 0, 0, 1, -box.Left, -box.Bottom);
        }

        ShapeDrawing.Draw(form.Content, figure, pen);
        return new AnnotationAppearance.Drawn(form.Finish()) { Opacity = opacity };
    }

    private static ShapePen PenOf(PdfShape shape) => shape switch
    {
        PdfFilledShape filled => new ShapePen(shape.LineWidth, shape.Color, filled.Fill, filled.LineStyle switch
        {
            PdfSolidLine => [],
            PdfDashedLine dashed => [dashed.On, dashed.Off],
        }),
        PdfInk => new ShapePen(shape.LineWidth, shape.Color, null, []),
    };

    private static ShapeFigure FigureOf(PdfShape shape, ShapePen pen, AnnotationFonts fonts, PdfPageRotation rotation) => shape switch
    {
        PdfSquare square => new ShapeFigure.Square(ShapeFigure.Within(square.Area, pen.Width)),
        PdfCircle circle => new ShapeFigure.Circle(ShapeFigure.Within(circle.Area, pen.Width)),
        PdfPolygon polygon => new ShapeFigure.Polygon(ShapeFigure.Written(polygon.Points)),
        PdfPolyline polyline => new ShapeFigure.Polyline(ShapeFigure.Written(polyline.Points), polyline.StartEnding, polyline.EndEnding),
        PdfInk ink => new ShapeFigure.Ink(ink.Strokes),
        PdfLine line => FigureOf(line, pen, fonts, rotation),
    };

    private static ShapeFigure.Line FigureOf(PdfLine line, ShapePen pen, AnnotationFonts fonts, PdfPageRotation rotation)
    {
        var figure = new ShapeFigure.Line(ContentNumber.Written(line.Start), ContentNumber.Written(line.End), line.StartEnding, line.EndEnding) { LeaderLength = line.LeaderLength };
        return line is { IsCaptioned: true, Contents: { } text } && !string.IsNullOrWhiteSpace(text) ? Captioned(figure, text, line.Color, pen, fonts, rotation, isBeside: false) : figure;
    }

    /// <summary>Gives <paramref name="line"/> with <paramref name="text"/> along it, upright on a page shown turned by <paramref name="rotation"/>; beside it where asked, or where it has no room.</summary>
    internal static ShapeFigure.Line Captioned(ShapeFigure.Line line, string text, PdfColor color, ShapePen pen, AnnotationFonts fonts, PdfPageRotation rotation, bool isBeside)
    {
        var style = LineCaption.StyleOf(color);
        return line with { Caption = LineCaption.In(text, style, fonts.WidthOf(text, style), ShapeDrawing.RoomOf(line, pen.Width), rotation, isBeside) };
    }

    /// <summary>Gives the version a shape needs, and what needs it: its kind, or the newest of its entries (ISO 32000-1, tables 164, 175 to 178).</summary>
    private static (int Version, string Cause) NeedOf(PdfShape shape, ShapeFigure figure, string noun)
    {
        var need = (Version: shape is PdfPolygon or PdfPolyline ? 15 : 13, Cause: noun);

        if (shape.Opacity != PdfOpacity.Opaque)
        {
            Raise(14, "the opacity of a shape");
        }

        if (shape is PdfFilledShape { Fill: not null })
        {
            Raise(14, "the color inside a shape");
        }

        switch (shape)
        {
            case PdfPolygon or PdfInk:
                break;
            case PdfSquare square:
                Inset(square.Area);
                break;
            case PdfCircle circle:
                Inset(circle.Area);
                break;
            case PdfPolyline polyline:
                Raise(Math.Max(VersionOf(polyline.StartEnding), VersionOf(polyline.EndEnding)), "what a line is ended with");
                break;
            case PdfLine line:
                Raise(Math.Max(VersionOf(line.StartEnding), VersionOf(line.EndEnding)), "what a line is ended with");

                if (line.LeaderLength != 0)
                {
                    Raise(16, "the lines that lead to a line");
                }

                if (figure is ShapeFigure.Line { Caption: { } caption })
                {
                    Raise(caption.IsInline ? 16 : 17, "the caption of a line");
                }

                break;
        }

        return need;

        void Inset(PdfRectangle area)
        {
            if (IsInset(area, shape.LineWidth))
            {
                Raise(15, "how far a shape is within its rectangle");
            }
        }

        void Raise(int version, string cause)
        {
            if (version > need.Version)
            {
                need = (version, cause);
            }
        }
    }

    /// <summary>Gives whether <c>/RD</c> says that the middle of the line is within the rectangle: it may not take a side whole.</summary>
    private static bool IsInset(PdfRectangle area, double width) => width < area.Width && width < area.Height;

    private static int VersionOf(PdfLineEnding ending) => ending.Value switch
    {
        "None" => 0,
        "Butt" or "ROpenArrow" or "RClosedArrow" => 15,
        "Slash" => 16,
        _ => 14,
    };

    private static PdfDictionary EntriesOf(PdfShape shape, ShapeFigure figure, ShapePen pen, PdfRectangle area)
    {
        var entries = new PdfDictionary(6);
        entries.Set(ShapeKeys.BS, BorderOf(pen));

        if (pen.Fill is { } fill)
        {
            entries.Set(ShapeKeys.IC, AnnotationWriter.ComponentsOf(fill));
        }

        switch (shape)
        {
            case PdfSquare or PdfCircle:
                if (IsInset(area, pen.Width))
                {
                    var inset = PdfPageCollection.Number(pen.Width / 2);
                    entries.Set(ShapeKeys.RD, new PdfArray([inset, inset, inset, inset]));
                }

                break;
            case PdfPolygon polygon:
                entries.Set(ShapeKeys.Vertices, Numbers(polygon.Points));
                break;
            case PdfPolyline polyline:
                entries.Set(ShapeKeys.Vertices, Numbers(polyline.Points));
                Endings(polyline.StartEnding, polyline.EndEnding);
                break;
            case PdfInk ink:
                entries.Set(ShapeKeys.InkList, new PdfArray([.. ink.Strokes.Select(Numbers)]));
                break;
            case PdfLine line:
                entries.Set(ShapeKeys.L, Numbers([line.Start, line.End]));
                Endings(line.StartEnding, line.EndEnding);

                if (line.LeaderLength != 0)
                {
                    entries.Set(ShapeKeys.LL, PdfPageCollection.Number(line.LeaderLength));
                }

                if (figure is ShapeFigure.Line { Caption: { } caption })
                {
                    entries.Set(ShapeKeys.Cap, PdfBoolean.True);

                    if (!caption.IsInline)
                    {
                        entries.Set(ShapeKeys.CP, ShapeKeys.Top);
                    }
                }

                break;
        }

        return entries;

        void Endings(PdfLineEnding start, PdfLineEnding end)
        {
            if (start != PdfLineEnding.None || end != PdfLineEnding.None)
            {
                entries.Set(ShapeKeys.LE, new PdfArray([PdfName.Get(start.Value), PdfName.Get(end.Value)]));
            }
        }
    }

    private static PdfDictionary BorderOf(ShapePen pen)
    {
        var border = new PdfDictionary(3);
        border.Set(ShapeKeys.W, PdfPageCollection.Number(pen.Width));
        border.Set(ShapeKeys.S, pen.Dashes.Count > 0 ? ShapeKeys.D : ShapeKeys.S);

        if (pen.Dashes.Count > 0)
        {
            border.Set(ShapeKeys.D, new PdfArray([.. pen.Dashes.Select(PdfPageCollection.Number)]));
        }

        return border;
    }

    private static PdfArray Numbers(IReadOnlyList<PdfPoint> points)
    {
        var numbers = new PdfArray(points.Count * 2);

        foreach (var point in ShapeFigure.Written(points))
        {
            numbers.Add(PdfPageCollection.Number(point.X));
            numbers.Add(PdfPageCollection.Number(point.Y));
        }

        return numbers;
    }
}
