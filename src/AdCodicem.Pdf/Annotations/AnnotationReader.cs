using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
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
    private static readonly PdfName OverlayText = PdfName.Get("OverlayText");
    private static readonly PdfName RD = PdfName.Get("RD");
    private static readonly PdfName QuadPoints = PdfName.Get("QuadPoints");
    private static readonly PdfName UF = PdfName.Get("UF");
    private static readonly PdfName VE = PdfName.Get("VE");
    private static readonly PdfName Vertices = PdfName.Get("Vertices");
    private static readonly PdfName W = PdfName.Get("W");

    /// <summary>The longest string read as a date, in bytes: D:YYYYMMDDHHmmSSOHH'mm' in UTF-16, with room to spare.</summary>
    private const int LongestDate = 64;

    /// <summary>Reads an annotation, but for the page it is on and the object it is.</summary>
    /// <param name="source">Its dictionary.</param>
    /// <param name="values">What reads the values annotations of its page may share.</param>
    public static PdfAnnotation Read(PdfDictionary source, AnnotationValues values)
    {
        var subtype = source.GetName(PdfName.Subtype) is { } name && PdfAnnotationSubtype.TryCreate(name.Value, out var known) ? known : (PdfAnnotationSubtype?)null;
        var annotation = Own(source, subtype, values) with
        {
            Subtype = subtype,
            Area = AreaOf(source.GetArray(AnnotationKeys.Rect)),
            Name = NameOf(source, values),
            Contents = values.Text(source, AnnotationKeys.Contents),
            Modified = DateOf(source, AnnotationKeys.M),
            Color = ColorOf(source.GetArray(AnnotationKeys.C)),
            Flags = (PdfAnnotationFlags)unchecked((int)source.GetInteger(AnnotationKeys.F, 0)),
            Layer = LayerOf(source.GetRaw(AnnotationKeys.OC), values),
            HasAppearance = HasAppearance(source),
        };

        return annotation is PdfMarkupAnnotation markup ? Markup(source, markup, values) : annotation;
    }

    /// <summary>Tells whether the annotation an <c>/IRT</c> names is the head of its group, rather than what it answers.</summary>
    public static bool IsGrouped(PdfDictionary source) => source.GetName(AnnotationKeys.RT)?.Value == "Group";

    /// <summary>Reads what the subtype has of its own: the one place that knows every kind read.</summary>
    private static PdfAnnotation Own(PdfDictionary source, PdfAnnotationSubtype? subtype, AnnotationValues values) => subtype?.Value switch
    {
        "Highlight" => new PdfHighlightAnnotation { Quads = QuadsOf(source, values) },
        "Underline" => new PdfUnderlineAnnotation { Quads = QuadsOf(source, values) },
        "StrikeOut" => new PdfStrikeOutAnnotation { Quads = QuadsOf(source, values) },
        "Squiggly" => new PdfSquigglyAnnotation { Quads = QuadsOf(source, values) },
        "Text" => new PdfNoteAnnotation
        {
            Icon = source.GetName(AnnotationKeys.Name) is { } icon && PdfNoteIcon.TryCreate(icon.Value, out var known) ? known : PdfNoteIcon.Note,
            IsOpen = source.GetBoolean(AnnotationKeys.Open, false),
        },
        "Caret" => new PdfCaretAnnotation { IsParagraph = source.GetName(AnnotationKeys.Sy)?.Value == "P" },
        "FreeText" => FreeText(source, values),
        "Square" => new PdfSquareAnnotation { LineWidth = LineOf(source), Fill = ColorOf(source.GetArray(IC)) },
        "Circle" => new PdfCircleAnnotation { LineWidth = LineOf(source), Fill = ColorOf(source.GetArray(IC)) },
        "Line" => new PdfLineAnnotation
        {
            LineWidth = LineOf(source),
            Fill = ColorOf(source.GetArray(IC)),
            Ends = PointsOf(source.GetRaw(L), values) is { Count: 2 } ends
                ? new PdfLineEnds(ends[0], EndingOf(source.GetArray(LE), 0), ends[1], EndingOf(source.GetArray(LE), 1))
                : null,
            IsCaptioned = source.GetBoolean(Cap, false),
            LeaderLength = Finite(source.GetNumber(LL)) ?? 0,
        },
        "Polygon" => new PdfPolygonAnnotation { LineWidth = LineOf(source), Fill = ColorOf(source.GetArray(IC)), Points = PointsOf(source.GetRaw(Vertices), values) },
        "PolyLine" => new PdfPolylineAnnotation
        {
            LineWidth = LineOf(source),
            Fill = ColorOf(source.GetArray(IC)),
            Points = PointsOf(source.GetRaw(Vertices), values),
            StartEnding = EndingOf(source.GetArray(LE), 0),
            EndEnding = EndingOf(source.GetArray(LE), 1),
        },
        "Ink" => new PdfInkAnnotation { LineWidth = LineOf(source), Strokes = StrokesOf(source.GetRaw(InkList), values) },
        "Stamp" => new PdfStampAnnotation
        {
            StampName = source.GetName(AnnotationKeys.Name) is { } stamp && PdfStampName.TryCreate(stamp.Value, out var known) ? known : PdfStampName.Draft,
        },
        "FileAttachment" => new PdfFileAttachmentAnnotation
        {
            Icon = source.GetName(AnnotationKeys.Name) is { } icon && PdfAttachmentIcon.TryCreate(icon.Value, out var known) ? known : PdfAttachmentIcon.PushPin,
            FileName = FileNameOf(source.GetRaw(FS), values),
        },
        "Redact" => new PdfRedactAnnotation { Quads = QuadsOf(source, values), OverlayText = values.Text(source, OverlayText) },
        "Link" => new PdfLinkAnnotation { Quads = QuadsOf(source, values) },
        "Popup" => new PdfPopupAnnotation { Parent = source.GetRaw(PdfName.Parent) is PdfReference parent ? parent.Target() : null, IsOpen = source.GetBoolean(AnnotationKeys.Open, false) },
        "Widget" => new PdfWidgetAnnotation(),
        "Watermark" => new PdfWatermarkAnnotation(),
        _ => new PdfOtherAnnotation(),
    };

    /// <summary>Reads a free text. Its line is one where its intent is to show a place alone: ISO 32000 gives <c>/CL</c> a meaning there only, and MuPDF writes one on any.</summary>
    private static PdfFreeTextAnnotation FreeText(PdfDictionary source, AnnotationValues values)
    {
        // ISO 32000 writes FreeTextTypeWriter, and some producers Typewriter.
        var intent = source.GetName(IT)?.Value;
        var text = new PdfFreeTextAnnotation { IsTypewritten = string.Equals(intent, "FreeTextTypeWriter", StringComparison.OrdinalIgnoreCase) };

        return intent == "FreeTextCallout" && PointsOf(source.GetRaw(CL), values) is { Count: 2 or 3 } line
            ? text with { Callout = new PdfCallout(line, EndingOf(source.Get(LE))), TextArea = TextAreaOf(source) }
            : text;
    }

    private static PdfMarkupAnnotation Markup(PdfDictionary source, PdfMarkupAnnotation annotation, AnnotationValues values) => annotation with
    {
        Author = values.Text(source, AnnotationKeys.T),
        Subject = values.Text(source, AnnotationKeys.Subj),
        Created = DateOf(source, AnnotationKeys.CreationDate),
        Opacity = Finite(source.GetNumber(AnnotationKeys.CA)) is { } opacity ? PdfOpacity.Create(Math.Clamp(opacity, 0, 1)) : PdfOpacity.Opaque,
        RichText = values.RichText(source, AnnotationKeys.RC),
        Parent = source.GetRaw(AnnotationKeys.IRT) is PdfReference parent
            ? new PdfAnnotationParent(parent.Target(), IsGrouped(source) ? PdfAnnotationRelation.Group : PdfAnnotationRelation.Reply)
            : null,
        State = source.GetRaw(AnnotationKeys.IRT) is PdfReference && !IsGrouped(source) && values.Text(source, AnnotationKeys.State) is { } state && PdfReviewState.TryCreate(state, out var said) ? said : null,
    };

    /// <summary>Gives the name of an annotation: checked whole, so once where many share it.</summary>
    private static PdfAnnotationName? NameOf(PdfDictionary source, AnnotationValues values) => (PdfAnnotationName?)values.Once(
        source.GetRaw(AnnotationKeys.NM), "name", static value => value.AsText() is { } text && PdfAnnotationName.TryCreate(text, out var name) ? (object)name : null);

    private static double? Finite(double? value) => value is { } number && double.IsFinite(number) ? number : null;

    /// <summary>Gives the rectangle four numbers write; null for anything else.</summary>
    internal static PdfRectangle? AreaOf(PdfArray? corners) =>
        corners is { Count: 4 } && PointsOf(corners) is { Count: 2 } points ? new PdfRectangle(points[0].X, points[0].Y, points[1].X, points[1].Y) : null;

    /// <summary>
    /// Gives what the <c>/RD</c> of <paramref name="source"/> leaves of its <c>/Rect</c>; null where it says none, or leaves nothing. Its numbers are read as viewers read them,
    /// from the left, the bottom, the right and the top, where ISO 32000 lists the top before the right and the bottom.
    /// </summary>
    private static PdfRectangle? TextAreaOf(PdfDictionary source) =>
        AreaOf(source.GetArray(AnnotationKeys.Rect)) is { } area && source.GetArray(RD) is { Count: 4 } sides
            && Finite(sides[0].AsNumber()) is >= 0 and var left && Finite(sides[1].AsNumber()) is >= 0 and var bottom
            && Finite(sides[2].AsNumber()) is >= 0 and var right && Finite(sides[3].AsNumber()) is >= 0 and var top
            && left + right < area.Width && bottom + top < area.Height
            ? new PdfRectangle(area.Left + left, area.Bottom + bottom, area.Right - right, area.Top - top)
            : null;

    private static DateTimeOffset? DateOf(PdfDictionary source, PdfName key) => source.Get(key) is PdfString { Length: <= LongestDate } text ? PdfAttachmentCollection.DateOf(text.ToText()) : null;

    internal static PdfColor? ColorOf(PdfArray? components)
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

    /// <summary>Gives the name of the one layer <paramref name="group"/> is, or is a membership of; null where it asks more.</summary>
    private static string? LayerOf(PdfObject? group, AnnotationValues values) => values.Once(group, "layer", value =>
    {
        var content = value.AsDictionary();

        if (content.GetRaw(OCGs) is not { } members)
        {
            return values.Text(content, AnnotationKeys.Name);
        }

        var one = members.Resolve() is PdfArray { Count: 1 } array ? array[0] : members;
        return content.GetRaw(VE) is null && content.GetName(AnnotationKeys.P)?.Value is null or "AnyOn" or "AllOn" ? LayerNameOf(one, values) : null;
    });

    private static string? LayerNameOf(PdfObject group, AnnotationValues values) =>
        values.Once(group, "layer's name", value => values.Text(value.AsDictionary(), AnnotationKeys.Name));

    private static string? FileNameOf(PdfObject? specification, AnnotationValues values) => values.Once(specification, "file", value =>
        value.AsDictionary() is { } file ? values.Text(file, UF) ?? values.Text(file, AnnotationKeys.F) : value.AsText());

    private static bool HasAppearance(PdfDictionary source) => source.GetDictionary(AnnotationKeys.AP).Get(AnnotationKeys.N) switch
    {
        PdfStream => true,
        PdfDictionary states => source.GetName(AnnotationKeys.AS) is { } state && states.GetStream(state) is not null,
        _ => false,
    };

    private static PdfLength? LineOf(PdfDictionary source)
    {
        var width = WidthOf(source);
        return ContentNumber.IsWrittenZero(width) ? null : PdfLength.TryCreate(width, out var given) ? given : (PdfLength)1;
    }

    internal static double WidthOf(PdfDictionary source)
    {
        var width = source.GetDictionary(BS) is { } style ? style.GetNumber(W)
            : source.GetArray(Border) is { Count: >= 3 } border ? border[2].AsNumber()
            : null;
        return Finite(width) is >= 0 and var given ? given : 1;
    }

    internal static PdfLineEnding EndingOf(PdfArray? endings, int at) => endings?.Count > at ? EndingOf(endings[at]) : PdfLineEnding.None;

    private static PdfLineEnding EndingOf(PdfObject? ending) =>
        ending.AsName() is { } name && PdfLineEnding.TryCreate(name.Value, out var known) ? known : PdfLineEnding.None;

    /// <summary>Gives the points <paramref name="numbers"/> pairs; none where one is no number, a number left over ignored.</summary>
    internal static ValueList<PdfPoint> PointsOf(PdfArray? numbers)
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

    internal static ValueList<PdfPoint> PointsOf(PdfObject? numbers, AnnotationValues values) =>
        values.Once(numbers, "points", static value => PointsOf(value.AsArray())) ?? ValueList<PdfPoint>.Empty;

    private static ValueList<PdfQuad> QuadsOf(PdfDictionary source, AnnotationValues values) => values.Once(source.GetRaw(QuadPoints), "quads", static value =>
    {
        var points = PointsOf(value.AsArray());
        var quads = new PdfQuad[points.Count / 4];

        for (var i = 0; i < quads.Length; i++)
        {
            quads[i] = PdfQuad.Of(points[4 * i], points[(4 * i) + 1], points[(4 * i) + 2], points[(4 * i) + 3]);
        }

        return new ValueList<PdfQuad>(quads);
    }) ?? ValueList<PdfQuad>.Empty;

    private static ValueList<IReadOnlyList<PdfPoint>> StrokesOf(PdfObject? list, AnnotationValues values) => values.Once(list, "strokes", value =>
    {
        var strokes = new IReadOnlyList<PdfPoint>[value.AsArray()?.Count ?? 0];

        for (var i = 0; i < strokes.Length; i++)
        {
            strokes[i] = values.TakeEntry() ? PointsOf(value.AsArray()![i], values) : ValueList<PdfPoint>.Empty;
        }

        return new ValueList<IReadOnlyList<PdfPoint>>(strokes);
    }) ?? ValueList<IReadOnlyList<PdfPoint>>.Empty;
}
