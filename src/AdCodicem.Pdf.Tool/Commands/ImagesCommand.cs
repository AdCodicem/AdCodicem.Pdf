using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf images -o OUT IMAGE...</c>: a document of a page per image, or per frame of a TIFF file, in the order given, each the image file's own data —
/// M07's image parts, assembled as a merge is.
/// </summary>
internal sealed class ImagesCommand(Func<PdfAssemblyOptions, IPdfAssembler> assemblers) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-images-1.json";

    /// <summary>What the library says of its refusal of a rewrite: an option of its own, which the tool's user does not have.</summary>
    private const string LibraryOption = $", and {nameof(PdfImagePageOptions)}.{nameof(PdfImagePageOptions.AllowLosslessRewrites)} is false";

    private static readonly ToolOption Output = new("--output", "The file to write.", "OUT", "-o");
    private static readonly ToolOption Size =
        new("--size", "up-to-a4, the image's true size, scaled down to an A4 sheet where it is larger, by default; true; or the page to fit it in, which does not turn to follow it: a4, letter, or WIDTHxHEIGHT in points.", "SIZE");
    private static readonly ToolOption Margin = new("--margin", "The margin left on each side of a page to fit the image in; 0 by default.", "POINTS");
    private static readonly ToolOption Resolution = new("--resolution", "The resolution of an image whose file states none; 96 by default.", "DPI");
    private static readonly ToolOption IgnoreExif = new("--ignore-exif", "Draw each image as it is stored, whatever its EXIF orientation says.");
    private static readonly ToolOption StripMetadata = new("--strip-metadata", "Leave out each file's metadata. Without it, a photograph's location stays in the PDF file.");
    private static readonly ToolOption NoRewrites = new("--no-rewrites", "Refuse an image that must be encoded otherwise, without loss, as some PNG and TIFF files must.");

    /// <inheritdoc/>
    public string Name => "images";

    /// <inheritdoc/>
    public string Summary => "Make one document of image files, a page for each, or for each frame of a TIFF file.";

    /// <inheritdoc/>
    public string Synopsis => "images -o OUT IMAGE...";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, Size, Margin, Resolution, IgnoreExif, StripMetadata, NoRewrites, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var paths = arguments.Positionals;

        if (paths.Count == 0)
        {
            throw new ToolUsageException("Missing argument: IMAGE, one or more.");
        }

        var output = arguments.Required(Output);

        if (paths.Any(path => OutputFile.SameFile(path, output)))
        {
            throw new ToolUsageException($"{output}: is one of the images, which the document would replace.");
        }

        // A shell that expands '-o *.jpg' names the first image as the output, and as no image to read.
        if (IsAnotherFile(output))
        {
            throw new ToolUsageException($"{output}: exists and does not read as a PDF file, which the document would replace. Name the PDF file to write after -o, then the images.");
        }

        var options = new PdfImagePageOptions
        {
            PageSize = SizeOf(arguments.Value(Size.Name), arguments.Value(Margin.Name)),
            FallbackResolution = ResolutionOf(arguments.Value(Resolution.Name)),
            Orientation = arguments.Has(IgnoreExif.Name) ? PdfImageOrientation.AsStored : PdfImageOrientation.Exif,
            Metadata = arguments.Has(StripMetadata.Name) ? PdfImageMetadataPolicy.Strip : PdfImageMetadataPolicy.Keep,
            AllowLosslessRewrites = !arguments.Has(NoRewrites.Name),
        };
        var assembler = assemblers(new PdfAssemblyOptions { ReaderOptions = DocumentOpener.ReaderOptions(arguments.Has(ToolOption.NoLimits.Name)) });
        var result = assembler.WriteFile(Analyze(assembler, paths, options, cancellationToken), output, cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((paths, result), WriteJson);
        }
        else
        {
            var pages = result.Plan.PageCount;
            console.Out.WriteLine($"Made {pages} {(pages == 1 ? "page" : "pages")} of {paths.Count} {(paths.Count == 1 ? "image" : "images")} into {output.Printable()}: {result.BytesWritten} bytes.");
            console.Out.WriteCountsByCode(result.Report);
        }

        return ToolExitCode.Success;
    }

    /// <summary>
    /// Whether <paramref name="path"/> is a file that holds something, and no PDF header where a reader looks for one, in its first
    /// 1,024 bytes: an image of any format, supported or not. One that cannot be read counts as such, since replacing a file
    /// asks no right on it.
    /// </summary>
    private static bool IsAnotherFile(string path)
    {
        try
        {
            if (new FileInfo(path) is not { Exists: true, Length: > 0 })
            {
                return false;
            }

            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> start = stackalloc byte[1024];
            return start[..file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)].IndexOf("%PDF-"u8) < 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static IPdfAssemblyPlan Analyze(IPdfAssembler assembler, IReadOnlyList<string> paths, PdfImagePageOptions options, CancellationToken cancellationToken)
    {
        try
        {
            return assembler.Analyze([.. paths.Select(path => PdfAssemblyPart.FromImage(path, options))], cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (IsTheInputs(exception))
        {
            // The service names a part by its number: the image is found again, alone, so that the message names its file.
            foreach (var path in paths)
            {
                try
                {
                    _ = assembler.Analyze([PdfAssemblyPart.FromImage(path, options)], cancellationToken: cancellationToken);
                }
                catch (Exception refusal) when (IsTheInputs(refusal))
                {
                    throw Refusal(path, refusal);
                }
            }

            // The file that was refused is accepted now: it changed under the run.
            throw new ToolInputException(exception.Message, exception);
        }
    }

    private static bool IsTheInputs(Exception exception) =>
        exception is PdfException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static Exception Refusal(string path, Exception exception)
    {
        // Under the service's own words, which name the part, the image's.
        var message = exception is PdfImageException { InnerException: PdfImageException image } ? image.Message
            : exception is PdfException library ? ToolApplication.ForTheTool(library)
            : exception.Message;

        return exception is PdfImageException { Fault: PdfImageFault.RewriteRefused }
            ? new ToolRefusedException($"{path}: {message.Replace(LibraryOption, $", which {NoRewrites.Name} refuses", StringComparison.Ordinal)}", exception)
            : new ToolInputException($"{path}: {message}", exception);
    }

    private static PdfImagePageSize SizeOf(string? size, string? margin)
    {
        var free = size?.ToUpperInvariant() switch
        {
            null or "UP-TO-A4" => PdfImagePageSize.TrueSizeUpToA4,
            "TRUE" => PdfImagePageSize.TrueSize,
            _ => null,
        };

        if (free is not null)
        {
            return margin is null ? free : throw new ToolUsageException($"Option '{Margin.Name}' goes with a page to fit the image in: {Size.Name} a4, letter or WIDTHxHEIGHT.");
        }

        var box = PageSizes.Parse(size!, "up-to-a4, true, ");
        var points = 0.0;

        if (margin is not null && !double.TryParse(margin, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out points))
        {
            throw new ToolUsageException($"Invalid margin '{margin.Printable()}': a number of points, 0 or more.");
        }

        try
        {
            return PdfImagePageSize.Fit(box, points);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ToolUsageException($"Invalid margin '{margin!.Printable()}': it leaves no room for the image.");
        }
        catch (ArgumentException)
        {
            throw new ToolUsageException($"Invalid size '{size!.Printable()}': a page is 3 points wide and high at least.");
        }
    }

    private static double ResolutionOf(string? value)
    {
        if (value is null)
        {
            return PdfImagePageOptions.Default.FallbackResolution;
        }

        try
        {
            if (double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var resolution))
            {
                return new PdfImagePageOptions { FallbackResolution = resolution }.FallbackResolution;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            // Refused below, with what is no number.
        }

        throw new ToolUsageException($"Invalid resolution '{value.Printable()}': dots per inch, from 10 to 20000.");
    }

    private static void WriteJson(Utf8JsonWriter writer, (IReadOnlyList<string> Paths, AssemblyResult Result) state)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartArray("images");

        for (var at = 0; at < state.Paths.Count; at++)
        {
            writer.WriteStartObject();
            writer.WriteString("file", state.Paths[at]);
            writer.WriteNumber("pages", state.Result.Plan.Parts[at].PageCount);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteAssemblyTotals(state.Result);
        writer.WriteEndObject();
    }
}
