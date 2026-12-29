using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary><c>adpdf impose IN -o OUT</c>: lays the pages of a document on the sheets of another, on a grid or as a booklet, through <see cref="IPdfImposer"/>.</summary>
internal sealed class ImposeCommand(IDocumentOpener opener, Func<PdfImpositionOptions, IPdfImposer> imposers) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-impose-1.json";

    /// <summary>The most columns and rows <see cref="PdfImpositionLayout.Grid"/> takes.</summary>
    private const int MostCells = 100;

    /// <summary>The longest distance <see cref="PdfImpositionOptions"/> takes.</summary>
    private const double LongestDistance = 14400;

    private static readonly ToolOption Output = new("--output", "The file to write; it may be the input.", "OUT", "-o");
    private static readonly ToolOption Grid = new("--grid", "Lay the pages on a grid: COLUMNSxROWS, as in 2x1.", "GRID");
    private static readonly ToolOption Booklet = new("--booklet", "Lay two pages a side, ordered for sheets printed on both sides and folded together.");
    private static readonly ToolOption Sheet = new("--sheet", "The size of the sheets: a4, letter, or WIDTHxHEIGHT in points; by default made from the pages' own.", "SIZE");
    private static readonly ToolOption Order = new("--order", "With --grid: across, row after row, the default; or down, column after column.", "ORDER");
    private static readonly ToolOption Margins = new("--margins", "The points left empty on each side of a sheet; 0 by default.", "N");
    private static readonly ToolOption Spacing = new("--spacing", "The points left empty between two cells; 0 by default.", "N");
    private static readonly ToolOption Borders = new("--borders", "Draw a thin line around each page.");
    private static readonly ToolOption KeepUpright = new("--keep-upright", "Turn no page: by default, one is turned a quarter where it is then larger.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "Lay the pages of a certified document even though its certification is voided.");

    /// <inheritdoc/>
    public string Name => "impose";

    /// <inheritdoc/>
    public string Summary => "Lay several pages on a sheet, or make a booklet.";

    /// <inheritdoc/>
    public string Synopsis => "impose IN -o OUT --grid GRID|--booklet";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, OutputFile.Overwrite, Grid, Booklet, Sheet, Order, Margins, Spacing, Borders, KeepUpright, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = arguments.Single("IN");
        var output = arguments.Required(Output);
        var layout = LayoutOf(arguments);
        var imposer = imposers(new PdfImpositionOptions
        {
            Layout = layout,
            Sheet = arguments.Value(Sheet.Name) is { } size ? PdfImpositionSheet.Of(PageSizes.SizeOf(size)) : PdfImpositionSheet.FromPages,
            Margin = DistanceOf(arguments, Margins),
            CellSpacing = DistanceOf(arguments, Spacing),
            Borders = arguments.Has(Borders.Name),
            TurnPages = !arguments.Has(KeepUpright.Name),
            SaveOptions = new PdfSaveOptions { Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures },
        });
        using var file = OutputFile.For(output, arguments, console, input);
        ImposeResult result;

        using (var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name)))
        {
            var plan = Analyze(imposer, document, input, cancellationToken);
            var (report, length) = file.Write(stream => (imposer.Write(plan, stream, cancellationToken: cancellationToken), stream.Length));
            result = new ImposeResult(layout, document.Pages.Count, plan.Sheets, length, report);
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

    private static IPdfImpositionPlan Analyze(IPdfImposer imposer, IPdfDocument document, string input, CancellationToken cancellationToken)
    {
        try
        {
            return imposer.Analyze(document, cancellationToken: cancellationToken);
        }
        catch (ArgumentException exception) when (document.Pages.Count > 0)
        {
            throw new ToolUsageException($"The sheets have no room: {exception.WithoutParameter().Replace($" of {nameof(PdfImpositionOptions)}", string.Empty, StringComparison.Ordinal)}");
        }
        // A document without a page, or a file no longer read.
        catch (Exception exception) when (exception is ArgumentException or IOException)
        {
            throw new ToolInputException($"{input}: {exception.WithoutParameter()}", exception);
        }
    }

    private static PdfImpositionLayout LayoutOf(ToolArguments arguments)
    {
        var order = arguments.Value(Order.Name);

        if (arguments.Value(Grid.Name) is not { } grid)
        {
            return !arguments.Has(Booklet.Name) ? throw new ToolUsageException($"Missing option: {Grid.Name} {Grid.ValueName}, or {Booklet.Name}.")
                : order is not null ? throw new ToolUsageException($"Option '{Order.Name}' goes with {Grid.Name} only.")
                : PdfImpositionLayout.Booklet;
        }

        if (arguments.Has(Booklet.Name))
        {
            throw new ToolUsageException($"Options '{Grid.Name}' and '{Booklet.Name}' do not go together.");
        }

        return grid.Split('x', 'X') is [var across, var down] && Cells(across) is { } columns && Cells(down) is { } rows
            ? PdfImpositionLayout.Grid(columns, rows, OrderOf(order))
            : throw new ToolUsageException($"Invalid grid '{grid.Printable()}': COLUMNSxROWS, as in 2x1, each from 1 to {MostCells}.");
    }

    private static double DistanceOf(ToolArguments arguments, ToolOption option)
    {
        var value = arguments.Value(option.Name) ?? "0";

        return Points.Distance(value) is { } distance and <= LongestDistance
            ? distance
            : throw new ToolUsageException($"Invalid value '{value.Printable()}' of {option.Name}: a number of points, up to {LongestDistance}.");
    }

    private static int? Cells(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= MostCells ? number : null;

    private static PdfGridOrder OrderOf(string? value) => value switch
    {
        null or "across" => PdfGridOrder.Across,
        "down" => PdfGridOrder.Down,
        _ => throw new ToolUsageException($"Invalid order '{value.Printable()}': across or down."),
    };

    private static void WriteText(TextWriter writer, ImposeResult result, string output)
    {
        writer.WriteLine($"Laid {result.Pages} {(result.Pages == 1 ? "page" : "pages")} on {result.Sheets.Count} {(result.Sheets.Count == 1 ? "sheet" : "sheets")} into {output.Printable()}: {result.BytesWritten} bytes.");
        writer.WriteCountsByCode(result.Report);
    }

    private static void WriteJson(Utf8JsonWriter writer, ImposeResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartObject("layout");

        switch (result.Layout)
        {
            case PdfGridLayout grid:
                writer.WriteString("kind", "grid");
                writer.WriteNumber("columns", grid.Columns);
                writer.WriteNumber("rows", grid.Rows);
                writer.WriteString("order", grid.Order.ToCamelCase());
                break;
            case PdfBookletLayout:
                writer.WriteString("kind", "booklet");
                break;
        }

        writer.WriteEndObject();
        writer.WriteNumber("pages", result.Pages);
        writer.WriteStartArray("sheets");

        foreach (var sheet in result.Sheets)
        {
            WriteSheet(writer, sheet);
        }

        writer.WriteEndArray();
        writer.WriteWritten(result.BytesWritten, result.Report, result.Report.Entries);
        writer.WriteEndObject();
    }

    private static void WriteSheet(Utf8JsonWriter writer, PdfImposedSheet sheet)
    {
        writer.WriteStartObject();
        writer.WriteNumber("width", sheet.Size.Width);
        writer.WriteNumber("height", sheet.Size.Height);
        writer.WriteStartArray("cells");

        foreach (var cell in sheet.Cells)
        {
            writer.WriteStartObject();
            WriteArea(writer, "area", cell.Area);

            // A blank cell has its area alone.
            if (cell is PdfImposedPage page)
            {
                writer.WriteNumber("pageIndex", page.Page);
                WriteArea(writer, "bounds", page.Bounds);
                writer.WriteNumber("scale", page.Scale);
                writer.WriteBoolean("turned", page.Turned);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteArea(Utf8JsonWriter writer, string name, PdfRectangle area)
    {
        writer.WriteStartArray(name);
        writer.WriteNumberValue(area.Left);
        writer.WriteNumberValue(area.Bottom);
        writer.WriteNumberValue(area.Right);
        writer.WriteNumberValue(area.Top);
        writer.WriteEndArray();
    }

    private sealed record ImposeResult(PdfImpositionLayout Layout, int Pages, IReadOnlyList<PdfImposedSheet> Sheets, long BytesWritten, PdfOperationReport Report);
}
