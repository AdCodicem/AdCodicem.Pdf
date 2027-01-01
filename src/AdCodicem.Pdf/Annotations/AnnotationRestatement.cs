using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Restates the annotations a file has as those we write, for what they look like alone: where they lie, their colors, their lines and their words.
/// </summary>
/// <remarks>
/// What an annotation is drawn from may be shared by any number of others, and as long as the file: it is read once, and what is drawn of it again is weighed.
/// </remarks>
/// <param name="document">The document.</param>
/// <param name="weighed">What is drawn again is weighed there.</param>
internal sealed class AnnotationRestatement(PdfDocument document, MarksInFile weighed)
{
    /// <summary>How many numbers or characters are long: past them, what is made of them again is weighed.</summary>
    private const int Long = 128;

    /// <summary>What a number or a character drawn again weighs: about what drawing it takes.</summary>
    private const int DrawingCost = 128;

    private const string Shared = "The shapes and the texts the document's annotations share, each drawn again for each, are more than may be drawn.";

    /// <summary>The size of a text that says none, as pdf.js takes it.</summary>
    private static readonly PdfLength DefaultSize = (PdfLength)10;

    private static readonly PdfName BE = PdfName.Get("BE");
    private static readonly PdfName BS = PdfName.Get("BS");
    private static readonly PdfName DA = PdfName.Get("DA");
    private static readonly PdfName DS = PdfName.Get("DS");
    private static readonly PdfName Q = PdfName.Get("Q");
    private static readonly PdfName RD = PdfName.Get("RD");

    private readonly AnnotationValues _values = new(document, AnnotationUse.Edited);

    /// <summary>What was drawn already of the long lists and texts, as they were read.</summary>
    private readonly HashSet<Part> _drawn = [];

    /// <summary>Whether something can be drawn of the long lists of quads met.</summary>
    private readonly Dictionary<Part, bool> _known = [];

    /// <summary>A list or a text annotations share, the same where it is the one instance: neither its content nor the caller's equality tells.</summary>
    private readonly struct Part(object value) : IEquatable<Part>
    {
        private readonly object _value = value;

        public bool Equals(Part other) => ReferenceEquals(_value, other._value);

        public override bool Equals(object? obj) => obj is Part other && Equals(other);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_value);
    }

    /// <summary>What an annotation is drawn again from.</summary>
    /// <param name="Draft">What it looks like, and what that needs.</param>
    /// <param name="Rect">Where it lies from now on; null for where it did.</param>
    /// <param name="IsApproximated">Whether the file asks for more than is drawn.</param>
    internal sealed record Redrawn(AnnotationDraft Draft, PdfRectangle? Rect, bool IsApproximated);

    /// <summary>
    /// Tells whether <see cref="Of"/> draws <paramref name="annotation"/>: false for one of a kind the library does not draw, or that says too little of
    /// itself.
    /// </summary>
    public bool IsDrawn(PdfAnnotation annotation) => annotation switch
    {
        PdfTextMarkupAnnotation { Quads: var quads } => AnyShows(quads),
        PdfShapeAnnotation => ShapeOf(annotation, SourceOf(annotation)) is not null,
        PdfFreeTextAnnotation text => IsNear(text.Area) && BoxOf(text.Area!.Value, SourceOf(text)) is { } box && !ContentNumber.IsWrittenEmpty(box)
            && (TextOf(text) is { Length: > 0 } || FrameOf(text, SourceOf(text), PdfColor.Black) is PdfLineFrame),
        PdfNoteAnnotation => IsNear(annotation.Area) && !IsAnswer(annotation),
        PdfCaretAnnotation => IsNear(annotation.Area) && annotation.Area is { } area && PdfLength.TryCreate(area.Height, out _) && PdfLength.TryCreate(area.Width, out _),
        PdfFileAttachmentAnnotation => IsNear(annotation.Area) && !ContentNumber.IsWrittenEmpty(annotation.Area!.Value),
        _ => false,
    };

    /// <summary>Tells whether an annotation answers another in words or by a state, which no viewer draws on the page.</summary>
    public static bool IsAnswer(PdfAnnotation annotation) => annotation is PdfNoteAnnotation { Parent.Relation: PdfAnnotationRelation.Reply };

    /// <summary>Draws <paramref name="annotation"/>, which <see cref="IsDrawn"/>: with it, the one place that knows every kind drawn for a file's own.</summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="page">Its page.</param>
    /// <param name="judge">What judges what is drawn by what the document claims.</param>
    /// <param name="fonts">The fonts its texts are drawn with.</param>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The annotations share what they are drawn from, for more than may be drawn.</exception>
    public Redrawn Of(PdfAnnotation annotation, PdfPage page, ClaimJudge judge, Lazy<PdfFontRegistry> fonts)
    {
        // What its own flag keeps upright is not turned with the page. MuPDF turns it about where its form's box is: that of all but a mark over text is then at the origin.
        var isUpright = UprightAnnotation.Is(SourceOf(annotation));
        var rotation = isUpright ? PdfPageRotation.None : page.Rotate;
        var redrawn = Drawn();
        return isUpright && redrawn.Draft.Appearance is AnnotationAppearance.Saved saved ? redrawn with { Draft = redrawn.Draft with { Appearance = saved.AtOrigin() } } : redrawn;

        Redrawn Drawn() => annotation switch
        {
            PdfTextMarkupAnnotation markup => Marked(markup),
            PdfShapeAnnotation shape => Shaped(shape, judge, fonts, rotation, isUpright),
            PdfFreeTextAnnotation text => Written(text, page, judge, fonts, rotation),
            PdfNoteAnnotation { Area: { } area } note => Moved(Colored(PdfNote.At(area.Left, area.Top) with { Icon = note.Icon }, note)),

            // Where it was: a viewer brings the form's box to the whole of the annotation's rectangle.
            PdfCaretAnnotation { Area: { } area } caret => new Redrawn(
                Drafted(Colored(PdfCaret.At(area.Left, area.Top) with { Height = (PdfLength)(rotation.Value % 180 == 0 ? area.Height : area.Width), IsParagraph = caret.IsParagraph }, caret)), null, IsApproximated: false),
            PdfFileAttachmentAnnotation { Area: { } area } pin => new Redrawn(
                Looking(pin, area, new AnnotationAppearance.Drawn(PinAppearance.Of(pin.Icon, isUpright ? new PdfRectangle(0, 0, area.Width, area.Height) : area, rotation)!), PdfOpacity.Opaque), null, IsApproximated: pin.Opacity != PdfOpacity.Opaque),
            _ => throw new InvalidOperationException("Only what is drawn is asked for."),
        };

        AnnotationDraft Drafted(PdfAnnotationSpec spec) => AnnotationDraft.Of(spec, judge, document, page, fonts, rotation);

        Redrawn Moved(PdfAnnotationSpec spec)
        {
            var draft = Drafted(spec);
            return new Redrawn(draft, draft.Area, IsApproximated: false);
        }

        Redrawn Marked(PdfTextMarkupAnnotation markup)
        {
            Weigh(markup.Quads, 8L * markup.Quads.Count);
            List<PdfQuad> quads = [.. markup.Quads.Where(Shows)];

            if (markup is PdfSquigglyAnnotation)
            {
                // A thin quad has thousands of strokes, whoever names it.
                Weigh(TextMarkupDrafts.Named(quads).Sum(static quad => (long)TextMarkupDrafts.StrokesOf(quad)), "The zigzags of the document's annotations have more strokes than may be drawn.");
            }

            return Moved(markup switch
            {
                PdfHighlightAnnotation => Colored(PdfHighlight.Over(quads), markup),
                PdfUnderlineAnnotation => Colored(PdfUnderline.Over(quads), markup),
                PdfStrikeOutAnnotation => Colored(PdfStrikeOut.Over(quads), markup),
                PdfSquigglyAnnotation => Colored(PdfSquiggly.Over(quads), markup),
            });
        }
    }

    private Redrawn Shaped(PdfShapeAnnotation shape, ClaimJudge judge, Lazy<PdfFontRegistry> fonts, PdfPageRotation rotation, bool isUpright)
    {
        var source = ShapeOf(shape, SourceOf(shape))!;
        var figure = source.Figure;
        Weigh(source.Pen.Dashes, source.Pen.Dashes.Count);

        switch (figure)
        {
            case ShapeFigure.Polygon { Points: var corners }:
                Weigh(corners, 2L * corners.Count);
                break;
            case ShapeFigure.Polyline { Points: var points }:
                Weigh(points, 2L * points.Count);
                break;
            case ShapeFigure.Ink { Strokes: var strokes }:
                // Together: a list of strokes that are each short is long.
                Weigh(strokes.Where(stroke => !_drawn.Add(new Part(stroke))).Sum(static stroke => 2L * stroke.Count), Shared);
                break;
            case ShapeFigure.Line line when source.Caption is { } caption:
                figure = ShapeDrafts.Captioned(line, caption, source.Pen.Color ?? PdfColor.Black, source.Pen, new AnnotationFonts(fonts), rotation, source.IsCaptionBeside);
                break;
            case ShapeFigure.Line or ShapeFigure.Square or ShapeFigure.Circle:
                break;
        }

        // A rectangle or an ellipse is what the annotation's rectangle holds; of the others, that says only where they are.
        var area = figure is ShapeFigure.Square or ShapeFigure.Circle ? source.Area!.Value : Holding(source.Area, ShapeDrawing.BoundsOf(figure, source.Pen.Width));
        return new Redrawn(
            Looking(shape, area, ShapeDrafts.AppearanceOf(figure, source.Pen, area, shape.Opacity, judge, isAtOrigin: isUpright), shape.Opacity), area == source.Area ? null : area, source.IsApproximated);
    }

    /// <summary>
    /// Gives the rectangle of a figure that is drawn within <paramref name="bounds"/>: <paramref name="own"/>, the annotation's, grown to hold it, or the bounds
    /// alone where the two do not meet, as viewers draw such a figure where its points are.
    /// </summary>
    /// <remarks>
    /// Many producers write a rectangle that holds the points alone, and leave the annotation without an appearance: cut there, a line loses half its width at
    /// both ends, or all along, and the endings and the caption past it.
    /// </remarks>
    private static PdfRectangle Holding(PdfRectangle? own, PdfRectangle bounds)
    {
        if (ContentNumber.IsWrittenEmpty(bounds))
        {
            // Nothing of it shows, a level line of no width: it stays where it is, or has the least of an area around it, which a form is to have.
            return own ?? new PdfRectangle(bounds.Left - 0.5, bounds.Bottom - 0.5, bounds.Right + 0.5, bounds.Top + 0.5);
        }

        return own is not { } area || area.Left >= bounds.Right || area.Right <= bounds.Left || area.Bottom >= bounds.Top || area.Top <= bounds.Bottom
            ? bounds
            : new PdfRectangle(Least(area.Left, bounds.Left), Least(area.Bottom, bounds.Bottom), Most(area.Right, bounds.Right), Most(area.Top, bounds.Top));
    }

    /// <summary>Gives the lesser of two coordinates as they are written, the first where they are written alike: a hair more is no reason to change a file.</summary>
    private static double Least(double own, double other) => ContentNumber.Written(own) <= ContentNumber.Written(other) ? own : other;

    private static double Most(double own, double other) => ContentNumber.Written(own) >= ContentNumber.Written(other) ? own : other;

    /// <summary>Reads the shape <paramref name="annotation"/> is; null where nothing of it can be drawn.</summary>
    private ShapeSource? ShapeOf(PdfAnnotation annotation, PdfDictionary source)
    {
        if (annotation is PdfLineAnnotation { IsCaptioned: true, Contents: { } caption })
        {
            // It is gone through for each line it is the caption of.
            Weigh(caption, caption.Length);
        }

        return ShapeSource.Read(source, _values);
    }

    private Redrawn Written(PdfFreeTextAnnotation text, PdfPage page, ClaimJudge judge, Lazy<PdfFontRegistry> fonts, PdfPageRotation rotation)
    {
        var source = SourceOf(text);
        var area = text.Area!.Value;
        var said = _values.Once(source.GetRaw(DA), "default appearance", static value => value?.Resolve() is PdfString appearance ? DefaultAppearance.Read(appearance) : null);
        var words = TextOf(text) ?? string.Empty;
        Weigh(words, words.Length);
        var color = said?.Color ?? PdfColor.Black;
        var (style, isStyleApproximated) = StyleOf(source, said, color, fonts);
        var frame = FrameOf(text, source, color);
        var box = BoxOf(area, source);
        var kind = KindOf(text, box, color);
        var spec = PdfFreeText.In(box, words) with
        {
            Style = style,
            Alignment = AlignmentOf(source),
            Frame = frame,
            Kind = kind,
            Opacity = text.Opacity,
        };
        var draft = AnnotationDraft.Of(spec, judge, document, page, fonts, rotation);
        var isApproximated = isStyleApproximated || (frame is PdfLineFrame && AnnotationReader.WidthOf(source) is not (0 or FrameDrawing.Line))
            || source.GetDictionary(BS).GetName(PdfName.Get("S"))?.Value is not (null or "S")
            || source.GetDictionary(BE).GetName(PdfName.Get("S"))?.Value == "C"
            || text.Callout is { Points.Count: 3 } || (text.Callout is not null && kind is not PdfCalloutFreeText);

        // Within the annotation's own rectangle, whatever the line of a callout takes.
        return new Redrawn(Looking(text, area, ((AnnotationAppearance.Saved)draft.Appearance) with { Box = area }, text.Opacity) with { Reports = draft.Reports }, null, isApproximated);
    }

    /// <summary>Gives the box of the text, within the annotation's rectangle by what <c>/RD</c> says, its sides in the order viewers read them in.</summary>
    private static PdfRectangle BoxOf(PdfRectangle area, PdfDictionary source) =>
        AnnotationReader.PointsOf(source.GetArray(RD)) is [var low, var high] && low is { X: >= 0, Y: >= 0 } && high is { X: >= 0, Y: >= 0 }
        && low.X + high.X < area.Width && low.Y + high.Y < area.Height
            ? new PdfRectangle(area.Left + low.X, area.Bottom + low.Y, area.Right - high.X, area.Top - high.Y)
            : area;

    /// <summary>Gives the words of a free text, or of its rich text where it has no other; null for what is no text.</summary>
    private static string? TextOf(PdfFreeTextAnnotation text) => text.Contents is { Length: > 0 } said ? said : text.RichText;

    /// <summary>Gives the border and the inside of a free text: its line where it has a width, and its <c>/C</c> behind it.</summary>
    private static PdfStampFrame FrameOf(PdfFreeTextAnnotation text, PdfDictionary source, PdfColor color)
    {
        var isDrawn = !ContentNumber.IsWrittenZero(AnnotationReader.WidthOf(source));
        return isDrawn || text.Color is not null
            ? PdfLineFrame.Default with { Color = isDrawn ? color : text.Color!, Fill = text.Color, Padding = 0 }
            : PdfStampFrame.None;
    }

    private static PdfFreeTextKind KindOf(PdfFreeTextAnnotation text, PdfRectangle box, PdfColor color) =>
        text.IsTypewritten ? PdfFreeTextKind.Typewritten
            : text.Callout is { Points: [var tip, ..] } callout && IsNear(tip) && !(tip.X >= box.Left && tip.X <= box.Right && tip.Y >= box.Bottom && tip.Y <= box.Top)
                ? new PdfCalloutFreeText(tip) { Ending = callout.Ending, Color = color }
                : PdfFreeTextKind.Plain;

    /// <summary>Gives how the words of a free text look, and whether its default style asks for what is not drawn.</summary>
    /// <remarks>
    /// The font and the size are those its default appearance says, or its default style where that says none, or a font no family registered answers to; the
    /// weight and the slant, which the first cannot say, are the second's. So is the color, where it has one: that of the first is the border's, for Acrobat and
    /// MuPDF as for pypdf.
    /// </remarks>
    /// <param name="source">The annotation's dictionary.</param>
    /// <param name="said">What its default appearance says.</param>
    /// <param name="color">The color of its border.</param>
    /// <param name="fonts">The fonts it is drawn with.</param>
    private (PdfTextStyle Style, bool IsApproximated) StyleOf(PdfDictionary source, DefaultAppearance.Said? said, PdfColor color, Lazy<PdfFontRegistry> fonts)
    {
        var asked = _values.Once(source.GetRaw(DS), "default style", static value => value.AsText() is { } text ? DefaultStyle.Read(text) : null);
        PdfLength? size = said?.Size is { } number && PdfLength.TryCreate(number, out var length) ? length : null;
        var named = said?.Font is { } font ? FamilyOf(font.Value) : null;

        // One the first names and no font answers to gives way to one the second asks for, rather than to whichever is drawn for want of any.
        var isHeld = asked is { Families.Count: > 0 } && named is { } first && fonts.Value.Has(first);
        var wanted = asked is { Families.Count: > 0 } ? FamilyAmong(asked.Families, fonts.Value, isGeneric: isHeld) : null;
        var family = isHeld ? named : wanted ?? named;
        var isApproximated = asked is not null
            && (asked.AsksMore
                || (asked.Families.Count > 0 && (wanted is null || wanted != family))
                || (asked.Size is { } other && other != (size ?? other))
                || (asked.Alignment is { } side && side != AlignmentOf(source)));

        return (PdfTextStyle.Default with
        {
            Font = PdfTextFont.OfFamily(family ?? PdfFontFamily.SansSerif) with { Weight = asked?.Weight ?? PdfFontWeight.Regular, Slope = asked?.Slope ?? PdfFontSlope.Upright },
            Size = size ?? asked?.Size ?? DefaultSize,

            // A color both say stays as the first says it: in gray or in ink, where the second has only the screen's.
            Color = asked?.Color is { } words && FreeTextFormat.ColorOf(words) != FreeTextFormat.ColorOf(color) ? words : color,
        }, isApproximated);
    }

    /// <summary>Gives the first of some families that a font registered answers to, by its name, unless a generic one is asked for, or by the generic one it says; null for none.</summary>
    private static PdfFontFamily? FamilyAmong(IReadOnlyList<PdfFontFamily> families, PdfFontRegistry fonts, bool isGeneric)
    {
        foreach (var family in families)
        {
            if (!isGeneric && fonts.Has(family))
            {
                return family;
            }

            if (StandardOf(family) is { } generic && fonts.Has(generic))
            {
                return generic;
            }
        }

        return null;
    }

    private static PdfTextAlignment AlignmentOf(PdfDictionary source) => source.GetInteger(Q) switch
    {
        1 => PdfTextAlignment.Center,
        2 => PdfTextAlignment.Right,
        _ => PdfTextAlignment.Left,
    };

    /// <summary>Gives the generic family a name says, of its own or by that of a standard font, as programs write it; null for any other.</summary>
    private static PdfFontFamily? StandardOf(PdfFontFamily family) => family.Value.ToUpperInvariant() switch
    {
        "SANS-SERIF" or "ARIAL" or "ARIALMT" or "HELVETICA" or "HELV" => PdfFontFamily.SansSerif,
        "SERIF" or "TIMES" or "TIMES NEW ROMAN" or "TIMESNEWROMAN" or "TIMESNEWROMANPSMT" or "TIMES-ROMAN" or "TIRO" => PdfFontFamily.Serif,
        "MONOSPACE" or "COURIER" or "COURIER NEW" or "COURIERNEW" or "COURIERNEWPSMT" or "COUR" => PdfFontFamily.Monospace,
        _ => null,
    };

    /// <summary>Gives the family of a font a default appearance names, by the names viewers give the standard ones; null for any other, which only the form may tell of.</summary>
    private static PdfFontFamily? FamilyOf(string name) =>
        name.StartsWith("Ti", StringComparison.OrdinalIgnoreCase) ? PdfFontFamily.Serif
            : name.StartsWith("Co", StringComparison.OrdinalIgnoreCase) ? PdfFontFamily.Monospace
            : name.StartsWith("He", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Ar", StringComparison.OrdinalIgnoreCase) ? PdfFontFamily.SansSerif
            : null;

    /// <summary>Gives the dictionary of an annotation read of the document as it is.</summary>
    public PdfDictionary SourceOf(PdfAnnotation annotation) => (annotation switch
    {
        { Id: { } id } => document.GetObject(id),
        { Source: { Holder: { } page, Position: var position } } => document.GetObject(page).AsDictionary().GetArray(AnnotationKeys.Annots)![position],
        _ => document.Pages[annotation.Page].Dictionary.GetArray(AnnotationKeys.Annots)![annotation.Source!.Position],
    }).AsDictionary()!;

    /// <summary>Drafts what an annotation of the file looks like alone: the file has its other entries.</summary>
    private static AnnotationDraft Looking(PdfAnnotation annotation, PdfRectangle area, AnnotationAppearance appearance, PdfOpacity opacity) =>
        new(annotation.Subtype!.Value, area, appearance)
        {
            Need = opacity == PdfOpacity.Opaque ? (13, "the appearance of an annotation") : (14, "the opacity of an annotation"),
        };

    /// <summary>Weighs <paramref name="part"/>, a list or a text of as many <paramref name="numbers"/> or characters, where it is drawn once more.</summary>
    private void Weigh(object part, long numbers)
    {
        if (numbers >= Long && !_drawn.Add(new Part(part)))
        {
            Weigh(numbers, Shared);
        }
    }

    private void Weigh(long numbers, string refusal)
    {
        if (numbers >= Long)
        {
            weighed.Weigh(numbers * DrawingCost, refusal);
        }
    }

    /// <summary>Tells whether any of <paramref name="quads"/> shows, looked through once for all the annotations that name them where they are many.</summary>
    private bool AnyShows(IReadOnlyList<PdfQuad> quads)
    {
        if (quads.Count < Long)
        {
            return quads.Any(Shows);
        }

        if (!_known.TryGetValue(new Part(quads), out var known))
        {
            _known.Add(new Part(quads), known = quads.Any(Shows));
        }

        return known;
    }

    /// <summary>Tells whether <paramref name="quad"/> covers some area, of points an annotation of ours may have.</summary>
    private static bool Shows(PdfQuad quad) => !quad.IsEmpty && IsNear(quad.UpperLeft) && IsNear(quad.UpperRight) && IsNear(quad.LowerLeft) && IsNear(quad.LowerRight);

    private static bool IsNear(PdfPoint point) => Math.Abs(point.X) <= PdfLength.Longest && Math.Abs(point.Y) <= PdfLength.Longest;

    private static bool IsNear(PdfRectangle? area) => area is { } known && IsNear(new PdfPoint(known.Left, known.Bottom)) && IsNear(new PdfPoint(known.Right, known.Top));

    /// <summary>Gives <paramref name="spec"/> the color and the opacity of <paramref name="read"/>, or its own color where that has none.</summary>
    private static T Colored<T>(T spec, PdfMarkupAnnotation read)
        where T : PdfColoredAnnotationSpec => (T)(spec with { Color = read.Color ?? spec.Color, Opacity = read.Opacity });
}
