using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Reads the annotations of <c>annotations-1.json</c>, what a document's listing writes or a person by hand, as annotations to write.
/// </summary>
/// <remarks>
/// What the schema does not let the file say is refused, with its place: a member it does not name, or that the kind of annotation does not have, a value of another type, an annotation
/// without its page or its type. What a document's listing says and the library does not write is left out, with its reason. What another writer would give anew in any case -
/// the object, the appearance, the window of a note - is passed over. Where an annotation that is left out lies, or an answer, is not looked into.
/// </remarks>
internal sealed class AnnotationList
{
    /// <summary>The schema the file follows.</summary>
    private const string Schema = "annotations-1.json";

    /// <summary>The longest list read without <c>--no-limits</c>, which holds it whole: that of a thousand pages annotated takes some megabytes.</summary>
    internal const int MaxLength = 64 * 1024 * 1024;

    /// <summary>
    /// The most annotations read without <c>--no-limits</c>, answers and those left out included. Each added to a page has the page's list read and written again, for a name no other has:
    /// this many on one page take some ten seconds.
    /// </summary>
    internal const int MaxAnnotations = 20_000;

    /// <summary>The most layers named without <c>--no-limits</c>: each has the names of all those of the document read, once (#1485).</summary>
    internal const int MaxLayers = 200;

    /// <summary>The longest name of a layer read without <c>--no-limits</c>: the listing of an annotation gives it whole each time.</summary>
    internal const int MaxLayerName = 250;

    /// <summary>The longest text read without <c>--no-limits</c>: those of an annotation make one object, which a reader refuses past 16 MiB.</summary>
    internal const int MaxText = 1_000_000;

    /// <summary>The most points read without <c>--no-limits</c>, of lines, of strokes and of the corners of quads: each takes some hundred bytes until the document is written.</summary>
    internal const int MaxPoints = 1_000_000;

    /// <summary>Why the answers to an annotation that is left out are.</summary>
    internal const string Unanswered = "what they answer is left out";

    /// <summary>What lifts the bounds, but that of the depth.</summary>
    private const string Remedy = " Run with --no-limits to read past it, for a file you trust.";

    /// <summary>
    /// How deep the file may nest: a listing puts 16 levels of answers one in the other, two levels of JSON each, and three more for the points of a stroke. What it bounds too is how
    /// deep the answers are read, one call in the other.
    /// </summary>
    private const int MaxDepth = 64;

    /// <summary>What every annotation may say, and how it is written.</summary>
    private static readonly FrozenDictionary<string, Shape> Common = new Dictionary<string, Shape>(StringComparer.Ordinal)
    {
        ["page"] = Shape.Number,
        ["type"] = Shape.Text,
        ["object"] = Shape.Object,
        ["name"] = Shape.Text,
        ["area"] = Shape.Array,
        ["by"] = Shape.Text,
        ["about"] = Shape.Text,
        ["saying"] = Shape.Text,
        ["richText"] = Shape.Text,
        ["at"] = Shape.Text,
        ["modified"] = Shape.Text,
        ["repliesTo"] = Shape.Object,
        ["groupedWith"] = Shape.Object,
        ["state"] = Shape.Text,
        ["color"] = Shape.Array,
        ["opacity"] = Shape.Number,
        ["flags"] = Shape.Array,
        ["layer"] = Shape.Text,
        ["appearance"] = Shape.Flag,
        ["replies"] = Shape.Array,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>What an annotation of some kinds alone says.</summary>
    private static readonly FrozenDictionary<string, Shape> Own = new Dictionary<string, Shape>(StringComparer.Ordinal)
    {
        ["quads"] = Shape.Array,
        ["icon"] = Shape.Text,
        ["open"] = Shape.Flag,
        ["paragraph"] = Shape.Flag,
        ["typewritten"] = Shape.Flag,
        ["callout"] = Shape.Array,
        ["calloutEnding"] = Shape.Text,
        ["textArea"] = Shape.Array,
        ["lineWidth"] = Shape.Number,
        ["points"] = Shape.Array,
        ["endings"] = Shape.Array,
        ["fill"] = Shape.Array,
        ["captioned"] = Shape.Flag,
        ["leaders"] = Shape.Number,
        ["strokes"] = Shape.Array,
        ["stamp"] = Shape.Text,
        ["file"] = Shape.Text,
        ["overlay"] = Shape.Text,
        ["target"] = Shape.Object,
        ["parent"] = Shape.Object,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>What says where a link leads.</summary>
    private static readonly FrozenDictionary<string, Shape> OfTarget = new Dictionary<string, Shape>(StringComparer.Ordinal)
    {
        ["page"] = Shape.Number,
        ["fit"] = Shape.Text,
        ["left"] = Shape.Number,
        ["top"] = Shape.Number,
        ["right"] = Shape.Number,
        ["bottom"] = Shape.Number,
        ["zoom"] = Shape.Number,
        ["destination"] = Shape.Text,
        ["file"] = Shape.Text,
        ["attachment"] = Shape.Text,
        ["uri"] = Shape.Text,
        ["action"] = Shape.Text,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The kinds written, by their type: the members of their own they take, and what makes one.</summary>
    private static readonly FrozenDictionary<PdfAnnotationSubtype, Kind> Kinds = new Dictionary<PdfAnnotationSubtype, Kind>
    {
        [PdfAnnotationSubtype.Text] = new(["icon", "open"], static (list, at) => list.Note(at)),
        [PdfAnnotationSubtype.Highlight] = new(["quads"], static (list, at) => PdfHighlight.Over(list.QuadsOf(at))),
        [PdfAnnotationSubtype.Underline] = new(["quads"], static (list, at) => PdfUnderline.Over(list.QuadsOf(at))),
        [PdfAnnotationSubtype.StrikeOut] = new(["quads"], static (list, at) => PdfStrikeOut.Over(list.QuadsOf(at))),
        [PdfAnnotationSubtype.Squiggly] = new(["quads"], static (list, at) => PdfSquiggly.Over(list.QuadsOf(at))),
        [PdfAnnotationSubtype.Caret] = new(["paragraph"], static (list, at) => list.Caret(at)),
        [PdfAnnotationSubtype.FreeText] = new(["typewritten", "callout", "calloutEnding", "textArea"], static (list, at) => list.FreeText(at)),
        [PdfAnnotationSubtype.Square] = new(["lineWidth", "fill"], static (list, at) => PdfSquare.In(list.AreaOf(at))),
        [PdfAnnotationSubtype.Circle] = new(["lineWidth", "fill"], static (list, at) => PdfCircle.In(list.AreaOf(at))),
        [PdfAnnotationSubtype.Line] = new(["lineWidth", "points", "endings", "fill", "captioned", "leaders"], static (list, at) => list.Line(at)),
        [PdfAnnotationSubtype.Polygon] = new(["lineWidth", "points", "fill"], static (list, at) => PdfPolygon.Through(list.PointsOf(at))),
        [PdfAnnotationSubtype.PolyLine] = new(["lineWidth", "points", "endings", "fill"], static (list, at) => list.Polyline(at)),
        [PdfAnnotationSubtype.Ink] = new(["lineWidth", "strokes"], static (list, at) => list.Ink(at)),
        [PdfAnnotationSubtype.Link] = new(["quads", "target"], static (list, at) => list.Link(at)),
    }.ToFrozenDictionary(EqualityComparer<PdfAnnotationSubtype>.Default);

    private static readonly (string Name, PdfAnnotationFlags Value)[] Flags =
        [.. Enum.GetValues<PdfAnnotationFlags>().Where(static flag => flag != PdfAnnotationFlags.None).Select(static flag => (flag.ToString(), flag))];

    /// <summary>The types written, for a message.</summary>
    private static readonly string Written = string.Join(", ", Kinds.Keys.Select(static type => type.Value).Order(StringComparer.Ordinal));

    private readonly PlanReader _reader;
    private readonly bool _isUnbounded;
    private readonly List<LeftOut> _leftOut = [];

    /// <summary>The names given on each page.</summary>
    private readonly HashSet<(PdfPageIndex Page, PdfAnnotationName Name)> _names = [];
    private readonly HashSet<string> _layers = new(StringComparer.Ordinal);
    private int _count;
    private int _points;

    private AnnotationList(PlanReader reader, bool isUnbounded) => (_reader, _isUnbounded) = (reader, isUnbounded);

    /// <summary>How a member is written, looked at even where what it says is not used.</summary>
    private enum Shape
    {
        Text,
        Flag,
        Number,
        Array,
        Object,
    }

    /// <summary>Reads the annotations of the file at <paramref name="path"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="isUnbounded">Whether it is read past every bound but that of its depth.</param>
    /// <exception cref="ToolInputException">The file cannot be read, or is past <see cref="MaxLength"/>.</exception>
    /// <exception cref="ToolUsageException">It is not JSON, or does not follow the schema, or is past another bound.</exception>
    public static PlannedAnnotations Read(string path, bool isUnbounded) => PlanFile.Read(
        path,
        Schema,
        (reader, root, _) => new AnnotationList(reader, isUnbounded).ReadRoot(root),
        "list of annotations",
        isUnbounded ? new PlanBounds(Array.MaxLength - 1, MaxDepth) : new PlanBounds(MaxLength, MaxDepth, Remedy));

    private PlannedAnnotations ReadRoot(JsonElement root)
    {
        _reader.Expect(root, JsonValueKind.Object, "the list");
        JsonElement? listed = null;

        foreach (var member in root.EnumerateObject())
        {
            switch (member.Name)
            {
                case "$schema":
                    _ = _reader.String(member.Value, member.Name);
                    break;
                case "version":
                    _ = _reader.Integer(member.Value, member.Name, 1, 1);
                    break;
                case "isComplete":
                    if (!_reader.Boolean(member.Value, member.Name))
                    {
                        // Whoever carries notes to another copy would lose some, and hear of it once the file is written.
                        throw _reader.Invalid(
                            member.Name,
                            "is false: a limit of the reader left annotations of the document out of the list. List them again with --no-limits, or take this member out to add those the list has.");
                    }

                    break;
                case "annotations":
                    listed = member.Value;
                    break;
                default:
                    throw _reader.Unknown(member.Name, "the list");
            }
        }

        var annotations = new List<PlannedAnnotation>();
        _ = _reader.Items(listed ?? throw _reader.Invalid("the list", "has no annotations."), "annotations", (item, where) =>
        {
            if (Annotation(new Place(item, where)) is { } annotation)
            {
                annotations.Add(annotation);
            }

            return 0;
        });

        // Page after page, those of a page in the order of the file: the document reads the names of a page again each time another was added to.
        return new PlannedAnnotations([.. annotations.OrderBy(static annotation => annotation.Page.Value)], _leftOut);
    }

    private PlannedAnnotation? Annotation(Place at)
    {
        Count(at);
        _reader.Expect(at.Element, JsonValueKind.Object, at.Where);
        CheckMembers(at);
        var page = at.Element.TryGetProperty("page", out var number)
            ? PageOf(number, at.Of("page"))
            : throw _reader.Invalid(at.Where, "names no page: give the page it is on, counted from 1.");

        if (TextOf(at, "type") is not { } named)
        {
            if (!IsListed(at))
            {
                throw _reader.Invalid(at.Where, $"names no type: give its type, one of {Written}.");
            }

            LeaveOutWhole(at, "the document gives it no type");
            return null;
        }

        if (!PdfAnnotationSubtype.TryCreate(named, out var type) || !PdfAnnotationSubtype.KnownValues.Contains(type))
        {
            // One that a document has is no error of whoever adds the list.
            if (!IsListed(at))
            {
                throw _reader.Invalid(at.Of("type"), $"is '{named.Shortened(PlanReader.Shown).Printable()}', none of {Written}, nor another type ISO 32000 names.");
            }

            LeaveOutWhole(at, "it is of a type ISO 32000 does not name");
            return null;
        }

        if (!Kinds.TryGetValue(type, out var kind))
        {
            // A popup is the window of another annotation, which gets one of its own.
            if (type != PdfAnnotationSubtype.Popup)
            {
                LeaveOutWhole(
                    at,
                    type == PdfAnnotationSubtype.Stamp ? "the list does not say what a stamp draws: adpdf stamp --as-annotation puts one"
                    : type == PdfAnnotationSubtype.FileAttachment ? "the list does not have the file a pin holds"
                    : type == PdfAnnotationSubtype.Widget ? "the face of a form field goes with its field, which the list does not have"
                    : $"an annotation of type {type} is not written");
            }

            return null;
        }

        foreach (var member in at.Element.EnumerateObject())
        {
            if (Own.ContainsKey(member.Name) && !kind.Members.Contains(member.Name))
            {
                throw _reader.Invalid(at.Where, $"has a member '{member.Name}', which an annotation of type {type} does not take.");
            }
        }

        if (at.Element.TryGetProperty("repliesTo", out _))
        {
            LeaveOutWhole(at, "it answers an annotation it is not listed in the replies of");
            return null;
        }

        var flags = FlagsOf(at);

        if (IsNeverSeen(flags))
        {
            LeaveOutWhole(at, "it is neither shown nor printed, and one added would be");
            return null;
        }

        PdfAnnotationSpec annotation;
        var before = _leftOut.Count;

        try
        {
            annotation = WithCommon(kind.Make(this, at), at, flags);
        }
        catch (ArgumentException exception)
        {
            // What the library does not write: an area that covers nothing, points at one place. What was said of its members goes with it.
            _leftOut.RemoveRange(before, _leftOut.Count - before);
            LeaveOutWhole(at, Reason(exception));
            return null;
        }

        annotation = annotation with { Name = NameOf(at, page) };
        var answers = AnswersOf(at, page);

        if (answers.Count > 0 && annotation is not PdfMarkupAnnotationSpec)
        {
            LeaveOut(at.Of("replies"), "a link is not answered");
            answers = [];
        }

        return new PlannedAnnotation(at.Where, page, annotation, answers);
    }

    private List<PlannedAnswer> AnswersOf(Place answered, PdfPageIndex page)
    {
        var answers = new List<PlannedAnswer>();

        if (!answered.Element.TryGetProperty("replies", out var replies))
        {
            return answers;
        }

        var count = 0;

        foreach (var reply in replies.EnumerateArray())
        {
            var at = new Place(reply, string.Create(CultureInfo.InvariantCulture, $"{answered.Where}.replies[{count++}]"));
            Count(at);
            _reader.Expect(reply, JsonValueKind.Object, at.Where);
            CheckMembers(at);
            var state = TextOf(at, "state");

            if (state is not null && !(PdfReviewState.TryCreate(state, out var given) && PdfReviewState.KnownValues.Contains(given)))
            {
                LeaveOutWhole(at, "it gives a state that ISO 32000 does not name");
                continue;
            }

            if (state is null && string.IsNullOrWhiteSpace(TextOf(at, "saying")))
            {
                LeaveOutWhole(at, "it answers with neither a text nor a state");
                continue;
            }

            // A state is hidden by most who write one, and shown with what it answers.
            if (state is null && IsNeverSeen(FlagsOf(at)))
            {
                LeaveOutWhole(at, "it is neither shown nor printed, and one added would be");
                continue;
            }

            LeaveOutLooks(at, TextOf(at, "saying"));

            LeaveOutLooksOfAnswer(at, isState: state is not null);

            var said = PdfReply.CreateBuilder().Build() with
            {
                Contents = TextOf(at, "saying"),
                Author = TextOf(at, "by"),
                Subject = TextOf(at, "about"),
                Date = DateOf(at),
                Name = NameOf(at, page),
            };
            var below = AnswersOf(at, page);
            answers.Add(state is null ? new PlannedReply(at.Where, said, below) : new PlannedReview(at.Where, said, PdfReviewState.Create(state), below));
        }

        return answers;
    }

    private void Count(Place at)
    {
        _count++;
        Bound(_count, MaxAnnotations, at.Where, "annotations a list may have");
    }

    private void Bound(int count, int most, string where, string what)
    {
        if (count > most && !_isUnbounded)
        {
            throw _reader.Invalid(where, string.Create(CultureInfo.InvariantCulture, $"is past the {most} {what}.{Remedy}"));
        }
    }

    /// <summary>Refuses a member the schema does not name, and a value that is not as its member's is, whether what it says is written or not.</summary>
    private void CheckMembers(Place at)
    {
        foreach (var member in at.Element.EnumerateObject())
        {
            Check(member.Value, Common.TryGetValue(member.Name, out var shape) || Own.TryGetValue(member.Name, out shape) ? shape : throw _reader.Unknown(member.Name, at.Where), at, member.Name);

            switch (member.Name)
            {
                case "page":
                    _ = PageOf(member.Value, at.Of("page"));
                    break;
                case "area":
                    _ = AreaOf(at);
                    break;
                case "at" or "modified":
                    _ = _reader.Date(member.Value, at.Of(member.Name));
                    break;
                case "color":
                    _ = ColorOf(at, "color");
                    break;
                case "opacity":
                    _ = OpacityOf(at);
                    break;
                case "flags":
                    _ = FlagsOf(at);
                    break;
                default:
                    break;
            }
        }
    }

    private void Check(JsonElement value, Shape shape, Place at, string member)
    {
        switch (shape)
        {
            case Shape.Text:
                Bound(_reader.String(value, at.Of(member)).Length, member == "layer" ? MaxLayerName : MaxText, at.Of(member), member == "layer" ? "characters the name of a layer may have" : "characters a text may have");
                break;
            case Shape.Flag:
                _ = _reader.Boolean(value, at.Of(member));
                break;
            case Shape.Number:
                _ = _reader.Number(value, at.Of(member));
                break;
            case Shape.Array:
                _reader.Expect(value, JsonValueKind.Array, at.Of(member));
                break;
            default:
                _reader.Expect(value, JsonValueKind.Object, at.Of(member));
                break;
        }
    }

    /// <summary>Gives <paramref name="annotation"/> with what every kind says.</summary>
    private PdfAnnotationSpec WithCommon(PdfAnnotationSpec annotation, Place at, PdfAnnotationFlags flags)
    {
        var layer = TextOf(at, "layer");

        if (layer is { Length: 0 })
        {
            LeaveOut(at.Of("layer"), "a layer without a name is not found by it");
        }

        if (layer is { Length: > 0 } && _layers.Add(layer))
        {
            Bound(_layers.Count, MaxLayers, at.Of("layer"), "layers a list may name");
        }

        // An icon keeps its size and stays upright in every note the library writes.
        var written = PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView | PdfAnnotationFlags.Locked
            | (annotation is PdfNote ? PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate : PdfAnnotationFlags.None);

        foreach (var (name, flag) in Flags)
        {
            if (flags.HasFlag(flag) && !written.HasFlag(flag))
            {
                LeaveOut(at.Of("flags"), $"the flag {name} is not written");
            }
        }

        if (at.Element.TryGetProperty("groupedWith", out _))
        {
            LeaveOut(at.Of("groupedWith"), "annotations are written each by itself, not as a group");
        }

        if (at.Element.TryGetProperty("state", out _))
        {
            LeaveOut(at.Of("state"), "a state is given by a reply");
        }

        LeaveOutLooks(at, TextOf(at, "saying") ?? (annotation is PdfFreeText ? TextOf(at, "richText") : null));
        var given = annotation with
        {
            Date = DateOf(at),
            Layer = layer is { Length: > 0 } ? PdfLayerName.Create(layer) : null,
            IsLocked = flags.HasFlag(PdfAnnotationFlags.Locked),
            Visibility = flags.HasFlag(PdfAnnotationFlags.NoView) ? PdfVisibility.OnlyWhenPrinted
                : flags.HasFlag(PdfAnnotationFlags.Print) ? PdfVisibility.EverywhereAlike
                : PdfVisibility.OnlyOnScreen,
        };

        // A free text is made with what it says.
        given = given is PdfFreeText ? given : given with { Contents = TextOf(at, "saying") };

        if (given is not PdfMarkupAnnotationSpec markup)
        {
            foreach (var member in (ReadOnlySpan<string>)["by", "about", "opacity", "color"])
            {
                if (at.Element.TryGetProperty(member, out _))
                {
                    LeaveOut(at.Of(member), $"a link is written without '{member}'");
                }
            }

            return given;
        }

        markup = markup with { Author = TextOf(at, "by"), Subject = TextOf(at, "about"), Opacity = OpacityOf(at) };

        if (markup is PdfColoredAnnotationSpec colored)
        {
            if (ColorOf(at, "color") is { } color)
            {
                markup = colored with { Color = color };
            }
            else if (IsListed(at))
            {
                LeaveOut(at.Of("color"), "the document gives it no color: it is written in the library's");
            }
        }

        if (markup is not PdfShape shape)
        {
            return markup;
        }

        shape = NumberOf(at, "lineWidth") switch
        {
            null => shape,
            0 => WithoutWidth(shape, at),
            { } width => shape with { LineWidth = LengthOf(width) },
        };
        return shape is PdfFilledShape filled && ColorOf(at, "fill") is { } fill ? filled with { Fill = fill } : shape;
    }

    private PdfShape WithoutWidth(PdfShape shape, Place at)
    {
        LeaveOut(at.Of("lineWidth"), "a shape is drawn with a line, 1 thick where the list says 0");
        return shape;
    }

    /// <exception cref="ArgumentException">It is no length, which leaves the annotation out.</exception>
    private static PdfLength LengthOf(double value) => PdfLength.TryCreate(value, out var length, out var refused) ? length : throw new ArgumentException(refused.ErrorMessage);

    /// <summary>Says that the looks of a text and the date of its last change are not written, where the list gives them.</summary>
    /// <param name="at">The annotation, or the answer.</param>
    /// <param name="said">What is written of its text; null for none.</param>
    private void LeaveOutLooks(Place at, string? said)
    {
        if (TextOf(at, "richText") is { } rich && rich.ReplaceLineEndings("\n") != said?.ReplaceLineEndings("\n"))
        {
            LeaveOut(at.Of("richText"), "a text is written as 'saying' has it, or 'richText' for a free text without one");
        }

        if (at.Element.TryGetProperty("modified", out _))
        {
            LeaveOut(at.Of("modified"), "an annotation is written with one date, 'at'");
        }
    }

    /// <summary>Says what an answer, which is written as a note with the looks of the library, had of its own.</summary>
    /// <param name="at">The answer.</param>
    /// <param name="isState">Whether it gives a state, whose icon, window and visibility nobody sees: a viewer shows the state with what it answers.</param>
    private void LeaveOutLooksOfAnswer(Place at, bool isState)
    {
        if (TextOf(at, "type") is { } type && type != PdfAnnotationSubtype.Text.Value)
        {
            LeaveOut(at.Of("type"), "an answer is written as a note, with no place of its own on the page");
        }

        foreach (var member in (ReadOnlySpan<string>)["color", "opacity", "layer"])
        {
            if (at.Element.TryGetProperty(member, out _))
            {
                LeaveOut(at.Of(member), $"an answer is written without '{member}'");
            }
        }

        var flags = FlagsOf(at);

        if (flags.HasFlag(PdfAnnotationFlags.Locked))
        {
            LeaveOut(at.Of("flags"), "the flag Locked is not written");
        }

        if (isState)
        {
            return;
        }

        if (TextOf(at, "icon") is { } icon && icon != PdfNoteIcon.Note.Value)
        {
            LeaveOut(at.Of("icon"), "an answer is written without 'icon'");
        }

        if (FlagOf(at, "open"))
        {
            LeaveOut(at.Of("open"), "the window of an answer is written closed");
        }

        if (!flags.HasFlag(PdfAnnotationFlags.Print) || flags.HasFlag(PdfAnnotationFlags.NoView))
        {
            LeaveOut(at.Of("flags"), "an answer is written to be shown and printed");
        }

        foreach (var (name, flag) in Flags)
        {
            if (flags.HasFlag(flag) && !(PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView | PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate | PdfAnnotationFlags.Locked).HasFlag(flag))
            {
                LeaveOut(at.Of("flags"), $"the flag {name} is not written");
            }
        }
    }

    /// <summary>Says whether a document's listing wrote the annotation, rather than a person: it says of each whether it has an appearance.</summary>
    private static bool IsListed(Place at) => at.Element.TryGetProperty("appearance", out _);

    private static bool IsNeverSeen(PdfAnnotationFlags flags) =>
        flags.HasFlag(PdfAnnotationFlags.Hidden) || (flags.HasFlag(PdfAnnotationFlags.NoView) && !flags.HasFlag(PdfAnnotationFlags.Print));

    private PdfPageIndex PageOf(JsonElement value, string where) => (PdfPageIndex)(int)(_reader.Integer(value, where, 1, int.MaxValue) - 1);

    private PdfNote Note(Place at)
    {
        var area = AreaOf(at);
        var note = PdfNote.At(area.Left, area.Top) with { IsOpen = FlagOf(at, "open") };

        if (TextOf(at, "icon") is not { } icon)
        {
            return note;
        }

        return PdfNoteIcon.TryCreate(icon, out var named) ? note with { Icon = named } : throw _reader.Invalid(at.Of("icon"), $"is '{icon.Shortened(PlanReader.Shown).Printable()}', which is no PDF name.");
    }

    /// <summary>Reads a caret, whose mark is as high as its area, and at the area's middle; at its left where the sign of a paragraph is beside it.</summary>
    private PdfCaret Caret(Place at)
    {
        var area = AreaOf(at);
        var isParagraph = FlagOf(at, "paragraph");
        var x = area.Left + ((isParagraph ? Math.Min(area.Width, area.Height) : area.Width) / 2);
        return PdfCaret.At(x, area.Top) with { Height = LengthOf(area.Height), IsParagraph = isParagraph };
    }

    private PdfFreeText FreeText(Place at)
    {
        var said = TextOf(at, "saying") ?? TextOf(at, "richText") ?? string.Empty;
        var text = PdfFreeText.In(at.Element.TryGetProperty("textArea", out var box) ? Rectangle(box, at.Of("textArea")) : AreaOf(at), said);
        var isTypewritten = FlagOf(at, "typewritten");
        var callout = at.Element.TryGetProperty("callout", out var line) ? Points(line, at.Of("callout")) : [];

        // The color of a free text is that of its background, which a frame has.
        if (ColorOf(at, "color") is { } color)
        {
            text = text with { Frame = new PdfLineFrame { Color = color, Fill = color, Padding = 0 } };
        }

        return callout.Length > 0 ? text with { Kind = new PdfCalloutFreeText(callout[0]) { Ending = EndingOf(TextOf(at, "calloutEnding"), PdfLineEnding.OpenArrow, at.Of("calloutEnding")) } }
            : isTypewritten ? text with { Kind = PdfFreeTextKind.Typewritten }
            : text;
    }

    private PdfLine Line(Place at)
    {
        var points = PointsOf(at);
        var (start, end) = EndingsOf(at);

        return points.Length == 2
            ? PdfLine.Between(points[0], points[1]) with { StartEnding = start, EndEnding = end, IsCaptioned = FlagOf(at, "captioned"), LeaderLength = NumberOf(at, "leaders") ?? 0 }
            : throw new ArgumentException("A line goes from a point to another.");
    }

    private PdfPolyline Polyline(Place at)
    {
        var (start, end) = EndingsOf(at);
        return PdfPolyline.Through(PointsOf(at)) with { StartEnding = start, EndEnding = end };
    }

    private PdfInk Ink(Place at)
    {
        if (!at.Element.TryGetProperty("strokes", out var given))
        {
            throw NoPlace("strokes");
        }

        var strokes = new List<IReadOnlyList<PdfPoint>>(given.GetArrayLength());

        foreach (var stroke in given.EnumerateArray())
        {
            strokes.Add(Points(stroke, string.Create(CultureInfo.InvariantCulture, $"{at.Where}.strokes[{strokes.Count}]")));
        }

        return PdfInk.Along(strokes);
    }

    private PdfLink Link(Place at)
    {
        if (!at.Element.TryGetProperty("target", out var given))
        {
            throw new ArgumentException("The list does not say where it leads.");
        }

        var target = TargetOf(new Place(given, at.Of("target")));
        return at.Element.TryGetProperty("quads", out _) ? PdfLink.Over(QuadsOf(at), target) : PdfLink.In(AreaOf(at), target);
    }

    private PdfLinkTarget TargetOf(Place at)
    {
        foreach (var member in at.Element.EnumerateObject())
        {
            Check(member.Value, OfTarget.TryGetValue(member.Name, out var shape) ? shape : throw _reader.Unknown(member.Name, at.Where), at, member.Name);
        }

        var (file, attachment, uri, action) = (TextOf(at, "file"), TextOf(at, "attachment"), TextOf(at, "uri"), TextOf(at, "action"));
        var destination = DestinationOf(at);
        var places = (file is null ? 0 : 1) + (attachment is null ? 0 : 1) + (uri is null ? 0 : 1) + (action is null ? 0 : 1);

        if (places > 1 || ((uri ?? action) is not null && destination is not null))
        {
            throw _reader.Invalid(at.Where, "leads to several places: give a page or a destination, of the document, of a file or of an attachment, or a uri.");
        }

        return action is not null ? throw new ArgumentException($"It runs an action, {action.Shortened(40)}, which the list names without holding it.")
            : uri is not null ? PdfLinkTarget.ToUri(uri)
            : file is not null ? PdfLinkTarget.ToRemote(file, destination)
            : attachment is not null ? PdfLinkTarget.ToEmbedded(attachment, destination)
            : destination switch
            {
                PdfDestination page => PdfLinkTarget.ToPage(page),
                string name => PdfLinkTarget.ToNamedDestination(name),
                null => throw _reader.Invalid(at.Where, "leads nowhere: give a page, a destination, a file, an attachment or a uri."),
            };
    }

    private PdfRemoteDestination DestinationOf(Place at)
    {
        var name = TextOf(at, "destination");

        if (!at.Element.TryGetProperty("page", out var number))
        {
            foreach (var member in (ReadOnlySpan<string>)["fit", "left", "top", "right", "bottom", "zoom"])
            {
                if (at.Element.TryGetProperty(member, out _))
                {
                    throw _reader.Invalid(at.Where, $"says how a page is shown, '{member}', and gives no page.");
                }
            }

            return name is null ? default(PdfRemoteDestination) : name;
        }

        if (name is not null)
        {
            throw _reader.Invalid(at.Where, "gives a page and a destination: a link leads to one.");
        }

        var fit = TextOf(at, "fit") ?? PdfDestinationFit.Fit.Value;
        var zoom = NumberOf(at, "zoom");
        return new PdfDestination(PageOf(number, at.Of("page")))
        {
            Fit = PdfDestinationFit.TryCreate(fit, out var known) ? known : throw _reader.Invalid(at.Of("fit"), $"is '{fit.Shortened(PlanReader.Shown).Printable()}', none of {string.Join(", ", PdfDestinationFit.KnownValues)}."),
            Left = NumberOf(at, "left"),
            Top = NumberOf(at, "top"),
            Right = NumberOf(at, "right"),
            Bottom = NumberOf(at, "bottom"),

            // 0 keeps the viewer's, as null does.
            Zoom = zoom is null or 0 ? null : PdfMagnification.TryCreate(zoom.Value, out var magnification) ? magnification : throw _reader.Invalid(at.Of("zoom"), "is no magnification: a number above 0, 1 for 100 %."),
        };
    }

    private PdfAnnotationFlags FlagsOf(Place at)
    {
        if (!at.Element.TryGetProperty("flags", out var given))
        {
            // A person who writes none has it seen everywhere, as the library does.
            return PdfAnnotationFlags.Print;
        }

        var flags = PdfAnnotationFlags.None;
        var count = 0;

        foreach (var flag in given.EnumerateArray())
        {
            flags |= _reader.Choice(flag, string.Create(CultureInfo.InvariantCulture, $"{at.Where}.flags[{count++}]"), Flags);
        }

        return flags;
    }

    private PdfAnnotationName? NameOf(Place at, PdfPageIndex page)
    {
        if (TextOf(at, "name") is not { } text)
        {
            return null;
        }

        if (!PdfAnnotationName.TryCreate(text, out var name))
        {
            throw _reader.Invalid(at.Of("name"), $"is '{text.Shortened(PlanReader.Shown).Printable()}', which names no annotation: a text that is not empty and holds no control character.");
        }

        if (_names.Add((page, name)))
        {
            return name;
        }

        LeaveOut(at.Of("name"), "another annotation of the page has the name in the list: a name is made up in its place");
        return null;
    }

    private DateTimeOffset? DateOf(Place at) => at.Element.TryGetProperty("at", out var date) ? _reader.Date(date, at.Of("at")) : null;

    private string? TextOf(Place at, string member) => at.Element.TryGetProperty(member, out var text) ? _reader.String(text, at.Of(member)) : null;

    private static bool FlagOf(Place at, string member) => at.Element.TryGetProperty(member, out var flag) && flag.GetBoolean();

    private double? NumberOf(Place at, string member) => at.Element.TryGetProperty(member, out var number) ? _reader.Number(number, at.Of(member)) : null;

    private PdfOpacity OpacityOf(Place at) => NumberOf(at, "opacity") is not { } opacity ? PdfOpacity.Opaque
        : PdfOpacity.TryCreate(opacity, out var given) ? given
        : throw _reader.Invalid(at.Of("opacity"), "is no number from 0 to 1.");

    private PdfColor? ColorOf(Place at, string member)
    {
        if (!at.Element.TryGetProperty(member, out var given))
        {
            return null;
        }

        var amounts = Numbers(given, at.Of(member));

        return amounts.Length is not (1 or 3 or 4) || Array.Exists(amounts, static amount => amount is < 0 or > 1)
            ? throw _reader.Invalid(at.Of(member), "is no color: one amount of gray, three of red, green and blue or four of cyan, magenta, yellow and black, each from 0 to 1.")
            : amounts.Length switch
            {
                1 => new PdfGrayColor(amounts[0]),
                3 => new PdfRgbColor(amounts[0], amounts[1], amounts[2]),
                _ => new PdfCmykColor(amounts[0], amounts[1], amounts[2], amounts[3]),
            };
    }

    private PdfRectangle AreaOf(Place at) => at.Element.TryGetProperty("area", out var area) ? Rectangle(area, at.Of("area")) : throw NoPlace("area");

    private PdfRectangle Rectangle(JsonElement value, string where) => Numbers(value, where) is [var left, var bottom, var right, var top]
        ? new PdfRectangle(left, bottom, right, top)
        : throw _reader.Invalid(where, "is not four numbers: left, bottom, right and top.");

    /// <summary>Gives the pieces of lines an annotation lies over, or its area where the list gives none.</summary>
    private PdfQuad[] QuadsOf(Place at)
    {
        if (!at.Element.TryGetProperty("quads", out var given))
        {
            return [new PdfQuad(AreaOf(at))];
        }

        var quads = new PdfQuad[given.GetArrayLength()];
        var count = 0;

        foreach (var quad in given.EnumerateArray())
        {
            var where = string.Create(CultureInfo.InvariantCulture, $"{at.Where}.quads[{count}]");
            quads[count++] = Points(quad, where) is [var upperLeft, var upperRight, var lowerLeft, var lowerRight]
                ? new PdfQuad(upperLeft, upperRight, lowerLeft, lowerRight)
                : throw _reader.Invalid(where, "is not four points: the upper left, upper right, lower left and lower right corners.");
        }

        return quads;
    }

    private (PdfLineEnding Start, PdfLineEnding End) EndingsOf(Place at)
    {
        if (!at.Element.TryGetProperty("endings", out var given))
        {
            return (PdfLineEnding.None, PdfLineEnding.None);
        }

        var where = at.Of("endings");
        return given.GetArrayLength() == 2
            ? (EndingOf(_reader.String(given[0], $"{where}[0]"), PdfLineEnding.None, $"{where}[0]"), EndingOf(_reader.String(given[1], $"{where}[1]"), PdfLineEnding.None, $"{where}[1]"))
            : throw _reader.Invalid(where, "is not two endings: that of the start and that of the end.");
    }

    private PdfLineEnding EndingOf(string? name, PdfLineEnding absent, string where)
    {
        if (name is null)
        {
            return absent;
        }

        if (PdfLineEnding.TryCreate(name, out var ending) && PdfLineEnding.KnownValues.Contains(ending))
        {
            return ending;
        }

        LeaveOut(where, "a line is ended with what ISO 32000 names alone: None was taken");
        return PdfLineEnding.None;
    }

    private PdfPoint[] PointsOf(Place at) => at.Element.TryGetProperty("points", out var points) ? Points(points, at.Of("points")) : throw NoPlace("points");

    private PdfPoint[] Points(JsonElement value, string where)
    {
        _reader.Expect(value, JsonValueKind.Array, where);
        var points = new PdfPoint[value.GetArrayLength()];

        // A stroke without a point is kept too, and takes no less.
        _points += int.Max(points.Length, 1);
        Bound(_points, MaxPoints, where, "points a list may have");
        var count = 0;

        foreach (var point in value.EnumerateArray())
        {
            points[count++] = point.ValueKind == JsonValueKind.Array && point.GetArrayLength() == 2
                && point[0].ValueKind == JsonValueKind.Number && point[0].TryGetDouble(out var x) && double.IsFinite(x)
                && point[1].ValueKind == JsonValueKind.Number && point[1].TryGetDouble(out var y) && double.IsFinite(y)
                ? new PdfPoint(x, y)
                : throw _reader.Invalid(string.Create(CultureInfo.InvariantCulture, $"{where}[{count - 1}]"), "is not a point: its x and its y, two finite numbers.");
        }

        return points;
    }

    private double[] Numbers(JsonElement value, string where)
    {
        _reader.Expect(value, JsonValueKind.Array, where);

        // The longest a color or an area takes, and one more, which refuses it.
        var numbers = new double[Math.Min(value.GetArrayLength(), 5)];

        for (var at = 0; at < numbers.Length; at++)
        {
            numbers[at] = _reader.Number(value[at], string.Create(CultureInfo.InvariantCulture, $"{where}[{at}]"));
        }

        return numbers;
    }

    /// <summary>Leaves an annotation out, and says so of what answers it, which someone wrote too.</summary>
    private void LeaveOutWhole(Place at, string reason)
    {
        LeaveOut(at.Where, reason);

        if (at.Element.TryGetProperty("replies", out var replies) && replies.GetArrayLength() > 0)
        {
            LeaveOut(at.Of("replies"), Unanswered);
        }
    }

    private void LeaveOut(string where, string reason) => _leftOut.Add(new LeftOut(where, reason));

    /// <summary>Gives the library's reason as one of ours: no capital, no period.</summary>
    internal static string Reason(ArgumentException exception)
    {
        var message = MarkRefusals.PagesFromOne(exception.WithoutParameter());
        return $"{char.ToLowerInvariant(message[0])}{message.AsSpan(1).TrimEnd('.')}";
    }

    private static ArgumentException NoPlace(string member) => new($"The list does not say where it lies: it has no '{member}'.");

    /// <summary>A kind of annotation that is written.</summary>
    /// <param name="Members">What it says that not every kind does.</param>
    /// <param name="Make">Makes one, without what every kind says; an <see cref="ArgumentException"/> tells what cannot be written.</param>
    private sealed record Kind(string[] Members, Func<AnnotationList, Place, PdfAnnotationSpec> Make);

    /// <summary>An object of the file, and where it is in it.</summary>
    private readonly record struct Place(JsonElement Element, string Where)
    {
        public string Of(string member) => $"{Where}.{member}";
    }
}
