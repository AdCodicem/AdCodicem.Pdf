using System.Text.Json;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Writes annotations as the JSON <c>docs/website/static/schemas/annotations-1.json</c> describes, member by member. Of a page it holds which
/// annotation answers which, by their places in the page's array, and reads each annotation as it writes it.
/// </summary>
internal static class AnnotationJson
{
    /// <summary>Where the schema the JSON follows is published, which the JSON names under <c>$schema</c>.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/annotations-1.json";

    /// <summary>The version of the form.</summary>
    private const int Version = 1;

    /// <summary>How deep replies are written in what they answer: what every reader of JSON takes, most stopping at 64 levels.</summary>
    private const int Levels = 16;

    /// <summary>How many points a quad has.</summary>
    private const int QuadPoints = 4;

    /// <summary>How many lines a point takes: its two numbers and what opens and closes it.</summary>
    private const int PointLines = 4;

    /// <summary>How deep in an annotation the numbers of its points are: in the annotation, its list, a stroke or a quad, and the point.</summary>
    private const int PointDepth = 4;

    /// <summary>What a text is long from, in characters: a shorter one is weighed once it is written.</summary>
    private const int LongText = 1 << 16;

    /// <summary>What a character written as an escape takes, in bytes: <c>\u2028</c>.</summary>
    private const int EscapeLength = 6;

    /// <summary>What the writer holds before it is flushed, in bytes.</summary>
    private const int FlushedLength = 1 << 16;

    private static readonly (PdfAnnotationFlags Flag, string Name)[] Flags =
    [
        .. Enum.GetValues<PdfAnnotationFlags>().Where(static flag => flag != PdfAnnotationFlags.None).Select(static flag => (flag, flag.ToString())),
    ];

    /// <summary>Writes the annotations of <paramref name="pages"/>, whose values <paramref name="values"/> reads.</summary>
    public static void Write(PdfAnnotationCollection annotations, IEnumerable<PdfPage> pages, AnnotationValues values, Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteNumber("version", Version);
        writer.WriteStartArray("annotations");

        foreach (var page in pages)
        {
            values.Clear();
            Write(annotations, page, values, writer);

            if (values.IsSpent)
            {
                break;
            }
        }

        writer.WriteEndArray();

        if (values.IsSpent || values.IsCutByGuard || annotations.LacksPages)
        {
            // Last: what a guard cuts is known once it is met, and nothing is read twice nor held.
            writer.WriteBoolean("isComplete", false);
        }

        writer.WriteEndObject();
    }

    private static void Write(PdfAnnotationCollection annotations, PdfPage page, AnnotationValues values, Utf8JsonWriter writer)
    {
        var entries = annotations.EntriesOf(page, values).ToList();
        var (parents, replies) = ThreadsOf(entries);
        var written = new bool[entries.Count];
        var pending = new Stack<(int Entry, bool IsOpened)>();

        // The heads of the threads, then what no head leads to: the replies of a circle, and those below the last level.
        for (var pass = 0; pass < 2; pass++)
        {
            for (var head = 0; head < entries.Count; head++)
            {
                if (written[head] || (pass == 0 && parents[head] >= 0))
                {
                    continue;
                }

                pending.Push((head, false));
                var level = 0;

                while (pending.TryPop(out var next))
                {
                    if (next.IsOpened)
                    {
                        writer.WriteEndArray();
                        writer.WriteEndObject();
                        level--;
                        continue;
                    }

                    written[next.Entry] = true;

                    var (length, weight) = (LengthOf(writer), values.Weight);

                    if (annotations.Read(page.Index, page.Id, entries[next.Entry].Entry, entries[next.Entry].Position, values) is not { } annotation
                        || !values.TakeWritten(IndentsOf(annotation, writer) + TextsOf(annotation), weight))
                    {
                        // There is no room for more: what is open is closed.
                        continue;
                    }

                    writer.WriteStartObject();
                    Write(annotation, writer, isNested: level > 0);
                    var open = false;

                    if (level < Levels - 1 && replies.TryGetValue(next.Entry, out var below))
                    {
                        // Pushed last first, to be written in the page's order.
                        for (var i = below.Count - 1; i >= 0; i--)
                        {
                            if (written[below[i]])
                            {
                                continue;
                            }

                            if (!open)
                            {
                                open = true;
                                writer.WriteStartArray("replies");
                                pending.Push((next.Entry, true));
                                level++;
                            }

                            pending.Push((below[i], false));
                        }
                    }

                    if (!open)
                    {
                        writer.WriteEndObject();
                    }

                    _ = values.TakeWritten(LengthOf(writer) - length, weight);
                    Flush(writer);
                }
            }
        }
    }

    /// <summary>Gives how much JSON was written, flushed or not, in bytes.</summary>
    private static long LengthOf(Utf8JsonWriter writer) => writer.BytesCommitted + writer.BytesPending;

    /// <summary>
    /// Gives what indents the points of <paramref name="annotation"/>, in bytes: deep in answers, dozens for each number, which a list as long as the file, or that many
    /// annotations share, has by the million. It is weighed before they are written.
    /// </summary>
    private static long IndentsOf(PdfAnnotation annotation, Utf8JsonWriter writer)
    {
        if (!writer.Options.Indented)
        {
            return 0;
        }

        var points = annotation switch
        {
            PdfTextMarkupAnnotation text => QuadPoints * (long)text.Quads.Count,
            PdfRedactAnnotation redact => QuadPoints * (long)redact.Quads.Count,
            PdfLinkAnnotation link => QuadPoints * (long)link.Quads.Count,
            PdfPolygonAnnotation polygon => polygon.Points.Count,
            PdfPolylineAnnotation polyline => polyline.Points.Count,
            PdfInkAnnotation ink => PointsOf(ink),
            PdfSquareAnnotation or PdfCircleAnnotation or PdfLineAnnotation or PdfFileAttachmentAnnotation
                or PdfNoteAnnotation or PdfCaretAnnotation or PdfFreeTextAnnotation or PdfStampAnnotation or PdfPopupAnnotation or PdfWidgetAnnotation or PdfWatermarkAnnotation or PdfOtherAnnotation => 0,
        };
        return PointLines * points * (writer.Options.NewLine.Length + (writer.Options.IndentSize * (writer.CurrentDepth + (long)PointDepth)));
    }

    /// <summary>
    /// Gives how long the long texts of <paramref name="annotation"/> are at most once written, in bytes: one of a file of a few hundred bytes may have a hundred million characters,
    /// each written as six. It is weighed before they are written.
    /// </summary>
    private static long TextsOf(PdfAnnotation annotation)
    {
        var markup = annotation as PdfMarkupAnnotation;
        return LengthOf(annotation.Name?.Value) + LengthOf(annotation.Contents) + LengthOf(annotation.Layer)
            + LengthOf(markup?.Author) + LengthOf(markup?.Subject) + LengthOf(markup?.RichText)
            + annotation switch
            {
                PdfFileAttachmentAnnotation file => LengthOf(file.FileName),
                PdfRedactAnnotation redact => LengthOf(redact.OverlayText),
                PdfLinkAnnotation { Target: { } target } => LengthOf(target),
                PdfLinkAnnotation or PdfTextMarkupAnnotation or PdfShapeAnnotation
                    or PdfNoteAnnotation or PdfCaretAnnotation or PdfFreeTextAnnotation or PdfStampAnnotation or PdfPopupAnnotation or PdfWidgetAnnotation or PdfWatermarkAnnotation or PdfOtherAnnotation => 0,
            };
    }

    private static long LengthOf(PdfLinkTarget target) => target switch
    {
        PdfNamedDestinationTarget named => LengthOf(named.Name),
        PdfRemoteTarget remote => LengthOf(remote.File) + LengthOf(remote.Destination.Value as string),
        PdfEmbeddedTarget embedded => LengthOf(embedded.Attachment) + LengthOf(embedded.Destination.Value as string),
        PdfUriTarget link => LengthOf(link.Uri),
        PdfOtherTarget or PdfPageTarget => 0,
    };

    /// <summary>Gives how long <paramref name="text"/> is at most once written, in bytes; 0 where it is no long one.</summary>
    private static long LengthOf(string? text)
    {
        if (text is not { Length: >= LongText })
        {
            return 0;
        }

        var length = 0L;

        foreach (var character in text)
        {
            length += character switch
            {
                '"' or '\\' or '\n' or '\r' or '\t' => 2,
                >= ' ' and < '\u007F' => 1,
                _ when char.IsLetterOrDigit(character) || char.IsPunctuation(character) => 3,
                _ => EscapeLength,
            };
        }

        return length;
    }

    private static long PointsOf(PdfInkAnnotation ink)
    {
        var points = 0L;

        foreach (var stroke in ink.Strokes)
        {
            points += 1L + stroke.Count;
        }

        return points;
    }

    /// <summary>Gives what each entry answers, by its place among them, -1 for none of them, and the replies to each.</summary>
    private static (int[] Parents, Dictionary<int, List<int>> Replies) ThreadsOf(List<(int Position, PdfObject Entry)> entries)
    {
        var places = new Dictionary<PdfObjectId, int>();

        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Entry is PdfReference reference)
            {
                places[reference.Target()] = i;
            }
        }

        var parents = new int[entries.Count];
        var replies = new Dictionary<int, List<int>>(IO.SeededComparer.Instance);

        for (var i = 0; i < entries.Count; i++)
        {
            parents[i] = -1;

            if (entries[i].Entry.AsDictionary() is { } source && source.GetRaw(AnnotationKeys.IRT) is PdfReference answered &&
                !AnnotationReader.IsGrouped(source) && places.TryGetValue(answered.Target(), out var parent) && parent != i)
            {
                parents[i] = parent;

                if (!replies.TryGetValue(parent, out var below))
                {
                    replies.Add(parent, below = []);
                }

                below.Add(i);
            }
        }

        return (parents, replies);
    }

    private static void Write(PdfAnnotation annotation, Utf8JsonWriter writer, bool isNested)
    {
        writer.WriteNumber("page", annotation.Page.Value + 1L);
        Text(writer, "type", annotation.Subtype?.Value);

        if (annotation.Id is { } id)
        {
            Object(writer, "object", id);
        }

        Text(writer, "name", annotation.Name?.Value);

        Area(writer, "area", annotation.Area);

        var markup = annotation as PdfMarkupAnnotation;
        Text(writer, "by", markup?.Author);
        Text(writer, "about", markup?.Subject);
        Text(writer, "saying", annotation.Contents);
        Text(writer, "richText", markup?.RichText);
        Date(writer, "at", markup?.Created ?? annotation.Modified);

        if (markup?.Created is { } created && annotation.Modified is { } modified && modified != created)
        {
            Date(writer, "modified", modified);
        }

        if (markup?.Parent is { } parent && !(isNested && parent.Relation == PdfAnnotationRelation.Reply))
        {
            Object(writer, parent.Relation == PdfAnnotationRelation.Group ? "groupedWith" : "repliesTo", parent.Id);
        }

        Text(writer, "state", markup?.State?.Value);
        Color(writer, "color", annotation.Color);

        if (markup is not null && markup.Opacity != PdfOpacity.Opaque)
        {
            writer.WriteNumber("opacity", markup.Opacity.Value);
        }

        writer.WriteStartArray("flags");

        foreach (var (flag, name) in Flags)
        {
            if (annotation.Flags.HasFlag(flag))
            {
                writer.WriteStringValue(name);
            }
        }

        writer.WriteEndArray();
        Text(writer, "layer", annotation.Layer);
        writer.WriteBoolean("appearance", annotation.HasAppearance);
        Own(annotation, writer);
    }

    /// <summary>Writes what the kind of annotation has of its own.</summary>
    private static void Own(PdfAnnotation annotation, Utf8JsonWriter writer)
    {
        switch (annotation)
        {
            case PdfTextMarkupAnnotation text:
                Quads(writer, text.Quads);
                break;
            case PdfNoteAnnotation note:
                Text(writer, "icon", note.Icon.Value);
                writer.WriteBoolean("open", note.IsOpen);
                break;
            case PdfCaretAnnotation caret:
                writer.WriteBoolean("paragraph", caret.IsParagraph);
                break;
            case PdfFreeTextAnnotation free:
                writer.WriteBoolean("typewritten", free.IsTypewritten);

                if (free.Callout is { } callout)
                {
                    Points(writer, "callout", callout.Points);
                    Text(writer, "calloutEnding", callout.Ending.Value);
                    Area(writer, "textArea", free.TextArea);
                }

                break;
            case PdfShapeAnnotation shape:
                Shape(shape, writer);
                break;
            case PdfStampAnnotation stamp:
                Text(writer, "stamp", stamp.StampName.Value);
                break;
            case PdfFileAttachmentAnnotation file:
                Text(writer, "icon", file.Icon.Value);
                Text(writer, "file", file.FileName);
                break;
            case PdfRedactAnnotation redact:
                Quads(writer, redact.Quads);
                Text(writer, "overlay", redact.OverlayText);
                break;
            case PdfLinkAnnotation link:
                Quads(writer, link.Quads);

                if (link.Target is { } target)
                {
                    writer.WriteStartObject("target");
                    OutlineJson.Write(target, writer);
                    writer.WriteEndObject();
                }

                break;
            case PdfPopupAnnotation popup:
                if (popup.Parent is { } parent)
                {
                    Object(writer, "parent", parent);
                }

                writer.WriteBoolean("open", popup.IsOpen);
                break;
            case PdfWidgetAnnotation or PdfWatermarkAnnotation or PdfOtherAnnotation:
                break;
        }
    }

    private static void Shape(PdfShapeAnnotation shape, Utf8JsonWriter writer)
    {
        writer.WriteNumber("lineWidth", shape.LineWidth?.Value ?? 0);

        switch (shape)
        {
            case PdfSquareAnnotation square:
                Color(writer, "fill", square.Fill);
                break;
            case PdfCircleAnnotation circle:
                Color(writer, "fill", circle.Fill);
                break;
            case PdfLineAnnotation line:
                if (line.Ends is { } ends)
                {
                    Points(writer, "points", [ends.Start, ends.End]);
                    Endings(writer, ends.StartEnding, ends.EndEnding);
                }

                Color(writer, "fill", line.Fill);
                writer.WriteBoolean("captioned", line.IsCaptioned);
                writer.WriteNumber("leaders", line.LeaderLength);
                break;
            case PdfPolygonAnnotation polygon:
                Points(writer, "points", polygon.Points);
                Color(writer, "fill", polygon.Fill);
                break;
            case PdfPolylineAnnotation polyline:
                Points(writer, "points", polyline.Points);
                Endings(writer, polyline.StartEnding, polyline.EndEnding);
                Color(writer, "fill", polyline.Fill);
                break;
            case PdfInkAnnotation ink:
                writer.WriteStartArray("strokes");

                foreach (var stroke in ink.Strokes)
                {
                    Points(writer, null, stroke);
                    Flush(writer);
                }

                writer.WriteEndArray();
                break;
        }
    }

    private static void Area(Utf8JsonWriter writer, string name, PdfRectangle? area)
    {
        if (area is not { } given)
        {
            return;
        }

        writer.WriteStartArray(name);
        writer.WriteNumberValue(given.Left);
        writer.WriteNumberValue(given.Bottom);
        writer.WriteNumberValue(given.Right);
        writer.WriteNumberValue(given.Top);
        writer.WriteEndArray();
    }

    private static void Flush(Utf8JsonWriter writer)
    {
        if (writer.BytesPending > FlushedLength)
        {
            writer.Flush();
        }
    }

    private static void Endings(Utf8JsonWriter writer, PdfLineEnding start, PdfLineEnding end)
    {
        writer.WriteStartArray("endings");
        writer.WriteStringValue(start.Value);
        writer.WriteStringValue(end.Value);
        writer.WriteEndArray();
    }

    private static void Quads(Utf8JsonWriter writer, IReadOnlyList<PdfQuad> quads)
    {
        if (quads.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("quads");

        foreach (var quad in quads)
        {
            Points(writer, null, [quad.UpperLeft, quad.UpperRight, quad.LowerLeft, quad.LowerRight]);
        }

        writer.WriteEndArray();
    }

    private static void Points(Utf8JsonWriter writer, string? name, IReadOnlyList<PdfPoint> points)
    {
        if (name is not null)
        {
            writer.WritePropertyName(name);
        }

        writer.WriteStartArray();

        foreach (var point in points)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(point.X);
            writer.WriteNumberValue(point.Y);
            writer.WriteEndArray();
            Flush(writer);
        }

        writer.WriteEndArray();
    }

    private static void Color(Utf8JsonWriter writer, string name, PdfColor? color)
    {
        if (color is null)
        {
            return;
        }

        writer.WriteStartArray(name);

        foreach (var component in AnnotationWriter.ComponentsOf(color))
        {
            writer.WriteNumberValue(component.AsNumber()!.Value);
        }

        writer.WriteEndArray();
    }

    private static void Object(Utf8JsonWriter writer, string name, PdfObjectId id)
    {
        writer.WriteStartObject(name);
        writer.WriteNumber("number", id.Number);
        writer.WriteNumber("generation", id.Generation);
        writer.WriteEndObject();
    }

    private static void Date(Utf8JsonWriter writer, string name, DateTimeOffset? date)
    {
        if (date is { } given)
        {
            writer.WriteString(name, given);
        }
    }

    private static void Text(Utf8JsonWriter writer, string name, string? text)
    {
        if (text is not null)
        {
            LongJsonText.Write(writer, name, text);
        }
    }
}
