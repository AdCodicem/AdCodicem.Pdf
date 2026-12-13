using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf pages IN -o OUT ACTION PAGES</c>: M06's page edits on one document — keep, remove, turn, move or insert —,
/// saved as a full rewrite or an incremental update, with the report of what a removal took with it.
/// </summary>
internal sealed class PagesCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-pages-1.json";

    private const double PointsPerMillimeter = 72 / 25.4;

    // ISO 32000-2's annex C: a page is at most 14,400 units on a side.
    private const double MaxSide = 14400;

    private static readonly PdfRectangle A4 = new(0, 0, Math.Round(210 * PointsPerMillimeter, 2), Math.Round(297 * PointsPerMillimeter, 2));

    private static readonly ToolOption Output = new("--output", "-o", "OUT", "The file to write; it may be the input.");
    private static readonly ToolOption Degrees = new("--degrees", null, "N", "rotate: a multiple of 90, clockwise, negative counterclockwise; 90 by default.");
    private static readonly ToolOption To = new("--to", null, "N", "move: the page number the pages are moved before, or one past the last page to move them last.");
    private static readonly ToolOption Size = new("--size", null, "SIZE", "insert-blank: a4, letter, or WIDTHxHEIGHT in points; by default the size of the page it goes before.");
    private static readonly ToolOption Incremental = new("--incremental", null, null, "Save as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", null, null, "Write the edit even where it voids a signature.");

    /// <inheritdoc/>
    public string Name => "pages";

    /// <inheritdoc/>
    public string Summary => "Keep, remove, turn, move or insert pages.";

    /// <inheritdoc/>
    public string Synopsis => "pages IN -o OUT select|remove|rotate|move|insert-blank PAGES";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, Degrees, To, Size, Incremental, AllowInvalidating, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        if (arguments.Positionals.Count != 3)
        {
            throw new ToolUsageException(arguments.Positionals.Count < 3
                ? "Missing arguments: IN, then the action, then the pages."
                : $"Unexpected argument '{arguments.Positionals[3].Printable()}': IN, the action and the pages are expected.");
        }

        var input = arguments.Positionals[0];
        var action = ActionOf(arguments.Positionals[1]);
        var ranges = PageRanges.Parse(arguments.Positionals[2]);
        var output = arguments.Required(Output);
        RefuseStrayOptions(arguments, action);
        var degrees = action == PageAction.Rotate ? DegreesOf(arguments.Value(Degrees.Name)) : 0;
        var size = action == PageAction.InsertBlank ? SizeOf(arguments.Value(Size.Name)) : null;
        var options = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            AllowInvalidatingSignatures = arguments.Has(AllowInvalidating.Name),
        };

        var file = new OutputFile(input, output);
        PagesResult result;

        using (var document = opener.Open(input, allowEncrypted: false))
        {
            var pages = document.Pages;
            var before = pages.Count;
            var named = Edit(pages, action, ranges, arguments.Value(To.Name), degrees, size, input);
            var saved = Save(document, file.WritePath, options, cancellationToken);
            result = new PagesResult(action, named, before, pages.Count, saved);
        }

        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(result, WriteJson);
        }
        else
        {
            WriteText(console.Out, result, output);
        }

        return ToolExitCode.Success;
    }

    private static int Edit(IPdfPageCollection pages, PageAction action, PageRanges ranges, string? to, int degrees, PdfRectangle? size, string input)
    {
        try
        {
            switch (action)
            {
                case PageAction.Select:
                    return Select(pages, ranges.Resolve(pages.Count, refuseRepeats: true));
                case PageAction.Remove:
                    return Remove(pages, ranges.Resolve(pages.Count));
                case PageAction.Rotate:
                    return Rotate(pages, ranges.Resolve(pages.Count), degrees);
                case PageAction.Move:
                    return Move(pages, ranges.Resolve(pages.Count, refuseRepeats: true), PlaceOf(to, pages.Count));
                default:
                    return InsertBlank(pages, ranges.Resolve(pages.Count, pastLast: true), size);
            }
        }
        catch (InvalidOperationException exception)
        {
            throw new ToolInputException($"{input}: {exception.Message} Run adpdf repair first.", exception);
        }
    }

    /// <summary>Keeps the pages named, in the order named: the others are removed, then the kept ones put in order.</summary>
    private static int Select(IPdfPageCollection pages, IReadOnlyList<int> named)
    {
        var kept = new bool[pages.Count];

        foreach (var index in named)
        {
            kept[index] = true;
        }

        var removed = new List<int>(pages.Count - named.Count);

        for (var index = 0; index < kept.Length; index++)
        {
            if (!kept[index])
            {
                removed.Add(index);
            }
        }

        if (removed.Count > 0)
        {
            pages.RemoveAt(Indexes(removed));
        }

        // What is left keeps its order in the file: each page named is brought to its place in turn.
        var order = new List<int>(named.Count);

        for (var index = 0; index < kept.Length; index++)
        {
            if (kept[index])
            {
                order.Add(index);
            }
        }

        for (var place = 0; place < named.Count; place++)
        {
            var at = order.IndexOf(named[place]);

            if (at != place)
            {
                pages.Move((PdfPageIndex)at, (PdfPageIndex)place);
                order.RemoveAt(at);
                order.Insert(place, named[place]);
            }
        }

        return named.Count;
    }

    /// <summary>The page indexes of the pages <paramref name="named"/> names, as the collection's edits take them.</summary>
    private static PdfPageIndex[] Indexes(IReadOnlyList<int> named)
    {
        var indexes = new PdfPageIndex[named.Count];

        for (var at = 0; at < indexes.Length; at++)
        {
            indexes[at] = (PdfPageIndex)named[at];
        }

        return indexes;
    }

    private static int Remove(IPdfPageCollection pages, IReadOnlyList<int> named)
    {
        if (named.Count == pages.Count)
        {
            throw new ToolUsageException("Removing every page leaves no document: keep one at least.");
        }

        pages.RemoveAt(Indexes(named));
        return named.Count;
    }

    private static int Rotate(IPdfPageCollection pages, IReadOnlyList<int> named, int degrees)
    {
        var turn = PdfPageRotation.Create(degrees);

        foreach (var index in named)
        {
            pages.Rotate((PdfPageIndex)index, turn);
        }

        return named.Count;
    }

    /// <summary>
    /// Moves the pages named, in the order named, before the page at <paramref name="place"/> as the document numbers it
    /// now — or last, when it is the page count —, the first page named there and each next one after the one before.
    /// </summary>
    private static int Move(IPdfPageCollection pages, IReadOnlyList<int> named, int place)
    {
        var moving = new bool[pages.Count];

        foreach (var index in named)
        {
            moving[index] = true;
        }

        // The page the moved ones land before: the first one from the place on that does not move itself.
        var anchor = place;

        while (anchor < moving.Length && moving[anchor])
        {
            anchor++;
        }

        var order = new List<int>(pages.Count);

        for (var index = 0; index < pages.Count; index++)
        {
            order.Add(index);
        }

        for (var at = 0; at < named.Count; at++)
        {
            var page = named[at];
            var from = order.IndexOf(page);
            order.RemoveAt(from);
            var to = at > 0 ? order.IndexOf(named[at - 1]) + 1 : anchor < moving.Length ? order.IndexOf(anchor) : order.Count;
            order.Insert(to, page);

            if (from != to)
            {
                pages.Move((PdfPageIndex)from, (PdfPageIndex)to);
            }
        }

        return named.Count;
    }

    /// <summary>Adds a blank page before each page named — after the last when it names the place past it —, the latest first, so that the places hold.</summary>
    private static int InsertBlank(IPdfPageCollection pages, IReadOnlyList<int> named, PdfRectangle? size)
    {
        var places = named.ToArray();
        Array.Sort(places);
        var count = pages.Count;

        for (var at = places.Length - 1; at >= 0; at--)
        {
            var place = places[at];
            var blank = size ?? (count == 0 ? A4 : pages[(PdfPageIndex)(place < count ? place : count - 1)].MediaBox);
            pages.InsertBlank((PdfPageIndex)place, blank);
        }

        return places.Length;
    }

    private static PdfSaveResult Save(IPdfDocument document, string output, PdfSaveOptions options, CancellationToken cancellationToken)
    {
        try
        {
            return document.Save(output, options, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PdfWriteException)
        {
            throw new ToolOutputException($"{output}: {exception.Message}", exception);
        }
    }

    private static void RefuseStrayOptions(ToolArguments arguments, PageAction action)
    {
        Refuse(Degrees, PageAction.Rotate);
        Refuse(To, PageAction.Move);
        Refuse(Size, PageAction.InsertBlank);

        if (action == PageAction.Move && !arguments.Has(To.Name))
        {
            throw new ToolUsageException($"Missing option: {To.Name} {To.ValueName}.");
        }

        void Refuse(ToolOption option, PageAction owner)
        {
            if (action != owner && arguments.Has(option.Name))
            {
                throw new ToolUsageException($"Option '{option.Name}' goes with {NameOf(owner)} only.");
            }
        }
    }

    private static PageAction ActionOf(string value) => value switch
    {
        "select" => PageAction.Select,
        "remove" => PageAction.Remove,
        "rotate" => PageAction.Rotate,
        "move" => PageAction.Move,
        "insert-blank" => PageAction.InsertBlank,
        _ => throw new ToolUsageException($"Unknown action '{value.Printable()}': select, remove, rotate, move or insert-blank."),
    };

    private static string NameOf(PageAction action) => action == PageAction.InsertBlank ? "insert-blank" : action.ToCamelCase();

    private static int DegreesOf(string? value)
    {
        if (value is null)
        {
            return 90;
        }

        return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var degrees) && degrees % 90 == 0
            ? degrees
            : throw new ToolUsageException($"Invalid degrees '{value.Printable()}': a multiple of 90, as in 90, 180 or -90.");
    }

    private static int PlaceOf(string? value, int count) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= count + 1
            ? number - 1
            : throw new ToolUsageException($"Invalid place '{value!.Printable()}': a page number from 1 to {count + 1}, one past the last page.");

    private static PdfRectangle? SizeOf(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (string.Equals(value, "a4", StringComparison.OrdinalIgnoreCase))
        {
            return A4;
        }

        if (string.Equals(value, "letter", StringComparison.OrdinalIgnoreCase))
        {
            return PdfRectangle.Letter;
        }

        var times = value.IndexOf('x', StringComparison.OrdinalIgnoreCase);

        return times > 0
            && double.TryParse(value.AsSpan(0, times), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var width)
            && double.TryParse(value.AsSpan(times + 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var height)
            && width is > 0 and <= MaxSide && height is > 0 and <= MaxSide
            ? new PdfRectangle(0, 0, width, height)
            : throw new ToolUsageException($"Invalid size '{value.Printable()}': a4, letter, or WIDTHxHEIGHT in points, each up to {MaxSide}.");
    }

    private static void WriteText(TextWriter writer, PagesResult result, string output)
    {
        var verb = result.Action switch
        {
            PageAction.Select => "Kept",
            PageAction.Remove => "Removed",
            PageAction.Rotate => "Turned",
            PageAction.Move => "Moved",
            _ => "Inserted",
        };
        var noun = result.Named == 1 ? "page" : "pages";
        var blank = result.Action == PageAction.InsertBlank ? "blank " : string.Empty;
        var mode = result.Saved.Mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite";
        writer.WriteLine($"{verb} {result.Named} {blank}{noun} into {output.Printable()}: {result.After} pages, {mode}, {result.Saved.BytesWritten} bytes.");

        // A removal reports each reference it dropped, hundreds on a long document: the text counts them by code, in the
        // order the codes come; the JSON lists every entry.
        var codes = new List<PdfOperationCode>();
        var counts = new Dictionary<PdfOperationCode, int>();

        foreach (var entry in result.Saved.Report.Entries)
        {
            if (counts.TryGetValue(entry.Code, out var count))
            {
                counts[entry.Code] = count + 1;
            }
            else
            {
                codes.Add(entry.Code);
                counts.Add(entry.Code, 1);
            }
        }

        foreach (var code in codes)
        {
            writer.WriteLine($"  {code}: {counts[code]}");
        }
    }

    private static void WriteJson(Utf8JsonWriter writer, PagesResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteString("action", NameOf(result.Action));
        writer.WriteNumber("named", result.Named);
        writer.WriteStartObject("pages");
        writer.WriteNumber("before", result.Before);
        writer.WriteNumber("after", result.After);
        writer.WriteEndObject();
        writer.WriteString("mode", result.Saved.Mode.ToCamelCase());
        writer.WriteString("version", result.Saved.Version.Value);
        writer.WriteNumber("bytesWritten", result.Saved.BytesWritten);
        writer.WriteStartArray("report");

        foreach (var entry in result.Saved.Report.Entries)
        {
            writer.WriteStartObject();
            writer.WriteString("code", entry.Code.Value);

            if (entry.PageIndex is { } page)
            {
                writer.WriteNumber("pageIndex", page);
            }

            if (entry.ObjectId is { } id)
            {
                writer.WriteObjectId("object", id);
            }

            writer.WriteString("message", entry.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteDiagnostics("diagnostics", result.Saved.Diagnostics);
        writer.WriteEndObject();
    }

    private enum PageAction
    {
        Select,
        Remove,
        Rotate,
        Move,
        InsertBlank,
    }

    private sealed record PagesResult(PageAction Action, int Named, int Before, int After, PdfSaveResult Saved);
}
