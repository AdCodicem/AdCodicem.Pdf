using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf barcode SYMBOLOGY --data TEXT -o OUT</c>: a document of one page, the size of the code, for another program to place. Its options are those of a
/// <see cref="BarcodeSpecification"/>, which reads them.
/// </summary>
internal sealed class BarcodeCommand(IPdfGenerator generator) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-barcode-1.json";

    private static readonly ToolOption Output = new("--output", "The file to write.", "OUT", "-o");
    private static readonly ToolOption Data = new("--data", "What the code says.", "TEXT");
    private static readonly ToolOption Width = new("--width", "The width of the code, in points, its quiet zone included.", "N");
    private static readonly ToolOption Height = new("--height", "The height of a code made of bars, its text included, or of a PDF417, in points.", "N");
    private static readonly ToolOption Correct = new("--correct", "How much a code corrects: low, medium, the default, quartile or high for qr; 0 to 8 for pdf417.", "LEVEL");
    private static readonly ToolOption Gs1 = new("--gs1", "TEXT is GS1 data, each AI in parentheses: for code128, qr and datamatrix.");
    private static readonly ToolOption HideText = new("--hide-text", "Print nothing under the bars.");

    /// <summary>The options a specification has, by its names, and what each is there where it is a flag.</summary>
    private static readonly (ToolOption Option, string Name, string? Value)[] Specified =
        [(Data, "data", null), (Width, "width", null), (Height, "height", null), (Correct, "correct", null), (Gs1, "gs1", "yes"), (HideText, "text", "hide")];

    /// <inheritdoc/>
    public string Name => "barcode";

    /// <inheritdoc/>
    public string Summary => "Draw a barcode: code128, ean13, ean8, upca, upce, pdf417, qr or datamatrix.";

    /// <inheritdoc/>
    public string Synopsis => "barcode SYMBOLOGY --data TEXT -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, new(OutputFile.Overwrite.Name, "Replace OUT where it exists."), Data, Width, Height, Correct, Gs1, HideText, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var symbology = arguments.Single("SYMBOLOGY");
        var output = arguments.Required(Output);
        _ = arguments.Required(Data);
        var specification = SpecificationOf(symbology, arguments);
        var size = PageOf(specification);
        using var file = OutputFile.For(output, arguments, console);
        var (bytes, report) = file.Write(stream =>
        {
            using var document = generator.Begin(stream);
            document.AddPage(size).DrawBarcode(specification, 0, 0);
            var finished = document.Finish(cancellationToken: cancellationToken);
            return (stream.Length, finished);
        });
        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((symbology, specification, bytes, report), WriteJson);
        }
        else
        {
            console.Out.WriteLine(FormattableString.Invariant($"Drew a code, {symbology}, of {specification.Width:0.##} by {specification.Height:0.##} points into {output.Printable()}: {bytes} bytes."));
            console.Out.WriteCountsByCode(report);
        }

        return ToolExitCode.Success;
    }

    private static BarcodeSpecification SpecificationOf(string symbology, ToolArguments arguments)
    {
        var text = new StringBuilder(BarcodeMarks.Escaped(symbology));
        var starts = new List<(int Start, ToolOption Option)>();

        foreach (var (option, name, value) in Specified)
        {
            if (arguments.Has(option.Name))
            {
                text.Append(starts.Count == 0 ? '?' : '&');
                starts.Add((text.Length, option));
                text.Append(name).Append('=').Append(value ?? BarcodeMarks.Escaped(arguments.Required(option)));
            }
        }

        switch (BarcodeSpecification.Check(text.ToString()))
        {
            case BarcodeSpecification specification:
                return specification;
            case BarcodeSpecificationFault fault when starts.FindLast(part => part.Start <= fault.Position) is { Option: { } option }:
                throw new ToolUsageException(option.TakesValue
                    ? $"Invalid value '{arguments.Required(option).Printable()}' of {option.Name}: {fault.Message}"
                    : $"Option '{option.Name}' does not go with '{symbology.Printable()}'.");
            case BarcodeSpecificationFault fault:
                throw new ToolUsageException($"Invalid symbology '{symbology.Printable()}': {fault.Message}");
            case null:
                throw new InvalidOperationException("A check gives the specification or the fault.");
        }
    }

    private static PdfPageSize PageOf(BarcodeSpecification specification)
    {
        try
        {
            return new PdfPageSize(specification.Width, specification.Height);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ToolUsageException(FormattableString.Invariant(
                $"The code is {specification.Width:0.##} by {specification.Height:0.##} points, and a page's side is 3 points or more: give another {Width.Name} or {Height.Name}."));
        }
    }

    private static void WriteJson(Utf8JsonWriter writer, (string Symbology, BarcodeSpecification Specification, long Bytes, PdfOperationReport Report) state)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteString("symbology", state.Symbology);
        writer.WriteNumber("width", state.Specification.Width);
        writer.WriteNumber("height", state.Specification.Height);
        writer.WriteWritten(state.Bytes, state.Report, state.Report.Entries);
        writer.WriteEndObject();
    }
}
