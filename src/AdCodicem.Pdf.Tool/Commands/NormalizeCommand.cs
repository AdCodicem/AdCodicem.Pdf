using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf normalize IN -o OUT</c>: gives pages their boxes, crops them, writes them in points, upright and from the origin, and fits them
/// to a size, in that order, through <see cref="IPdfPageGeometry"/> and the save.
/// </summary>
internal sealed class NormalizeCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-normalize-1.json";

    private const string BoxPrefix = "box=";

    private static readonly ToolOption Output = new("--output", "The file to write; it may be the input.", "OUT", "-o");
    private static readonly ToolOption Fit = new("--fit", "Scale each page to a size and center it: a4, letter, or WIDTHxHEIGHT in points; a page shown lying gets the size lying.", "SIZE");
    private static readonly ToolOption Margins = new("--margins", "With --fit: the points left empty on each side; 0 by default.", "N");
    private static readonly ToolOption Scale = new("--scale", "With --fit: only-shrink, a page smaller than the size keeps its own scale; or fill, what passes the size is cut; by default a page shrinks or grows until all of it fits.", "SCALE");
    private static readonly ToolOption Crop = new("--crop", "Cut margins off each page as its reader sees it: N, or LEFT,TOP,RIGHT,BOTTOM, in points; or keep box=X0,Y0,X1,Y1, in the page's own units.", "AREA");
    private static readonly ToolOption Boxes = new("--boxes", "Give or remove boxes, separated by semicolons: BOX=X0,Y0,X1,Y1 or BOX=remove, BOX being media, crop, bleed, trim or art.", "BOXES");
    private static readonly ToolOption Pages = new("--pages", "The pages to change, as in 1-3,r1; every page by default.", "PAGES");
    private static readonly ToolOption FlattenRotation = new("--flatten-rotation", "Write the pages shown turned as their reader sees them, without a rotation.");
    private static readonly ToolOption MoveOrigin = new("--move-origin", "Move the lower left corner of each page to the origin.");
    private static readonly ToolOption FoldUserUnit = new("--fold-user-unit", "Write the pages that have a user unit in points, at the same size on paper.");
    private static readonly ToolOption Incremental = new("--incremental", "Save as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "Write the change even where it voids a signature.");

    /// <inheritdoc/>
    public string Name => "normalize";

    /// <inheritdoc/>
    public string Summary => "Crop pages, fit them to a size, or write them upright.";

    /// <inheritdoc/>
    public string Synopsis => "normalize IN -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, OutputFile.Overwrite, Fit, Margins, Scale, Crop, Boxes, Pages, FlattenRotation, MoveOrigin, FoldUserUnit, Incremental, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = arguments.Single("IN");
        var output = arguments.Required(Output);
        var selection = arguments.Value(Pages.Name) is { } named ? PageSelections.Parse(named) : null;
        var changes = ChangesOf(arguments);
        var options = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
        };
        using var file = OutputFile.For(output, arguments, console, input);
        NormalizeResult result;

        using (var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name)))
        {
            DocumentOpener.RequirePages(document, input);
            var count = document.Pages.Count;
            var changed = selection?.ResolveIn(document).Count ?? count;
            IPdfPageGeometry pages = selection is null ? document.Pages : document.Pages.Only(selection);

            foreach (var change in changes)
            {
                Apply(change, pages, input);
            }

            result = new NormalizeResult(changes, changed, count, DocumentSaver.Save(document, file, options, input, cancellationToken));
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

    private static void Apply(Change change, IPdfPageGeometry pages, string input)
    {
        try
        {
            change.Make(pages);
        }
        // What the option asks and a page cannot take: an area outside it, margins as wide as the size.
        catch (ArgumentException exception)
        {
            throw new ToolUsageException($"Option '{change.Option.Name}' cannot be followed: {MarkRefusals.PagesFromOne(exception.WithoutParameter())}");
        }
        // What the document holds that cannot change: the message says what to do, in the library's words.
        catch (InvalidOperationException exception)
        {
            var message = MarkRefusals.PagesFromOne(exception.Message).Replace("leave it out with Pages.Only.", $"leave it out with {Pages.Name}.", StringComparison.Ordinal);
            throw new ToolInputException($"{input}: {message}", exception);
        }
    }

    /// <summary>
    /// Gives the changes asked, in the order they are made: each one works on the pages the one before left. What is given in the page's
    /// own units comes before what changes them, and the origin after the rotation, which may put a page elsewhere.
    /// </summary>
    private static List<Change> ChangesOf(ToolArguments arguments)
    {
        var changes = new List<Change>();

        if (arguments.Value(Boxes.Name) is { } given)
        {
            var boxes = BoxesOf(given);
            changes.Add(new Change(Boxes, "boxes", pages => pages.SetBoxes(boxes)));
        }

        if (arguments.Value(Crop.Name) is { } cut)
        {
            var area = AreaOf(cut);
            changes.Add(new Change(Crop, "crop", pages => pages.Crop(area)));
        }

        if (arguments.Has(FoldUserUnit.Name))
        {
            changes.Add(new Change(FoldUserUnit, "foldUserUnit", static pages => pages.FoldUserUnit()));
        }

        if (arguments.Has(FlattenRotation.Name))
        {
            changes.Add(new Change(FlattenRotation, "flattenRotation", static pages => pages.FlattenRotation()));
        }

        if (arguments.Has(MoveOrigin.Name))
        {
            changes.Add(new Change(MoveOrigin, "moveOrigin", static pages => pages.MoveOriginToZero()));
        }

        if (arguments.Value(Fit.Name) is { } sized)
        {
            var size = PageSizes.SizeOf(sized);
            var fit = new PdfPageFitOptions { Margin = MarginOf(arguments.Value(Margins.Name) ?? "0"), Scale = ScaleOf(arguments.Value(Scale.Name)) };
            changes.Add(new Change(Fit, "fit", pages => pages.FitTo(size, fit)));
        }
        else if (arguments.Has(Margins.Name) || arguments.Has(Scale.Name))
        {
            throw new ToolUsageException($"Option '{(arguments.Has(Margins.Name) ? Margins : Scale).Name}' goes with {Fit.Name} only.");
        }

        return changes.Count > 0
            ? changes
            : throw new ToolUsageException($"Nothing to change: give {Fit.Name}, {Crop.Name}, {Boxes.Name}, {FlattenRotation.Name}, {MoveOrigin.Name} or {FoldUserUnit.Name}, one at least.");
    }

    private static double MarginOf(string value) =>
        Points.Distance(value) ?? throw new ToolUsageException($"Invalid margins '{value.Printable()}': a number of points, as in 20.");

    private static PdfPageFitScale ScaleOf(string? value) => value switch
    {
        null => PdfPageFitScale.ShrinkOrGrow,
        "only-shrink" => PdfPageFitScale.OnlyShrink,
        "fill" => PdfPageFitScale.FillPage,
        _ => throw new ToolUsageException($"Invalid scale '{value.Printable()}': only-shrink or fill."),
    };

    private static PdfCropArea AreaOf(string value)
    {
        if (value.StartsWith(BoxPrefix, StringComparison.Ordinal))
        {
            return Points.Corners(value[BoxPrefix.Length..]) is { IsEmpty: false } box ? PdfCropArea.Rectangle(box) : throw Invalid();
        }

        return Points.Distance(value) is { } all ? PdfCropArea.Margins(all)
            : Points.Four(value, signed: false) is var (left, top, right, bottom) ? PdfCropArea.Margins(left, top, right, bottom)
            : throw Invalid();

        ToolUsageException Invalid() =>
            new($"Invalid area '{value.Printable()}': N or LEFT,TOP,RIGHT,BOTTOM, the points to cut, or box=X0,Y0,X1,Y1, two corners of what is kept.");
    }

    private static PdfPageBoxChanges BoxesOf(string value)
    {
        var changes = PdfPageBoxChanges.Default;
        var given = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in value.Split(';'))
        {
            var equals = item.IndexOf('=', StringComparison.Ordinal);
            var name = equals < 0 ? item : item[..equals];
            var change = item.AsSpan(equals + 1) is "remove" ? PdfBoxChange.Remove
                : Points.Corners(item[(equals + 1)..]) is { IsEmpty: false } box ? PdfBoxChange.Set(box)
                : throw new ToolUsageException($"Invalid box '{item.Printable()}': BOX=X0,Y0,X1,Y1, two corners in the page's own units, or BOX=remove.");

            if (!given.Add(name))
            {
                throw new ToolUsageException($"Option '{Boxes.Name}' gives the {name.Printable()} box twice.");
            }

            changes = name switch
            {
                "media" when change is PdfRemovedBox => throw new ToolUsageException("A page has a media box: it is given, never removed."),
                "media" => changes with { Media = change },
                "crop" => changes with { Crop = change },
                "bleed" => changes with { Bleed = change },
                "trim" => changes with { Trim = change },
                "art" => changes with { Art = change },
                _ => throw new ToolUsageException($"Unknown box '{name.Printable()}': media, crop, bleed, trim or art."),
            };
        }

        return changes;
    }

    private static void WriteText(TextWriter writer, NormalizeResult result, string output)
    {
        var mode = result.Saved.Mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite";
        writer.WriteLine($"Normalized {result.Changed} of {result.Count} {(result.Count == 1 ? "page" : "pages")} into {output.Printable()}: {mode}, {result.Saved.BytesWritten} bytes.");
        writer.WriteCountsByCode(result.Saved);
    }

    private static void WriteJson(Utf8JsonWriter writer, NormalizeResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartArray("changes");

        foreach (var change in result.Changes)
        {
            writer.WriteStringValue(change.Name);
        }

        writer.WriteEndArray();
        writer.WriteNumber("named", result.Changed);
        writer.WriteNumber("pages", result.Count);
        writer.WriteString("mode", result.Saved.Mode.ToCamelCase());
        writer.WriteString("version", result.Saved.Version.Value);
        writer.WriteNumber("bytesWritten", result.Saved.BytesWritten);
        writer.WriteOperationEntries("report", result.Saved.Report);
        writer.WriteDiagnostics("diagnostics", result.Saved.Diagnostics);
        writer.WriteEndObject();
    }

    /// <summary>A change to the pages.</summary>
    /// <param name="Option">The option that asks for it.</param>
    /// <param name="Name">Its name in the JSON.</param>
    /// <param name="Make">Makes it.</param>
    private sealed record Change(ToolOption Option, string Name, Action<IPdfPageGeometry> Make);

    private sealed record NormalizeResult(IReadOnlyList<Change> Changes, int Changed, int Count, PdfSaveResult Saved);
}
