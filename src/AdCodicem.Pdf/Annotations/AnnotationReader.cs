using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Reads one annotation from its dictionary, whatever it holds: what is not as ISO 32000 writes it reads as absent, and no annotation it names is read.
/// </summary>
internal static class AnnotationReader
{
    private static readonly PdfName Border = PdfName.Get("Border");
    private static readonly PdfName BS = PdfName.Get("BS");
    private static readonly PdfName Cap = PdfName.Get("Cap");
    private static readonly PdfName CL = PdfName.Get("CL");
    private static readonly PdfName FS = PdfName.Get("FS");
    private static readonly PdfName IC = PdfName.Get("IC");
    private static readonly PdfName InkList = PdfName.Get("InkList");
    private static readonly PdfName IT = PdfName.Get("IT");
    private static readonly PdfName L = PdfName.Get("L");
    private static readonly PdfName LE = PdfName.Get("LE");
    private static readonly PdfName LL = PdfName.Get("LL");
    private static readonly PdfName OCGs = PdfName.Get("OCGs");
    private static readonly PdfName Open = PdfName.Get("Open");
    private static readonly PdfName OverlayText = PdfName.Get("OverlayText");
    private static readonly PdfName QuadPoints = PdfName.Get("QuadPoints");
    private static readonly PdfName Sy = PdfName.Get("Sy");
    private static readonly PdfName UF = PdfName.Get("UF");
    private static readonly PdfName VE = PdfName.Get("VE");
    private static readonly PdfName Vertices = PdfName.Get("Vertices");
    private static readonly PdfName W = PdfName.Get("W");

    /// <summary>Reads an annotation, but for the page it is on and the object it is.</summary>
    public static PdfAnnotation Read(PdfDictionary source)
    {
        var subtype = source.GetName(PdfName.Subtype) is { } name && PdfAnnotationSubtype.TryCreate(name.Value, out var known) ? known : (PdfAnnotationSubtype?)null;
        var annotation = Own(source, subtype) with
        {
            Subtype = subtype,
            Area = AreaOf(source.GetArray(AnnotationKeys.Rect)),
            Name = source.GetText(AnnotationKeys.NM) is { } text && PdfAnnotationName.TryCreate(text, out var identified) ? identified : null,
            Contents = source.GetText(AnnotationKeys.Contents),
            Modified = DateOf(source, AnnotationKeys.M),
            Color = ColorOf(source.GetArray(AnnotationKeys.C)),
            Flags = (PdfAnnotationFlags)unchecked((int)source.GetInteger(AnnotationKeys.F, 0)),
            Layer = LayerOf(source.GetDictionary(AnnotationKeys.OC)),
            HasAppearance = HasAppearance(source),
        };

        return annotation is PdfMarkupAnnotation markup ? Markup(source, markup) : annotation;
    }

    /// <summary>Reads what the subtype has of its own: the one place that knows every kind read.</summary>
    private static PdfAnnotation Own(PdfDictionary source, PdfAnnotationSubtype? subtype) => subtype?.Value switch
    {
        "Highlight" => new PdfHighlightAnnotation { Quads = QuadsOf(source) },
        "Underline" => new PdfUnderlineAnnotation { Quads = QuadsOf(source) },
        "StrikeOut" => new PdfStrikeOutAnnotation { Quads = QuadsOf(source) },
        "Squiggly" => new PdfSquigglyAnnotation { Quads = QuadsOf(source) },
        "Text" => new PdfNoteAnnotation
        {
            Icon = source.GetName(AnnotationKeys.Name) is { } icon && PdfNoteIcon.TryCreate(icon.Value, out var known) ? known : PdfNoteIcon.Note,
            IsOpen = source.GetBoolean(Open, false),
        },
        "Caret" => new PdfCaretAnnotation { IsParagraph = source.GetName(Sy)?.Value == "P" },
        "FreeText" => new PdfFreeTextAnnotation
        {
            IsTypewritten = source.GetName(IT)?.Value == "FreeTextTypeWriter",
            Callout = PointsOf(source.GetArray(CL)) is { Count: 2 or 3 } line ? line : ValueList<PdfPoint>.Empty,
            CalloutEnding = EndingOf(source.Get(LE)),
        },
        "Square" => new PdfSquareAnnotation { LineWidth = WidthOf(source), Fill = ColorOf(source.GetArray(IC)) },
        "Circle" => new PdfCircleAnnotation { LineWidth = WidthOf(source), Fill = ColorOf(source.GetArray(IC)) },
        "Line" => new PdfLineAnnotation
        {
            LineWidth = WidthOf(source),
            Fill = ColorOf(source.GetArray(IC)),
            Points = PointsOf(source.GetArray(L)) is { Count: 2 } ends ? ends : ValueList<PdfPoint>.Empty,
            StartEnding = EndingOf(source.GetArray(LE), 0),
            EndEnding = EndingOf(source.GetArray(LE), 1),
            IsCaptioned = source.GetBoolean(Cap, false),
            LeaderLength = Finite(source.GetNumber(LL)) ?? 0,
        },
        "Polygon" => new PdfPolygonAnnotation { LineWidth = WidthOf(source), Fill = ColorOf(source.GetArray(IC)), Points = PointsOf(source.GetArray(Vertices)) },
        "PolyLine" => new PdfPolylineAnnotation
        {
            LineWidth = WidthOf(source),
            Fill = ColorOf(source.GetArray(IC)),
            Points = PointsOf(source.GetArray(Vertices)),
            StartEnding = EndingOf(source.GetArray(LE), 0),
            EndEnding = EndingOf(source.GetArray(LE), 1),
        },
        "Ink" => new PdfInkAnnotation { LineWidth = WidthOf(source), Strokes = StrokesOf(source.GetArray(InkList)) },
        "Stamp" => new PdfStampAnnotation
        {
            StampName = source.GetName(AnnotationKeys.Name) is { } stamp && PdfStampName.TryCreate(stamp.Value, out var known) ? known : PdfStampName.Draft,
        },
        "FileAttachment" => new PdfFileAttachmentAnnotation
        {
            Icon = source.GetName(AnnotationKeys.Name) is { } icon && PdfAttachmentIcon.TryCreate(icon.Value, out var known) ? known : PdfAttachmentIcon.PushPin,
            FileName = source.GetDictionary(FS) is { } file ? file.GetText(UF) ?? file.GetText(AnnotationKeys.F) : source.GetText(FS),
        },
        "Redact" => new PdfRedactAnnotation { Quads = QuadsOf(source), OverlayText = source.GetText(OverlayText) },
        "Link" => new PdfLinkAnnotation { Quads = QuadsOf(source) },
        "Popup" => new PdfPopupAnnotation { Parent = source.GetRaw(PdfName.Parent) is PdfReference parent ? parent.Target() : null, IsOpen = source.GetBoolean(Open, false) },
        "Widget" => new PdfWidgetAnnotation(),
        "Watermark" => new PdfWatermarkAnnotation(),
        _ => new PdfOtherAnnotation(),
    };

    private static PdfMarkupAnnotation Markup(PdfDictionary source, PdfMarkupAnnotation annotation) => annotation with
    {
        Author = source.GetText(AnnotationKeys.T),
        Subject = source.GetText(AnnotationKeys.Subj),
        Created = DateOf(source, AnnotationKeys.CreationDate),
        Opacity = Finite(source.GetNumber(AnnotationKeys.CA)) is { } opacity ? PdfOpacity.Create(Math.Clamp(opacity, 0, 1)) : PdfOpacity.Opaque,
        RichText = AnnotationRichText.Read(source.Get(AnnotationKeys.RC)),
        Parent = source.GetRaw(AnnotationKeys.IRT) is PdfReference parent
            ? new PdfAnnotationParent(parent.Target(), source.GetName(AnnotationKeys.RT)?.Value == "Group" ? PdfAnnotationRelation.Group : PdfAnnotationRelation.Reply)
            : null,
        State = source.GetText(AnnotationKeys.State) is { } state && PdfReviewState.TryCreate(state, out var said) ? said : null,
    };

    private static double? Finite(double? value) => value is { } number && double.IsFinite(number) ? number : null;

    private static PdfRectangle? AreaOf(PdfArray? corners) =>
        PointsOf(corners) is { Count: 2 } points && corners!.Count == 4 ? new PdfRectangle(points[0].X, points[0].Y, points[1].X, points[1].Y) : null;

    private static DateTimeOffset? DateOf(PdfDictionary source, PdfName key) => source.GetText(key) is { } text ? PdfAttachmentCollection.DateOf(text) : null;

    private static PdfColor? ColorOf(PdfArray? components)
    {
        if (components is not { Count: 1 or 3 or 4 })
        {
            return null;
        }

        Span<double> amounts = stackalloc double[components.Count];

        for (var i = 0; i < amounts.Length; i++)
        {
            if (Finite(components[i].AsNumber()) is not { } amount)
            {
                return null;
            }

            amounts[i] = Math.Clamp(amount, 0, 1);
        }

        return amounts.Length switch
        {
            1 => new PdfGrayColor(amounts[0]),
            3 => new PdfRgbColor(amounts[0], amounts[1], amounts[2]),
            _ => new PdfCmykColor(amounts[0], amounts[1], amounts[2], amounts[3]),
        };
    }

    /// <summary>Gives the name of the one layer <paramref name="content"/> is, or is a membership of; null where it asks more.</summary>
    private static string? LayerOf(PdfDictionary? content)
    {
        if (content.GetRaw(OCGs) is not { } members)
        {
            return content.GetText(AnnotationKeys.Name);
        }

        var one = members.Resolve() is PdfArray { Count: 1 } array ? array[0] : members;
        return content.GetRaw(VE) is null && content.GetName(AnnotationKeys.P)?.Value is null or "AnyOn" or "AllOn" ? one.AsDictionary().GetText(AnnotationKeys.Name) : null;
    }

    private static bool HasAppearance(PdfDictionary source) => source.GetDictionary(AnnotationKeys.AP).Get(AnnotationKeys.N) switch
    {
        PdfStream => true,
        PdfDictionary states => source.GetName(AnnotationKeys.AS) is { } state && states.GetStream(state) is not null,
        _ => false,
    };

    private static double WidthOf(PdfDictionary source)
    {
        var width = source.GetDictionary(BS) is { } style ? style.GetNumber(W)
            : source.GetArray(Border) is { Count: >= 3 } border ? border[2].AsNumber()
            : null;
        return Finite(width) is >= 0 and var given ? given : 1;
    }

    private static PdfLineEnding EndingOf(PdfArray? endings, int at) => endings?.Count > at ? EndingOf(endings[at]) : PdfLineEnding.None;

    private static PdfLineEnding EndingOf(PdfObject? ending) =>
        ending.AsName() is { } name && PdfLineEnding.TryCreate(name.Value, out var known) ? known : PdfLineEnding.None;

    /// <summary>Gives the points <paramref name="numbers"/> pairs; none where one is no number, a number left over ignored.</summary>
    private static ValueList<PdfPoint> PointsOf(PdfArray? numbers)
    {
        var points = new PdfPoint[(numbers?.Count ?? 0) / 2];

        for (var i = 0; i < points.Length; i++)
        {
            if (Finite(numbers![2 * i].AsNumber()) is not { } x || Finite(numbers[(2 * i) + 1].AsNumber()) is not { } y)
            {
                return ValueList<PdfPoint>.Empty;
            }

            points[i] = new PdfPoint(x, y);
        }

        return new ValueList<PdfPoint>(points);
    }

    private static ValueList<PdfQuad> QuadsOf(PdfDictionary source)
    {
        var points = PointsOf(source.GetArray(QuadPoints));
        var quads = new PdfQuad[points.Count / 4];

        for (var i = 0; i < quads.Length; i++)
        {
            quads[i] = PdfQuad.Of(points[4 * i], points[(4 * i) + 1], points[(4 * i) + 2], points[(4 * i) + 3]);
        }

        return new ValueList<PdfQuad>(quads);
    }

    private static ValueList<IReadOnlyList<PdfPoint>> StrokesOf(PdfArray? list)
    {
        var strokes = new List<IReadOnlyList<PdfPoint>>();
        var read = new Dictionary<PdfObjectId, IReadOnlyList<PdfPoint>>();

        foreach (var stroke in list ?? [])
        {
            if (stroke is not PdfReference reference)
            {
                strokes.Add(PointsOf(stroke as PdfArray));
                continue;
            }

            // Read once however many times the list names it: a few bytes each, for as many points as the file has.
            if (!read.TryGetValue(reference.Id, out var points))
            {
                read.Add(reference.Id, points = PointsOf(reference.AsArray()));
            }

            strokes.Add(points);
        }

        return new ValueList<IReadOnlyList<PdfPoint>>(strokes);
    }
}
