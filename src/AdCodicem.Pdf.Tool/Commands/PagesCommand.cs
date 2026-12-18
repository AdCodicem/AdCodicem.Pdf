using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf pages IN -o OUT ACTION PAGES</c>: M06's page edits on one document — keep, remove, turn, move, insert pages of
/// another document or blank ones —, saved as a full rewrite or an incremental update, with the report of what an edit took
/// with it.
/// </summary>
internal sealed class PagesCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-pages-1.json";

    private const double PointsPerMillimeter = 72 / 25.4;

    // ISO 32000-2's annex C: a page is at most 14,400 units on a side.
    private const double MaxSide = 14400;

    // A default repair, an update, derives a tree listed twice again but leaves a catalog that names no tree, and numbers
    // nothing again; a rebuild does both.
    private const string RepairFirst = "Run adpdf repair first, with --mode rebuild where the default repair is not enough.";

    private static readonly PdfRectangle A4 = new(0, 0, Math.Round(210 * PointsPerMillimeter, 2), Math.Round(297 * PointsPerMillimeter, 2));

    private static readonly ToolOption Output = new("--output", "-o", "OUT", "The file to write; it may be the input.");
    private static readonly ToolOption Degrees = new("--degrees", null, "N", "rotate: a multiple of 90, clockwise, negative counterclockwise; 90 by default.");
    private static readonly ToolOption To = new("--to", null, "N", "move, insert: the page number the pages go before, or one past the last page to put them last.");
    private static readonly ToolOption From = new("--from", null, "FILE", "insert: the file the pages named come from.");
    private static readonly ToolOption Size = new("--size", null, "SIZE", "insert-blank: a4, letter, or WIDTHxHEIGHT in points; by default the size of the page it goes before.");
    private static readonly ToolOption Incremental = new("--incremental", null, null, "Save as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", null, null, "Write the edit even where it voids a signature.");

    /// <inheritdoc/>
    public string Name => "pages";

    /// <inheritdoc/>
    public string Summary => "Keep, remove, turn, move or insert pages.";

    /// <inheritdoc/>
    public string Synopsis => "pages IN -o OUT select|remove|rotate|move|insert|insert-blank PAGES";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, Degrees, To, From, Size, Incremental, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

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
        var allowInvalidating = arguments.Has(AllowInvalidating.Name);
        var unbounded = arguments.Has(ToolOption.NoLimits.Name);
        var options = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            AllowInvalidatingSignatures = allowInvalidating,
        };

        var from = action == PageAction.Insert ? arguments.Value(From.Name)! : null;
        // The pages inserted are read from their file until the save is written: an output that is that file is written beside
        // it too.
        var file = new OutputFile(output, OutputFile.SameFile(input, output) || (from is not null && OutputFile.SameFile(from, output)));
        PagesResult result;

        using (var document = opener.Open(input, allowEncrypted: false, unbounded))
        {
            using var source = from is null ? null : opener.Open(from, allowEncrypted: false, unbounded);
            var pages = document.Pages;
            var before = pages.Count;
            var named = source is null
                ? Edit(pages, action, ranges, arguments.Value(To.Name), degrees, size, input)
                : Insert(pages, source, from!, ranges, arguments.Value(To.Name), allowInvalidating, unbounded, input);
            var saved = Save(document, file.WritePath, options, input, cancellationToken);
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
            throw new ToolInputException($"{input}: {exception.Message} {RepairFirst}", exception);
        }
    }

    /// <summary>
    /// Inserts the pages of <paramref name="source"/>, read from <paramref name="from"/>, named, in the order named, before the
    /// page at <paramref name="to"/> — or last, when it is one past the last page —, as one part under the policies' defaults;
    /// a certified source is refused unless <paramref name="allowInvalidating"/>.
    /// </summary>
    private static int Insert(IPdfPageCollection pages, IPdfDocument source, string from, PageRanges ranges, string? to, bool allowInvalidating, bool unbounded, string input)
    {
        var count = source.Pages.Count;

        if (count == 0)
        {
            throw new ToolInputException($"{from}: the document has no page to take.");
        }

        IReadOnlyList<int> named;

        try
        {
            named = ranges.Resolve(count, refuseRepeats: true);
        }
        catch (ToolUsageException exception)
        {
            throw new ToolUsageException($"{from.Printable()}: {exception.Message}");
        }

        var place = PlaceOf(to, pages.Count);
        var taken = new PdfPageRange[named.Count];

        for (var at = 0; at < taken.Length; at++)
        {
            taken[at] = PdfPageRange.Of((PdfPageIndex)named[at]);
        }

        try
        {
            pages.Insert(
                (PdfPageIndex)place,
                source,
                new PdfAssemblyPartOptions { Pages = taken },
                new PdfPageInsertOptions { CertifiedParts = allowInvalidating ? PdfCertifiedPartPolicy.Insist : PdfCertifiedPartPolicy.Refuse });
        }
        // What the document holds that an insertion cannot change — its tree, its catalog —, as for the other edits, or no number
        // left above the highest it names for the pages' copies, in either save mode: nothing has changed.
        catch (InvalidOperationException exception)
        {
            throw new ToolInputException($"{input}: {exception.Message} {RepairFirst}", exception);
        }
        // What the other file holds that no copy can take, its fault, before anything is written: a page object its tree
        // lists twice, named twice through it — the ranges, resolved against its count and each page once, leave the library
        // no other argument to refuse —, or a value nesting past what the document reads back, which --no-limits lifts.
        catch (ArgumentException exception) when (exception is not ArgumentOutOfRangeException)
        {
            throw new ToolInputException(
                $"{from}: two of the pages named are one page object its tree lists twice, which one insertion cannot copy twice. Insert them in separate runs.",
                exception);
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or PdfWriteException)
        {
            throw new ToolInputException($"{from}: {exception.Message}{NoLimitsRemedy(exception, unbounded)}", exception);
        }

        return named.Count;
    }

    /// <summary>
    /// The remedy a refusal of the insertion gives: <see cref="ToolOption.NoLimits"/> where the refusal is a write's and names
    /// the <see cref="PdfReaderLimits"/> property whose bound it met — a value nesting past what the document reads back —
    /// and the run is not <paramref name="unbounded"/> already; nothing for a refusal no limit lifts, such as an original of
    /// signed pages past 2 GiB.
    /// </summary>
    internal static string NoLimitsRemedy(Exception exception, bool unbounded) =>
        exception is PdfWriteException && !unbounded && exception.Message.Contains(nameof(PdfReaderLimits), StringComparison.Ordinal)
            ? $" Run with {ToolOption.NoLimits.Name} to read past it, for a file you trust."
            : "";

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

    private static PdfSaveResult Save(IPdfDocument document, string output, PdfSaveOptions options, string input, CancellationToken cancellationToken)
    {
        try
        {
            return document.Save(output, options, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PdfWriteException)
        {
            throw new ToolOutputException($"{output}: {exception.Message}", exception);
        }
        // An update that must number an object of its own where the input names the last number there is: a full rewrite
        // numbers the objects again. The tool saves from no callback, so no other save or read can be running.
        catch (InvalidOperationException exception)
        {
            throw new ToolInputException($"{input}: {exception.Message} Save without --incremental, which numbers the objects again.", exception);
        }
    }

    private static void RefuseStrayOptions(ToolArguments arguments, PageAction action)
    {
        Refuse(Degrees, PageAction.Rotate);
        Refuse(To, PageAction.Move, PageAction.Insert);
        Refuse(From, PageAction.Insert);
        Refuse(Size, PageAction.InsertBlank);

        if (action == PageAction.Insert)
        {
            Require(From);
        }

        if (action is PageAction.Move or PageAction.Insert)
        {
            Require(To);
        }

        void Refuse(ToolOption option, PageAction owner, PageAction? other = null)
        {
            if (action != owner && action != other && arguments.Has(option.Name))
            {
                var owners = other is { } second ? $"{NameOf(owner)} or {NameOf(second)}" : NameOf(owner);
                throw new ToolUsageException($"Option '{option.Name}' goes with {owners} only.");
            }
        }

        void Require(ToolOption option)
        {
            if (!arguments.Has(option.Name))
            {
                throw new ToolUsageException($"Missing option: {option.Name} {option.ValueName}.");
            }
        }
    }

    private static PageAction ActionOf(string value) => value switch
    {
        "select" => PageAction.Select,
        "remove" => PageAction.Remove,
        "rotate" => PageAction.Rotate,
        "move" => PageAction.Move,
        "insert" => PageAction.Insert,
        "insert-blank" => PageAction.InsertBlank,
        _ => throw new ToolUsageException($"Unknown action '{value.Printable()}': select, remove, rotate, move, insert or insert-blank."),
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

        writer.WriteCountsByCode(result.Saved.Report);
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
        writer.WriteOperationEntries("report", result.Saved.Report);
        writer.WriteDiagnostics("diagnostics", result.Saved.Diagnostics);
        writer.WriteEndObject();
    }

    private enum PageAction
    {
        Select,
        Remove,
        Rotate,
        Move,
        Insert,
        InsertBlank,
    }

    private sealed record PagesResult(PageAction Action, int Named, int Before, int After, PdfSaveResult Saved);
}
