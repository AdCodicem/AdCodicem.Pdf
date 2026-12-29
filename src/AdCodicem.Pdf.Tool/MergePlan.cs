using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// What <c>adpdf merge --plan PLAN</c> reads, as <c>adpdf-merge-plan-1.json</c> describes it: the parts, each a file with the
/// pages it gives and its options, and the assembly's options. A member left out keeps the library's default; a member the
/// schema does not name is refused, so that a misspelled option is not dropped unseen.
/// </summary>
internal sealed class MergePlan
{
    /// <summary>The schema a plan follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-plan-1.json";

    private const string SchemaName = "adpdf-merge-plan-1.json";

    /// <summary>
    /// The longest packet file read for <c>metadata</c>: a packet runs to a few kilobytes, some hundred with a thumbnail or
    /// the extension schemas PDF/A asks for; a larger file is not one.
    /// </summary>
    internal const int MaxMetadataLength = 16 * 1024 * 1024;

    private MergePlan(string path, IReadOnlyList<MergePlanPart>? parts, PdfAssemblyOptions options, bool allowInvalidatingSignatures, string? metadataPath)
    {
        Path = path;
        Parts = parts;
        Options = options;
        AllowInvalidatingSignatures = allowInvalidatingSignatures;
        MetadataPath = metadataPath;
    }

    /// <summary>The plan's file, as the command line names it: what a refusal names.</summary>
    public string Path { get; }

    /// <summary>The parts the plan names, in its order, or null where it names none and the command line gives them.</summary>
    public IReadOnlyList<MergePlanPart>? Parts { get; }

    /// <summary>The assembly's options the plan gives, the library's defaults for those it leaves out.</summary>
    public PdfAssemblyOptions Options { get; }

    /// <summary>Whether the plan merges a certified part although its certification is voided.</summary>
    public bool AllowInvalidatingSignatures { get; }

    /// <summary>The packet file the plan's <c>metadata</c> names, as it was opened, or null where it names none: what a refusal of its packet names.</summary>
    public string? MetadataPath { get; }

    /// <summary>Reads the plan at <paramref name="path"/>.</summary>
    /// <exception cref="ToolInputException">The plan cannot be read: missing, unreadable, or past <see cref="PlanFile.MaxLength"/>.</exception>
    /// <exception cref="ToolUsageException">The plan is not JSON, holds a string that is no text, or does not follow its schema.</exception>
    public static MergePlan Read(string path) => PlanFile.Read(path, SchemaName, (reader, root, folder) => Of(path, reader, root, folder));

    /// <summary>Reads the plan <paramref name="file"/> holds, opened from <paramref name="path"/>, as <see cref="Read(string)"/> does.</summary>
    internal static MergePlan Read(Stream file, string path) => PlanFile.Read(file, path, SchemaName, (reader, root, folder) => Of(path, reader, root, folder));

    private static MergePlan Of(string path, PlanReader reader, JsonElement root, string? folder)
    {
        reader.Expect(root, JsonValueKind.Object, "the plan");
        IReadOnlyList<MergePlanPart>? parts = null;
        var options = new PdfAssemblyOptions();
        var allow = false;
        string? metadataPath = null;

        foreach (var member in root.EnumerateObject())
        {
            var value = member.Value;

            switch (member.Name)
            {
                case "$schema":
                    if (reader.String(value, member.Name) != SchemaUri)
                    {
                        throw reader.Invalid(member.Name, $"names another schema than {SchemaUri}.");
                    }

                    break;
                case "parts":
                    parts = ReadParts(reader, value, folder);
                    break;
                case "signedParts":
                    options = options with { SignedParts = reader.Choice(value, member.Name, SignedChoices) };
                    break;
                case "certifiedParts":
                    options = options with { CertifiedParts = reader.Choice(value, member.Name, CertifiedChoices) };
                    break;
                case "fieldCollisions":
                    options = options with { FieldCollisions = reader.Choice(value, member.Name, CollisionChoices) };
                    break;
                case "structure":
                    options = options with { Structure = reader.Choice(value, member.Name, StructureChoices) };
                    break;
                case "pageOrder":
                    options = options with { PageOrder = Order(reader, value) };
                    break;
                case "pageLabels":
                    options = options with { PageLabels = Labels(reader, value) };
                    break;
                case "pageMode":
                    options = options with { PageMode = value.ValueKind == JsonValueKind.Null ? null : reader.Name<PdfPageMode>(value, member.Name, PdfPageMode.TryCreate) };
                    break;
                case "pageLayout":
                    options = options with { PageLayout = value.ValueKind == JsonValueKind.Null ? null : reader.Name<PdfPageLayout>(value, member.Name, PdfPageLayout.TryCreate) };
                    break;
                case "viewerPreferences":
                    options = options with { ViewerPreferences = value.ValueKind == JsonValueKind.Null ? null : Preferences(reader, value) };
                    break;
                case "openAction":
                    options = options with { OpenAction = value.ValueKind == JsonValueKind.Null ? null : Opening(reader, value) };
                    break;
                case "basePart":
                    options = options with { BasePart = (int)reader.Integer(value, member.Name, 0, int.MaxValue) };
                    break;
                case "deduplicate":
                    options = options with { Deduplicate = reader.Boolean(value, member.Name) };
                    break;
                case "information":
                    options = options with { Information = value.ValueKind == JsonValueKind.Null ? null : Information(reader, value) };
                    break;
                case "metadata":
                    metadataPath = value.ValueKind == JsonValueKind.Null ? null : MetadataFile(reader, value, folder);
                    options = options with { Metadata = metadataPath is null ? default : ReadPacket(path, metadataPath) };
                    break;
                case "allowInvalidatingSignatures":
                    allow = reader.Boolean(value, member.Name);
                    break;
                default:
                    throw reader.Unknown(member.Name, "the plan");
            }
        }

        return new MergePlan(path, parts, options, allow, metadataPath);
    }

    /// <summary>
    /// Reads the document information the document is written with: each member a text, the two dates as RFC 3339 writes
    /// one, with its offset, as invariant 6 asks — no date is the clock's, nor the machine's time zone.
    /// </summary>
    private static PdfDocumentInformation Information(PlanReader reader, JsonElement value)
    {
        const string Where = "information";
        reader.Expect(value, JsonValueKind.Object, Where);
        var information = new PdfDocumentInformation();

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{Where}.{member.Name}";
            var element = member.Value;

            try
            {
                information = member.Name switch
                {
                    "title" => information with { Title = reader.String(element, name) },
                    "author" => information with { Author = reader.String(element, name) },
                    "subject" => information with { Subject = reader.String(element, name) },
                    "keywords" => information with { Keywords = reader.String(element, name) },
                    "creator" => information with { Creator = reader.String(element, name) },
                    "producer" => information with { Producer = reader.String(element, name) },
                    "creationDate" => information with { CreationDate = reader.Date(element, name) },
                    "modificationDate" => information with { ModificationDate = reader.Date(element, name) },
                    _ => throw reader.Unknown(member.Name, Where),
                };
            }
            catch (ArgumentException exception)
            {
                // The record refuses what the document's metadata cannot carry, naming the character and where it stands; the
                // reader already refused what is no text. The tool runs with invariant globalization: the message ends with the
                // parameter's name, as the runtime words it.
                throw reader.Rejected(name, exception.Message.Replace($" (Parameter '{exception.ParamName}')", string.Empty, StringComparison.Ordinal));
            }
        }

        return information;
    }

    /// <summary>The packet file <c>metadata</c> names: found from the plan's folder where it is relative, as a part is.</summary>
    private static string MetadataFile(PlanReader reader, JsonElement value, string? folder)
    {
        var file = reader.String(value, "metadata");

        if (file.Length == 0)
        {
            throw reader.Invalid("metadata", "names no file: leave it out to carry the base part's packet.");
        }

        return folder is null ? file : System.IO.Path.Combine(folder, file);
    }

    /// <summary>Reads the packet file at <paramref name="file"/>, <see cref="MaxMetadataLength"/> bytes at most.</summary>
    /// <exception cref="ToolInputException">The file cannot be read: missing, unreadable, or past <see cref="MaxMetadataLength"/>.</exception>
    private static ReadOnlyMemory<byte> ReadPacket(string path, string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var packet = PlanFile.ReadAll(stream, file, MaxMetadataLength, "packet");

            // An empty packet would read as none given, the base part's carried: what the plan names is refused instead.
            return packet.IsEmpty ? throw new ToolInputException($"{path}: metadata: {file} is empty, which is no XMP packet.") : packet;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new ToolInputException($"{path}: metadata: {exception.Message}", exception);
        }
    }

    private static List<MergePlanPart> ReadParts(PlanReader reader, JsonElement value, string? folder)
    {
        reader.Expect(value, JsonValueKind.Array, "parts");

        if (value.GetArrayLength() == 0)
        {
            throw reader.Invalid("parts", "names no part: give one at least, or leave parts out and name them on the command line.");
        }

        var parts = new List<MergePlanPart>(value.GetArrayLength());
        var index = 0;

        foreach (var element in value.EnumerateArray())
        {
            parts.Add(Part(reader, element, $"parts[{index.ToString(CultureInfo.InvariantCulture)}]", folder));
            index++;
        }

        return parts;
    }

    private static MergePlanPart Part(PlanReader reader, JsonElement element, string where, string? folder)
    {
        reader.Expect(element, JsonValueKind.Object, where);
        string? file = null;
        var options = new PdfAssemblyPartOptions();

        foreach (var member in element.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";
            var value = member.Value;

            switch (member.Name)
            {
                case "file":
                    file = reader.String(value, name);

                    if (file.Length == 0)
                    {
                        throw reader.Invalid(name, "is empty: it names the part's file.");
                    }

                    break;
                case "pages":
                    options = options with { Pages = reader.Pages(value, name) };
                    break;
                case "title":
                    options = options with { Title = reader.String(value, name) };
                    break;
                case "outline":
                    options = options with { Outline = reader.Choice(value, name, OutlineChoices) };
                    break;
                case "labelPrefix":
                    options = options with { LabelPrefix = reader.String(value, name) };
                    break;
                case "fieldGroupName":
                    var group = reader.String(value, name);

                    if (group.Length == 0 || group.Contains('.', StringComparison.Ordinal))
                    {
                        throw reader.Invalid(name, "is a partial field name: neither empty nor holding a period.");
                    }

                    options = options with { FieldGroupName = group };
                    break;
                default:
                    throw reader.Unknown(member.Name, where);
            }
        }

        if (file is null)
        {
            throw reader.Invalid(where, "names no file: give its file.");
        }

        return new MergePlanPart(folder is null ? file : System.IO.Path.Combine(folder, file), options);
    }

    private static PdfPageOrder Order(PlanReader reader, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return reader.Choice(value, "pageOrder", OrderChoices);
        }

        reader.Expect(value, JsonValueKind.Object, "pageOrder", "one of sequential, collate, duplex, or an object giving its kind");
        PdfPageOrder? order = null;
        long? groupSize = null;
        bool? reverseBacks = null;

        foreach (var member in value.EnumerateObject())
        {
            var name = $"pageOrder.{member.Name}";

            switch (member.Name)
            {
                case "kind":
                    order = reader.Choice(member.Value, name, OrderChoices);
                    break;
                case "groupSize":
                    groupSize = reader.Integer(member.Value, name, 1, int.MaxValue);
                    break;
                case "reverseBacks":
                    reverseBacks = reader.Boolean(member.Value, name);
                    break;
                default:
                    throw reader.Unknown(member.Name, "pageOrder");
            }
        }

        if (order is null)
        {
            throw reader.Invalid("pageOrder", "names no kind: give its kind.");
        }

        if (groupSize is not null && order is not PdfCollatedPageOrder)
        {
            throw reader.Invalid("pageOrder.groupSize", "goes with the kind collate only.");
        }

        if (reverseBacks is not null && order is not PdfDuplexPageOrder)
        {
            throw reader.Invalid("pageOrder.reverseBacks", "goes with the kind duplex only.");
        }

        return groupSize is { } size ? PdfPageOrder.Collate((int)size)
            : reverseBacks is { } reversed ? PdfPageOrder.Duplex(reversed)
            : order;
    }

    private static PdfPageLabelPlan Labels(PlanReader reader, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return reader.Choice(value, "pageLabels", LabelChoices);
        }

        reader.Expect(value, JsonValueKind.Array, "pageLabels", "one of keep, continuous, perPart, or an array of ranges");
        var ranges = new List<PdfPageLabelRange>(value.GetArrayLength());
        var index = 0;

        foreach (var element in value.EnumerateArray())
        {
            ranges.Add(LabelRange(reader, element, $"pageLabels[{index.ToString(CultureInfo.InvariantCulture)}]"));
            index++;
        }

        try
        {
            return PdfPageLabelPlan.Explicit(new PdfPageLabels(ranges));
        }
        catch (ArgumentException exception)
        {
            throw reader.Rejected("pageLabels", exception.Message);
        }
    }

    private static PdfPageLabelRange LabelRange(PlanReader reader, JsonElement element, string where)
    {
        reader.Expect(element, JsonValueKind.Object, where);
        int? start = null;
        PdfPageLabelStyle? style = null;
        string? prefix = null;
        long first = 1;

        foreach (var member in element.EnumerateObject())
        {
            var name = $"{where}.{member.Name}";

            switch (member.Name)
            {
                case "startIndex":
                    start = (int)reader.Integer(member.Value, name, 0, int.MaxValue);
                    break;
                case "style":
                    style = reader.Choice(member.Value, name, StyleChoices);
                    break;
                case "prefix":
                    prefix = reader.String(member.Value, name);
                    break;
                case "firstNumber":
                    first = reader.Integer(member.Value, name, 1, long.MaxValue);
                    break;
                default:
                    throw reader.Unknown(member.Name, where);
            }
        }

        if (start is null || style is null)
        {
            throw reader.Invalid(where, "needs its startIndex and its style.");
        }

        // The style is one of the table's, the first number 1 at least, and the prefix text: the range refuses none of them.
        return new PdfPageLabelRange((PdfPageIndex)start.Value, style.Value, prefix, first);
    }

    private static PdfViewerPreferences Preferences(PlanReader reader, JsonElement value)
    {
        const string Where = "viewerPreferences";
        reader.Expect(value, JsonValueKind.Object, Where);
        var preferences = new PdfViewerPreferences();

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{Where}.{member.Name}";
            var element = member.Value;

            preferences = member.Name switch
            {
                "hideToolbar" => preferences with { HideToolbar = reader.Boolean(element, name) },
                "hideMenubar" => preferences with { HideMenubar = reader.Boolean(element, name) },
                "hideWindowUI" => preferences with { HideWindowUI = reader.Boolean(element, name) },
                "fitWindow" => preferences with { FitWindow = reader.Boolean(element, name) },
                "centerWindow" => preferences with { CenterWindow = reader.Boolean(element, name) },
                "displayDocTitle" => preferences with { DisplayDocTitle = reader.Boolean(element, name) },
                "nonFullScreenPageMode" => preferences with { NonFullScreenPageMode = reader.Name<PdfPageMode>(element, name, PdfPageMode.TryCreate) },
                "direction" => preferences with { Direction = reader.Name<PdfReadingDirection>(element, name, PdfReadingDirection.TryCreate) },
                "printScaling" => preferences with { PrintScaling = reader.Name<PdfPrintScaling>(element, name, PdfPrintScaling.TryCreate) },
                "duplex" => preferences with { Duplex = reader.Name<PdfDuplex>(element, name, PdfDuplex.TryCreate) },
                "pickTrayByPdfSize" => preferences with { PickTrayByPdfSize = reader.Boolean(element, name) },
                "printPageRange" => preferences with { PrintPageRange = PrintRanges(reader, element, name) },
                "numCopies" => preferences with { NumCopies = (int)reader.Integer(element, name, 1, int.MaxValue) },
                "enforce" => Enforcing(reader, preferences, element, name),
                _ => throw reader.Unknown(member.Name, Where),
            };
        }

        return preferences;
    }

    /// <summary>
    /// Reads where the document opens: <c>pageIndex</c>, the page's index in the document written, counted from 0 as
    /// <see cref="PdfDestination.Page"/> counts it, and the fit with the numbers it takes. A <c>FitR</c> takes its four;
    /// a number another fit does not take is refused rather than dropped, as the plan would not say what it writes.
    /// </summary>
    private static PdfOpenAction Opening(PlanReader reader, JsonElement value)
    {
        const string Where = "openAction";
        reader.Expect(value, JsonValueKind.Object, Where);
        int? page = null;
        var fit = PdfDestinationFit.Fit;
        double? left = null, top = null, right = null, bottom = null, zoom = null;

        foreach (var member in value.EnumerateObject())
        {
            var name = $"{Where}.{member.Name}";
            var element = member.Value;

            switch (member.Name)
            {
                case "pageIndex":
                    page = (int)reader.Integer(element, name, 0, int.MaxValue);
                    break;
                case "fit":
                    fit = reader.Choice(element, name, FitChoices);
                    break;
                case "left":
                    left = reader.Number(element, name);
                    break;
                case "top":
                    top = reader.Number(element, name);
                    break;
                case "right":
                    right = reader.Number(element, name);
                    break;
                case "bottom":
                    bottom = reader.Number(element, name);
                    break;
                case "zoom":
                    zoom = reader.Number(element, name);
                    break;
                default:
                    throw reader.Unknown(member.Name, Where);
            }
        }

        if (page is null)
        {
            throw reader.Invalid(Where, "needs its pageIndex.");
        }

        var (takesLeft, takesTop, takesRect, takesZoom) = fit.Value switch
        {
            "XYZ" => (true, true, false, true),
            "FitH" or "FitBH" => (false, true, false, false),
            "FitV" or "FitBV" => (true, false, false, false),
            "FitR" => (true, true, true, false),
            _ => (false, false, false, false),
        };

        var untaken = left is not null && !takesLeft ? "left"
            : top is not null && !takesTop ? "top"
            : right is not null && !takesRect ? "right"
            : bottom is not null && !takesRect ? "bottom"
            : zoom is not null && !takesZoom ? "zoom"
            : null;

        if (untaken is not null)
        {
            throw reader.Invalid($"{Where}.{untaken}", $"is a number its fit {fit.Value} does not take.");
        }

        var lacking = !takesRect ? null : left is null ? "left" : top is null ? "top" : right is null ? "right" : bottom is null ? "bottom" : null;

        if (lacking is not null)
        {
            throw reader.Invalid(Where, $"is a FitR without its {lacking}: the rectangle needs its left, top, right and bottom.");
        }

        if (zoom is < 0)
        {
            throw reader.Invalid($"{Where}.zoom", "is negative: give 0 or leave it out to keep the viewer's magnification.");
        }

        return new PdfOpenAction(new PdfDestination((PdfPageIndex)page.Value)
        {
            Fit = fit,
            Left = left,
            Top = top,
            Right = right,
            Bottom = bottom,
            Zoom = zoom,
        });
    }

    /// <summary>Reads <c>[[first, last], …]</c>, page numbers counted from 1 as <c>/PrintPageRange</c> counts them.</summary>
    private static List<PdfPageRange> PrintRanges(PlanReader reader, JsonElement value, string where)
    {
        reader.Expect(value, JsonValueKind.Array, where, "an array of [first, last] pairs");

        if (value.GetArrayLength() == 0)
        {
            throw reader.Invalid(where, "names no range: leave it out for none.");
        }

        var ranges = new List<PdfPageRange>(value.GetArrayLength());
        var index = 0;

        foreach (var pair in value.EnumerateArray())
        {
            var name = $"{where}[{index.ToString(CultureInfo.InvariantCulture)}]";

            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2)
            {
                throw reader.Invalid(name, "is not a [first, last] pair of page numbers.");
            }

            var first = (int)reader.Integer(pair[0], name, 1, int.MaxValue);
            var last = (int)reader.Integer(pair[1], name, 1, int.MaxValue);

            if (last < first)
            {
                throw reader.Invalid(name, "ends before it starts.");
            }

            ranges.Add(new PdfPageRange((PdfPageIndex)(first - 1), (PdfPageIndex)(last - 1)));
            index++;
        }

        return ranges;
    }

    private static PdfViewerPreferences Enforcing(PlanReader reader, PdfViewerPreferences preferences, JsonElement value, string where)
    {
        reader.Expect(value, JsonValueKind.Array, where, "an array of preference names");
        var names = new List<PdfName>(value.GetArrayLength());

        var index = 0;

        foreach (var element in value.EnumerateArray())
        {
            names.Add(reader.PlainName(element, $"{where}[{index.ToString(CultureInfo.InvariantCulture)}]"));
            index++;
        }

        try
        {
            return preferences with { Enforce = names };
        }
        catch (ArgumentException exception)
        {
            throw reader.Rejected(where, exception.Message);
        }
    }

    private static readonly (string Name, PdfSignedPartPolicy Value)[] SignedChoices =
        [("carryUnsigned", PdfSignedPartPolicy.CarryUnsigned), ("attachOriginal", PdfSignedPartPolicy.AttachOriginal), ("refuse", PdfSignedPartPolicy.Refuse)];

    private static readonly (string Name, PdfCertifiedPartPolicy Value)[] CertifiedChoices =
        [("refuse", PdfCertifiedPartPolicy.Refuse), ("insist", PdfCertifiedPartPolicy.Insist)];

    private static readonly (string Name, PdfFieldCollisionPolicy Value)[] CollisionChoices =
        [("rename", PdfFieldCollisionPolicy.Rename), ("nest", PdfFieldCollisionPolicy.Nest), ("join", PdfFieldCollisionPolicy.Join), ("refuse", PdfFieldCollisionPolicy.Refuse)];

    private static readonly (string Name, PdfStructurePolicy Value)[] StructureChoices =
        [("nest", PdfStructurePolicy.Nest), ("keep", PdfStructurePolicy.Keep), ("drop", PdfStructurePolicy.Drop)];

    private static readonly (string Name, PdfOutlinePlacement Value)[] OutlineChoices =
        [("keep", PdfOutlinePlacement.Keep), ("nest", PdfOutlinePlacement.Nest), ("drop", PdfOutlinePlacement.Drop)];

    private static readonly (string Name, PdfPageOrder Value)[] OrderChoices =
        [("sequential", PdfPageOrder.Sequential), ("collate", PdfPageOrder.Collate()), ("duplex", PdfPageOrder.Duplex())];

    private static readonly (string Name, PdfPageLabelPlan Value)[] LabelChoices =
        [("keep", PdfPageLabelPlan.Keep), ("continuous", PdfPageLabelPlan.Continuous), ("perPart", PdfPageLabelPlan.PerPart)];

    private static readonly (string Name, PdfDestinationFit Value)[] FitChoices =
    [
        ("XYZ", PdfDestinationFit.XYZ), ("Fit", PdfDestinationFit.Fit), ("FitH", PdfDestinationFit.FitH), ("FitV", PdfDestinationFit.FitV),
        ("FitR", PdfDestinationFit.FitR), ("FitB", PdfDestinationFit.FitB), ("FitBH", PdfDestinationFit.FitBH), ("FitBV", PdfDestinationFit.FitBV),
    ];

    private static readonly (string Name, PdfPageLabelStyle Value)[] StyleChoices =
    [
        ("none", PdfPageLabelStyle.None), ("decimal", PdfPageLabelStyle.Decimal), ("upperRoman", PdfPageLabelStyle.UpperRoman),
        ("lowerRoman", PdfPageLabelStyle.LowerRoman), ("upperLetters", PdfPageLabelStyle.UpperLetters), ("lowerLetters", PdfPageLabelStyle.LowerLetters),
    ];
}
