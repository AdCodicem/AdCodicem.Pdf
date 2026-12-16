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

    /// <summary>
    /// The longest plan read: a plan names files and options, a few kilobytes for a case file of hundreds of parts; a larger
    /// file is not one.
    /// </summary>
    internal const int MaxLength = 1024 * 1024;

    // A plan nests four levels deep at most: the plan, its parts or its viewer preferences, an element, a pair of pages.
    private static readonly JsonDocumentOptions Reading = new() { MaxDepth = 8, AllowDuplicateProperties = false };

    private MergePlan(IReadOnlyList<MergePlanPart>? parts, PdfAssemblyOptions options, bool allowInvalidatingSignatures)
    {
        Parts = parts;
        Options = options;
        AllowInvalidatingSignatures = allowInvalidatingSignatures;
    }

    /// <summary>The parts the plan names, in its order, or null where it names none and the command line gives them.</summary>
    public IReadOnlyList<MergePlanPart>? Parts { get; }

    /// <summary>The assembly's options the plan gives, the library's defaults for those it leaves out.</summary>
    public PdfAssemblyOptions Options { get; }

    /// <summary>Whether the plan merges a certified part although its certification is voided.</summary>
    public bool AllowInvalidatingSignatures { get; }

    /// <summary>
    /// Reads the plan at <paramref name="path"/>; a part's file is found from the plan's folder when the plan names it by a
    /// relative path.
    /// </summary>
    /// <exception cref="ToolInputException">The plan cannot be read: missing, unreadable, or past <see cref="MaxLength"/>.</exception>
    /// <exception cref="ToolUsageException">The plan is not JSON, or does not follow its schema.</exception>
    public static MergePlan Read(string path)
    {
        byte[] bytes;

        try
        {
            using var file = File.OpenRead(path);

            if (file.Length > MaxLength)
            {
                throw new ToolInputException($"{path}: the plan is {file.Length} bytes long, past the {MaxLength} a plan may take.");
            }

            bytes = new byte[file.Length];
            file.ReadExactly(bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new ToolInputException($"{path}: {exception.Message}", exception);
        }

        JsonDocument json;

        try
        {
            json = JsonDocument.Parse(bytes, Reading);
        }
        catch (JsonException exception)
        {
            throw new ToolUsageException($"{path}: the plan is not JSON: {exception.Message}");
        }

        using (json)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
            return Of(new Reader(path), json.RootElement, folder);
        }
    }

    private static MergePlan Of(Reader reader, JsonElement root, string folder)
    {
        reader.Expect(root, JsonValueKind.Object, "the plan");
        IReadOnlyList<MergePlanPart>? parts = null;
        var options = new PdfAssemblyOptions();
        var allow = false;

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
                case "allowInvalidatingSignatures":
                    allow = reader.Boolean(value, member.Name);
                    break;
                default:
                    throw reader.Unknown(member.Name, "the plan");
            }
        }

        return new MergePlan(parts, options, allow);
    }

    private static List<MergePlanPart> ReadParts(Reader reader, JsonElement value, string folder)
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

    private static MergePlanPart Part(Reader reader, JsonElement element, string where, string folder)
    {
        reader.Expect(element, JsonValueKind.Object, where);
        string? file = null;
        PageRanges? pages = null;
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
                    pages = reader.Pages(value, name);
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

        return new MergePlanPart(Path.Combine(folder, file), pages, options);
    }

    private static PdfPageLabelPlan Labels(Reader reader, JsonElement value)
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

    private static PdfPageLabelRange LabelRange(Reader reader, JsonElement element, string where)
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
                    start = reader.Integer(member.Value, name, 0, int.MaxValue);
                    break;
                case "style":
                    style = reader.Choice(member.Value, name, StyleChoices);
                    break;
                case "prefix":
                    prefix = reader.String(member.Value, name);
                    break;
                case "firstNumber":
                    first = reader.Integer(member.Value, name, 1, int.MaxValue);
                    break;
                default:
                    throw reader.Unknown(member.Name, where);
            }
        }

        if (start is null || style is null)
        {
            throw reader.Invalid(where, "needs its startIndex and its style.");
        }

        try
        {
            return new PdfPageLabelRange((PdfPageIndex)start.Value, style.Value, prefix, first);
        }
        catch (ArgumentException exception)
        {
            throw reader.Rejected(where, exception.Message);
        }
    }

    private static PdfViewerPreferences Preferences(Reader reader, JsonElement value)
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
                "numCopies" => preferences with { NumCopies = reader.Integer(element, name, 1, int.MaxValue) },
                "enforce" => Enforcing(reader, preferences, element, name),
                _ => throw reader.Unknown(member.Name, Where),
            };
        }

        return preferences;
    }

    /// <summary>Reads <c>[[first, last], …]</c>, page numbers counted from 1 as <c>/PrintPageRange</c> counts them.</summary>
    private static List<PdfPageRange> PrintRanges(Reader reader, JsonElement value, string where)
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

            var first = reader.Integer(pair[0], name, 1, int.MaxValue);
            var last = reader.Integer(pair[1], name, 1, int.MaxValue);

            if (last < first)
            {
                throw reader.Invalid(name, "ends before it starts.");
            }

            ranges.Add(new PdfPageRange((PdfPageIndex)(first - 1), (PdfPageIndex)(last - 1)));
            index++;
        }

        return ranges;
    }

    private static PdfViewerPreferences Enforcing(Reader reader, PdfViewerPreferences preferences, JsonElement value, string where)
    {
        reader.Expect(value, JsonValueKind.Array, where, "an array of preference names");
        var names = new List<PdfName>(value.GetArrayLength());

        foreach (var element in value.EnumerateArray())
        {
            names.Add(PdfName.Get(reader.String(element, where)));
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

    private static readonly (string Name, PdfPageLabelPlan Value)[] LabelChoices =
        [("keep", PdfPageLabelPlan.Keep), ("continuous", PdfPageLabelPlan.Continuous), ("perPart", PdfPageLabelPlan.PerPart)];

    private static readonly (string Name, PdfPageLabelStyle Value)[] StyleChoices =
    [
        ("none", PdfPageLabelStyle.None), ("decimal", PdfPageLabelStyle.Decimal), ("upperRoman", PdfPageLabelStyle.UpperRoman),
        ("lowerRoman", PdfPageLabelStyle.LowerRoman), ("upperLetters", PdfPageLabelStyle.UpperLetters), ("lowerLetters", PdfPageLabelStyle.LowerLetters),
    ];

    /// <summary>Reads the plan's values, each error naming the plan and the member it is in.</summary>
    private readonly struct Reader(string path)
    {
        public delegate bool TryCreate<T>(string value, out T result);

        public void Expect(JsonElement value, JsonValueKind kind, string where, string? what = null)
        {
            if (value.ValueKind != kind)
            {
                throw Invalid(where, $"is not {what ?? Article(kind)}.");
            }
        }

        public string String(JsonElement value, string where)
        {
            Expect(value, JsonValueKind.String, where);
            return value.GetString()!;
        }

        public bool Boolean(JsonElement value, string where) => value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Invalid(where, "is not true or false."),
        };

        public int Integer(JsonElement value, string where, int least, int most)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number) || number < least || number > most)
            {
                throw Invalid(where, $"is not a whole number from {least.ToString(CultureInfo.InvariantCulture)}.");
            }

            return number;
        }

        public PageRanges Pages(JsonElement value, string where)
        {
            var text = String(value, where);

            try
            {
                return PageRanges.Parse(text);
            }
            catch (ToolUsageException exception)
            {
                throw Rejected(where, exception.Message);
            }
        }

        public T Choice<T>(JsonElement value, string where, (string Name, T Value)[] choices)
        {
            var text = String(value, where);

            foreach (var (name, choice) in choices)
            {
                if (name == text)
                {
                    return choice;
                }
            }

            var names = new string[choices.Length];

            for (var index = 0; index < choices.Length; index++)
            {
                names[index] = choices[index].Name;
            }

            throw Invalid(where, $"is '{text.Printable()}', none of {string.Join(", ", names)}.");
        }

        public T Name<T>(JsonElement value, string where, TryCreate<T> create)
        {
            var text = String(value, where);

            if (!create(text, out var name))
            {
                throw Invalid(where, $"is '{text.Printable()}', which is no PDF name.");
            }

            return name;
        }

        public ToolUsageException Invalid(string where, string problem) => new($"{path}: {where} {problem}");

        public ToolUsageException Rejected(string where, string message) => new($"{path}: {where}: {message}");

        public ToolUsageException Unknown(string member, string where) =>
            new($"{path}: {where} has a member '{member.Printable()}' that adpdf-merge-plan-1.json does not name.");

        private static string Article(JsonValueKind kind) => kind switch
        {
            JsonValueKind.Object => "an object",
            JsonValueKind.Array => "an array",
            _ => "a string",
        };
    }
}
