using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes and reads a <see cref="PdfOutline"/> as the JSON <c>docs/website/static/schemas/outline-1.json</c> describes, member
/// by member and without recursion: an outline nests as deep as the file it was read from made it.
/// </summary>
internal static class OutlineJson
{
    /// <summary>Where the schema the JSON follows is published, which the JSON names under <c>$schema</c>.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/outline-1.json";

    /// <summary>The version of the form, which an import checks.</summary>
    private const int Version = 1;

    /// <summary>
    /// The longest label written, which a person reads: one of thousands of characters, which many items' page may have, is cut.
    /// </summary>
    private const int LabelLength = 128;

    private static readonly PdfName S = PdfName.Get("S");

    /// <summary>The members of an item an import knows, each a bit of the set of those met.</summary>
    private static readonly string[] Members =
    [
        "title", "page", "fit", "left", "top", "right", "bottom", "zoom", "destination", "file", "attachment", "uri", "action",
        "partial", "structure", "open", "color", "bold", "italic", "children",
    ];

    /// <summary>Writes <paramref name="outline"/>, each page of its document with its label in <paramref name="labels"/>.</summary>
    public static void Write(PdfOutline outline, Utf8JsonWriter writer, PdfPageLabels labels)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteNumber("version", Version);
        writer.WriteStartArray("items");
        var pending = new Stack<(IReadOnlyList<PdfOutlineItem> Items, int At)>();
        pending.Push((outline.Items, 0));

        while (pending.TryPop(out var level))
        {
            if (level.At == level.Items.Count)
            {
                writer.WriteEndArray();

                // The end of the items below an item is the end of that item too, and the root's of the outline.
                writer.WriteEndObject();
                continue;
            }

            pending.Push((level.Items, level.At + 1));
            var item = level.Items[level.At];
            writer.WriteStartObject();
            Write(item, writer, labels);

            if (item.Children.Count == 0)
            {
                writer.WriteEndObject();
                continue;
            }

            writer.WriteStartArray("children");
            pending.Push((item.Children, 0));
        }
    }

    private static void Write(PdfOutlineItem item, Utf8JsonWriter writer, PdfPageLabels labels)
    {
        writer.WriteString("title", item.Title);

        if (item.Target is { } target)
        {
            Write(target, writer);

            if (target is PdfPageTarget page && labels.Ranges.Count > 0)
            {
                writer.WriteString("label", Cut(labels.GetLabel(page.Destination.Page)));
            }
        }
        else if (item.Origin is { IsUnread: true })
        {
            // A destination does what a go-to action does (ISO 32000-1, 12.6.4.2), and is lost as one not read is.
            writer.WriteString("action", "GoTo");
        }

        if (item.Origin is { HoldsMore: true } && item.Target is not (null or PdfOtherTarget))
        {
            writer.WriteBoolean("partial", true);
        }

        if (item.Origin is { HasStructure: true })
        {
            writer.WriteBoolean("structure", true);
        }

        if (item.IsOpen)
        {
            writer.WriteBoolean("open", true);
        }

        if (item.Color is { } color)
        {
            writer.WriteStartArray("color");
            writer.WriteNumberValue(color.Red);
            writer.WriteNumberValue(color.Green);
            writer.WriteNumberValue(color.Blue);
            writer.WriteEndArray();
        }

        if (item.IsBold)
        {
            writer.WriteBoolean("bold", true);
        }

        if (item.IsItalic)
        {
            writer.WriteBoolean("italic", true);
        }
    }

    /// <summary>Writes where <paramref name="target"/> leads, as the members of an object the caller has begun: an item's, or a link's.</summary>
    internal static void Write(PdfLinkTarget target, Utf8JsonWriter writer)
    {
        switch (target)
        {
            case PdfPageTarget page:
                Write(page.Destination, writer);
                break;
            case PdfNamedDestinationTarget named:
                LongJsonText.Write(writer, "destination", named.Name);
                break;
            case PdfRemoteTarget remote:
                LongJsonText.Write(writer, "file", remote.File);
                Write(remote.Destination, writer);
                break;
            case PdfEmbeddedTarget embedded:
                LongJsonText.Write(writer, "attachment", embedded.Attachment);
                Write(embedded.Destination, writer);
                break;
            case PdfUriTarget link:
                LongJsonText.Write(writer, "uri", link.Uri);
                break;
            case PdfOtherTarget other:
                LongJsonText.Write(writer, "action", other.Action.GetName(S)?.Value ?? string.Empty);
                break;
        }
    }

    private static ReadOnlySpan<char> Cut(string label) => label.Length <= LabelLength
        ? label
        : label.AsSpan(0, char.IsHighSurrogate(label[LabelLength - 1]) ? LabelLength - 1 : LabelLength);

    private static void Write(PdfRemoteDestination destination, Utf8JsonWriter writer)
    {
        switch (destination)
        {
            case PdfDestination page:
                Write(page, writer);
                break;
            case string name:
                LongJsonText.Write(writer, "destination", name);
                break;
            case null:
                break;
        }
    }

    private static void Write(PdfDestination destination, Utf8JsonWriter writer)
    {
        writer.WriteNumber("page", destination.Page.Value + 1L);

        if (destination.Fit != PdfDestinationFit.Fit)
        {
            writer.WriteString("fit", destination.Fit.Value);
        }

        Number("left", destination.Left);
        Number("top", destination.Top);
        Number("right", destination.Right);
        Number("bottom", destination.Bottom);
        Number("zoom", destination.Zoom);

        void Number(string name, double? value)
        {
            if (value is { } given)
            {
                writer.WriteNumber(name, given);
            }
        }
    }

    /// <summary>Reads the outline <paramref name="json"/> holds, and what of it an outline cannot take.</summary>
    /// <exception cref="JsonException">The text is no JSON, or not the JSON of an outline, or passes one of the bounds.</exception>
    public static (PdfOutline Outline, PdfOperationReport Report) Read(ReadOnlySpan<byte> json, PdfOutlineJsonOptions options)
    {
        if (json is [0xEF, 0xBB, 0xBF, ..])
        {
            json = json[3..];
        }

        // Two levels of JSON to a level of items, the outline's own object, and one for what a member not known holds.
        var depth = (int)Math.Min((2L * options.MaxDepth) + 64, int.MaxValue);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = depth });

        try
        {
            return new Reading(options).Read(ref reader);
        }
        catch (InvalidOperationException invalid)
        {
            // How the reader says that a string is no UTF-8, or escapes half a character.
            throw new JsonException(At(in reader, "a text is not valid Unicode"), invalid);
        }
    }

    private static string At(ref readonly Utf8JsonReader reader, string what) =>
        string.Create(CultureInfo.InvariantCulture, $"The JSON is not an outline's: at byte {reader.TokenStartIndex}, {what}.");

    /// <summary>One reading, the items being read kept on a stack of its own.</summary>
    private sealed class Reading(PdfOutlineJsonOptions options)
    {
        private readonly Stack<Item> _open = new();
        private readonly List<PdfOperationEntry> _entries = [];
        private int _count;
        private int _structured;

        public (PdfOutline Outline, PdfOperationReport Report) Read(ref Utf8JsonReader reader)
        {
            _ = reader.Read();
            Expect(ref reader, JsonTokenType.StartObject, "an object is expected");
            List<PdfOutlineItem>? items = null;
            var versioned = false;

            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.ValueTextEquals("version"))
                {
                    _ = reader.Read();

                    if (versioned || reader.TokenType != JsonTokenType.Number || Whole(ref reader) != Version)
                    {
                        throw Refused(ref reader, "the version is not 1, given once");
                    }

                    versioned = true;
                }
                else if (reader.ValueTextEquals("items"))
                {
                    if (items is not null)
                    {
                        throw Refused(ref reader, "\"items\" is given twice");
                    }

                    _ = reader.Read();
                    Expect(ref reader, JsonTokenType.StartArray, "\"items\" is an array");
                    items = Items(ref reader);
                }
                else
                {
                    Skip(ref reader);
                }
            }

            if (!versioned || items is null)
            {
                throw Refused(ref reader, "the outline ends without its \"version\" and its \"items\"");
            }

            // What follows the outline is refused by the reader.
            _ = reader.Read();

            if (_structured > 0)
            {
                _entries.Add(new PdfOperationEntry(
                    PdfOperationCode.OutlineStructureDropped,
                    string.Create(CultureInfo.InvariantCulture, $"The JSON marks {_structured} item(s) that named an element of their document's logical structure, which JSON does not hold: each was read without it.")));
            }

            return (new PdfOutline(items), _entries.Count == 0 ? PdfOperationReport.Empty : new PdfOperationReport(_entries));
        }

        /// <summary>Reads the items of an array just entered, and those below them, up to its end.</summary>
        private List<PdfOutlineItem> Items(ref Utf8JsonReader reader)
        {
            var top = new List<PdfOutlineItem>();

            // Whether the reader is among the items of an array, or among the members of the innermost item.
            var among = true;

            while (reader.Read())
            {
                if (among)
                {
                    if (reader.TokenType == JsonTokenType.EndArray)
                    {
                        if (_open.Count == 0)
                        {
                            return top;
                        }

                        among = false;
                        continue;
                    }

                    Expect(ref reader, JsonTokenType.StartObject, "an item is an object");
                    Enter(ref reader);
                    among = false;
                    continue;
                }

                var item = _open.Peek();

                if (reader.TokenType == JsonTokenType.EndObject)
                {
                    var made = Made(ref reader, item);
                    _ = _open.Pop();
                    (_open.TryPeek(out var parent) ? parent.Children : top).Add(made);
                    among = true;
                    continue;
                }

                among = Member(ref reader, item);
            }

            throw Refused(ref reader, "the text ends within the outline");
        }

        private void Enter(ref Utf8JsonReader reader)
        {
            if (_open.Count == options.MaxDepth)
            {
                throw Refused(ref reader, string.Create(CultureInfo.InvariantCulture, $"the items nest deeper than {options.MaxDepth} levels, PdfOutlineJsonOptions.MaxDepth"));
            }

            if (_count++ == options.MaxItems)
            {
                throw Refused(ref reader, string.Create(CultureInfo.InvariantCulture, $"the outline holds more than {options.MaxItems} items, PdfOutlineJsonOptions.MaxItems"));
            }

            _open.Push(new Item(_count));
        }

        /// <summary>Reads a member of <paramref name="item"/>; true where it is its children, whose array was entered.</summary>
        private bool Member(ref Utf8JsonReader reader, Item item)
        {
            var member = -1;

            for (var at = 0; at < Members.Length; at++)
            {
                if (reader.ValueTextEquals(Members[at]))
                {
                    member = at;
                    break;
                }
            }

            if (member < 0)
            {
                Skip(ref reader);
                return false;
            }

            var name = Members[member];

            if ((item.Given & (1 << member)) != 0)
            {
                throw Refused(ref reader, $"an item gives \"{name}\" twice");
            }

            item.Given |= 1 << member;
            _ = reader.Read();

            switch (name)
            {
                case "title":
                    // Refused before it is decoded where even the longest escapes leave it too long.
                    item.Title = reader.ValueSpan.Length > 6L * options.MaxTitleLength ? null : Text(ref reader, name);

                    if (item.Title is null || item.Title.Length > options.MaxTitleLength)
                    {
                        throw Refused(ref reader, string.Create(CultureInfo.InvariantCulture, $"a title is longer than {options.MaxTitleLength} characters, PdfOutlineJsonOptions.MaxTitleLength"));
                    }

                    break;
                case "page":
                    item.Page = reader.TokenType == JsonTokenType.Number && Whole(ref reader) is >= 1 and <= 1L + int.MaxValue and var page
                        ? (PdfPageIndex)(int)(page - 1)
                        : throw Refused(ref reader, "\"page\" is a page's number, counted from 1");
                    break;
                case "fit":
                    item.Fit = PdfDestinationFit.TryCreate(Text(ref reader, name), out var fit)
                        ? fit
                        : throw Refused(ref reader, "\"fit\" is none of XYZ, Fit, FitH, FitV, FitR, FitB, FitBH and FitBV");
                    break;
                case "left":
                    item.Left = Number(ref reader, name);
                    break;
                case "top":
                    item.Top = Number(ref reader, name);
                    break;
                case "right":
                    item.Right = Number(ref reader, name);
                    break;
                case "bottom":
                    item.Bottom = Number(ref reader, name);
                    break;
                case "zoom":
                    item.Zoom = Number(ref reader, name) is >= 0 and var zoom ? zoom : throw Refused(ref reader, "\"zoom\" is negative");
                    break;
                case "destination":
                    item.Destination = Text(ref reader, name);
                    break;
                case "file":
                    item.File = Text(ref reader, name);
                    break;
                case "attachment":
                    item.Attachment = Text(ref reader, name);
                    break;
                case "uri":
                    item.Uri = Text(ref reader, name) is var uri && Ascii.IsValid(uri)
                        ? uri
                        : throw Refused(ref reader, "\"uri\" holds a character past ASCII, which a URI percent-encodes");
                    break;
                case "action":
                    item.Action = Text(ref reader, name);
                    break;
                case "partial":
                    item.IsPartial = Flag(ref reader, name);
                    break;
                case "structure":
                    _structured += Flag(ref reader, name) ? 1 : 0;
                    break;
                case "open":
                    item.IsOpen = Flag(ref reader, name);
                    break;
                case "color":
                    item.Color = Color(ref reader);
                    break;
                case "bold":
                    item.IsBold = Flag(ref reader, name);
                    break;
                case "italic":
                    item.IsItalic = Flag(ref reader, name);
                    break;
                default:
                    Expect(ref reader, JsonTokenType.StartArray, "\"children\" is an array");
                    return true;
            }

            return false;
        }

        private PdfOutlineItem Made(ref Utf8JsonReader reader, Item item)
        {
            if (item.Title is not { } title)
            {
                throw Refused(ref reader, "an item ends without its \"title\"");
            }

            if (item.IsPartial)
            {
                _entries.Add(new PdfOperationEntry(
                    PdfOperationCode.OutlineActionShortened,
                    string.Create(CultureInfo.InvariantCulture, $"Item {item.Number} of the JSON, in its order, comes from an action that held more than where it leads, which JSON does not hold: the item was read without the rest.")));
            }

            return new PdfOutlineItem(title, [.. item.Children])
            {
                Target = Target(ref reader, item),
                IsOpen = item.IsOpen,
                Color = item.Color,
                IsBold = item.IsBold,
                IsItalic = item.IsItalic,
            };
        }

        private PdfLinkTarget? Target(ref Utf8JsonReader reader, Item item)
        {
            var opened = Opened(ref reader, item);

            switch (item)
            {
                case { File: { } file, Attachment: null, Uri: null, Action: null }:
                    return new PdfRemoteTarget(file, opened);
                case { File: null, Attachment: { } attachment, Uri: null, Action: null }:
                    return new PdfEmbeddedTarget(attachment, opened);
                case { File: null, Attachment: null, Uri: { } uri, Action: null } when opened is null:
                    return new PdfUriTarget(uri);
                case { File: null, Attachment: null, Uri: null, Action: { } action } when opened is null:
                    _entries.Add(new PdfOperationEntry(
                        PdfOperationCode.OutlineActionDropped,
                        string.Create(CultureInfo.InvariantCulture, $"Item {item.Number} of the JSON, in its order, runs an action{(action.Length == 0 ? "" : $" of type {FileQuoted(action)}")}, which JSON names without holding it: the item was read without a target.")));
                    return null;
                case { File: null, Attachment: null, Uri: null, Action: null }:
                    return opened switch
                    {
                        PdfDestination page => new PdfPageTarget(page),
                        string name => new PdfNamedDestinationTarget(name),
                        null => null,
                    };
                default:
                    throw Refused(ref reader, "an item leads to more than one place");
            }
        }

        /// <summary>Gives where a file opens, or the item's own document: a page, a destination's name, or nothing.</summary>
        private static PdfRemoteDestination Opened(ref Utf8JsonReader reader, Item item)
        {
            if (item.Page is { } page)
            {
                return item.Destination is null
                    ? new PdfDestination(page)
                    {
                        Fit = item.Fit ?? PdfDestinationFit.Fit,
                        Left = item.Left,
                        Top = item.Top,
                        Right = item.Right,
                        Bottom = item.Bottom,
                        Zoom = PdfMagnification.TryCreate(item.Zoom ?? 0, out var zoom) ? zoom : null,
                    }
                    : throw Refused(ref reader, "an item gives a \"page\" and a \"destination\"");
            }

            if (item is not { Fit: null, Left: null, Top: null, Right: null, Bottom: null, Zoom: null })
            {
                throw Refused(ref reader, "an item says how a page is shown, and gives no \"page\"");
            }

            return item.Destination is { } name ? name : default(PdfRemoteDestination);
        }

        /// <summary>Quotes an action's type for a report: its first characters, those past printable ASCII left as question marks.</summary>
        private static string FileQuoted(string type)
        {
            var quoted = new StringBuilder(Math.Min(type.Length, 40));

            foreach (var character in type.AsSpan(0, Math.Min(type.Length, 40)))
            {
                _ = quoted.Append(character is >= ' ' and <= '~' ? character : '?');
            }

            return quoted.ToString();
        }

        private static string Text(ref Utf8JsonReader reader, string name)
        {
            Expect(ref reader, JsonTokenType.String, $"\"{name}\" is a text");
            return reader.GetString()!;
        }

        /// <summary>Gives a whole number, one written with a fraction of zeros or an exponent included; 0 for any other.</summary>
        private static long Whole(ref Utf8JsonReader reader) =>
            reader.TryGetInt64(out var whole) ? whole
            : reader.TryGetDouble(out var number) && double.IsInteger(number) && Math.Abs(number) <= 1L << 53 ? (long)number
            : 0;

        private static bool Flag(ref Utf8JsonReader reader, string name) => reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            _ => throw Refused(ref reader, $"\"{name}\" is true or false"),
        };

        private static double Number(ref Utf8JsonReader reader, string name) =>
            reader.TokenType == JsonTokenType.Number && reader.TryGetDouble(out var number) && double.IsFinite(number)
                ? number
                : throw Refused(ref reader, $"\"{name}\" is a number");

        private static PdfRgbColor Color(ref Utf8JsonReader reader)
        {
            const string Form = "\"color\" is an array of three numbers from 0 to 1";
            Expect(ref reader, JsonTokenType.StartArray, Form);
            Span<double> amounts = stackalloc double[3];

            foreach (ref var amount in amounts)
            {
                _ = reader.Read();
                amount = Number(ref reader, "color") is >= 0 and <= 1 and var given ? given : throw Refused(ref reader, Form);
            }

            _ = reader.Read();
            Expect(ref reader, JsonTokenType.EndArray, Form);
            return new PdfRgbColor(amounts[0], amounts[1], amounts[2]);
        }

        /// <summary>Passes over the value of a member this version does not know, or that says nothing an outline takes.</summary>
        private static void Skip(ref Utf8JsonReader reader)
        {
            _ = reader.Read();
            reader.Skip();
        }

        private static void Expect(ref Utf8JsonReader reader, JsonTokenType type, string what)
        {
            if (reader.TokenType != type)
            {
                throw Refused(ref reader, what);
            }
        }

        private static JsonException Refused(ref Utf8JsonReader reader, string what) => new(At(in reader, what));
    }

    /// <summary>An item whose end was not met yet.</summary>
    private sealed class Item(int number)
    {
        /// <summary>Gets the item's place among those of the JSON, counted from 1 as they start.</summary>
        public int Number { get; } = number;

        /// <summary>Gets or sets the members met, a bit for each of <see cref="Members"/>.</summary>
        public int Given { get; set; }

        public string? Title { get; set; }

        public PdfPageIndex? Page { get; set; }

        public PdfDestinationFit? Fit { get; set; }

        public double? Left { get; set; }

        public double? Top { get; set; }

        public double? Right { get; set; }

        public double? Bottom { get; set; }

        public double? Zoom { get; set; }

        public string? Destination { get; set; }

        public string? File { get; set; }

        public string? Attachment { get; set; }

        public string? Uri { get; set; }

        public string? Action { get; set; }

        public bool IsPartial { get; set; }

        public bool IsOpen { get; set; }

        public PdfRgbColor? Color { get; set; }

        public bool IsBold { get; set; }

        public bool IsItalic { get; set; }

        public List<PdfOutlineItem> Children { get; } = [];
    }
}
