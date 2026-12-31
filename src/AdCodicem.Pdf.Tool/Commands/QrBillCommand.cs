using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf qrbill BILL.json</c>: draws the slip of a Swiss QR-bill (<see cref="QrBillFile"/>) in a document of its own, or on a page added at the
/// end of another; or, with <c>--check</c>, says what is wrong with the bill, and writes nothing.
/// </summary>
internal sealed class QrBillCommand(
    IDocumentOpener opener,
    Func<IPdfFontRegistry> fonts,
    Func<IPdfFontRegistry, PdfGenerationOptions, IPdfGenerator> generators,
    Func<IPdfFontRegistry, PdfStampOptions, IPdfStamper> stampers) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-qrbill-1.json";

    private const double PointsPerMillimeter = 72 / 25.4;

    private static readonly ToolOption Check = new("--check", "Say what is wrong with the bill, and draw nothing.");
    private static readonly ToolOption Output = new("--output", "The file to write; it may be the FILE of --append-to.", "OUT", "-o");
    private static readonly ToolOption Language = new("--language", "The language of the slip, that of the invoice: de, fr, it, rm or en.", "LANGUAGE");
    private static readonly ToolOption AppendTo = new("--append-to", "Add the slip to a document, at the bottom of an A4 page put after its last.", "FILE");
    private static readonly ToolOption Page = new("--page", "The page of a slip alone: a4, the default, with the slip at its bottom, or slip, of its size, with no line around it.", "SIZE");
    private static readonly ToolOption Perforated = new("--perforated", "Leave out the lines and the scissors on an A4 page, for perforated paper.");
    private static readonly ToolOption RemoveBrokenClaims =
        new("--remove-broken-claims", "--append-to: add a slip that breaks the PDF/A or PDF/UA conformance the document claims, and take the claim out.");
    private static readonly ToolOption Incremental = new("--incremental", "--append-to: save as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating = new("--allow-invalidating-signatures", "--append-to: write the slip even where it voids a signature.");

    /// <summary>What says how a document is changed.</summary>
    private static readonly ToolOption[] HowAppended = [RemoveBrokenClaims, Incremental, AllowInvalidating, ToolOption.NoLimits];

    /// <inheritdoc/>
    public string Name => "qrbill";

    /// <inheritdoc/>
    public string Summary => "Draw the slip of a Swiss QR-bill, or check its data.";

    /// <inheritdoc/>
    public string Synopsis => "qrbill BILL.json --language LANGUAGE -o OUT | qrbill BILL.json --check";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Check, Output, OutputFile.OverwriteBut("the FILE of --append-to needs no asking, BILL.json is never replaced"), Language, AppendTo, Page, Perforated, .. HowAppended, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var path = arguments.Single("BILL.json");

        if (arguments.Has(Check.Name))
        {
            foreach (var option in Options)
            {
                if (option != Check && option != ToolOption.Json && arguments.Has(option.Name))
                {
                    throw new ToolUsageException($"Option '{option.Name}' does not go with {Check.Name}, which draws nothing.");
                }
            }

            return Report(arguments, console, console.Out, path, QrBillFile.Read(path) is QrBillFaults faults ? faults : new QrBillFaults([]));
        }

        var output = arguments.Required(Output);
        var language = LanguageOf(arguments.Required(Language));
        CheckTogether(arguments);
        var alone = IsSlipAlone(arguments.Value(Page.Name));

        if (alone && arguments.Has(Perforated.Name))
        {
            throw new ToolUsageException($"Option '{Perforated.Name}' goes with an A4 page: {Page.Name} slip has no line.");
        }

        if (OutputFile.SameFile(path, output))
        {
            throw new ToolUsageException($"{output}: is the bill itself, which the document would replace.");
        }

        // Opened first: where it is the standard output, what is said of the bill goes to the standard error.
        var appendTo = arguments.Value(AppendTo.Name);
        using var file = appendTo is null ? OutputFile.For(output, arguments, console) : OutputFile.For(output, arguments, console, appendTo);

        return QrBillFile.Read(path) switch
        {
            SwissQrBill bill => Draw(bill, language, alone, arguments, console, file, cancellationToken),
            QrBillFaults faults => Report(arguments, console, console.Error, path, faults),
            null => throw new System.Diagnostics.UnreachableException(),
        };
    }

    private ToolExitCode Draw(
        SwissQrBill bill, (SwissQrLanguage Slip, PdfLanguage Text) language, bool alone, ToolArguments arguments, ToolConsole console, OutputFile file, CancellationToken cancellationToken)
    {
        var layout = SwissQrBillLayout.CreateBuilder();
        layout = alone || arguments.Has(Perforated.Name) ? layout.OnPerforatedPaper() : layout.WithScissors();
        var placed = layout.Build();
        void Slip(IPdfCanvas canvas) => canvas.DrawSwissQrBill(bill, language.Slip, placed);
        Drawn drawn = arguments.Value(AppendTo.Name) is not { } appendTo
            ? Alone(alone ? new PdfPageSize(210 * PointsPerMillimeter, 105 * PointsPerMillimeter) : PdfPageSize.A4, language.Text, Slip, file, cancellationToken)
            : Append(appendTo, Slip, arguments, file, cancellationToken);

        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(drawn, WriteJson);
        }
        else
        {
            WriteText(console.Out, drawn, arguments.Required(Output));
        }

        return ToolExitCode.Success;
    }

    private DrawnAlone Alone(PdfPageSize size, PdfLanguage language, Action<IPdfCanvas> slip, OutputFile file, CancellationToken cancellationToken) => file.Write(stream =>
    {
        // Scaled to the paper, the code would be smaller than the 46 mm the guidelines ask for.
        using var document = generators(fonts(), PdfGenerationOptions.CreateBuilder().InLanguage(language).ViewedWith(viewer => viewer.PrintUnscaled()).Build()).Begin(stream);
        slip(document.AddPage(size));
        var report = document.Finish(cancellationToken: cancellationToken);
        return new DrawnAlone(stream.Length, report);
    });

    private DrawnAfter Append(string input, Action<IPdfCanvas> slip, ToolArguments arguments, OutputFile file, CancellationToken cancellationToken)
    {
        var stamper = stampers(fonts(), new PdfStampOptions
        {
            Conformance = arguments.Has(RemoveBrokenClaims.Name) ? PdfConformancePolicy.RemoveBrokenClaims : PdfConformancePolicy.RefuseConformanceLoss,
        });
        using var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name));
        DocumentOpener.RequirePages(document, input);
        var page = document.Pages.Count;

        try
        {
            document.Pages.AddBlank(PageSizes.A4);
            stamper.Draw(document, (PdfPageIndex)page, slip);
        }
        // A page tree that no page can be added to, as for an edit of the pages.
        catch (InvalidOperationException exception)
        {
            throw new ToolInputException($"{input}: {exception.Message} {PagesCommand.RepairFirst}", exception);
        }

        var saving = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
        };
        return new DrawnAfter(page + 1, DocumentSaver.Save(document, file, saving, input, cancellationToken));
    }

    private static void CheckTogether(ToolArguments arguments)
    {
        if (arguments.Has(AppendTo.Name))
        {
            if (arguments.Has(Page.Name))
            {
                throw new ToolUsageException($"Option '{Page.Name}' does not go with {AppendTo.Name}, which adds an A4 page.");
            }

            return;
        }

        foreach (var option in HowAppended)
        {
            if (arguments.Has(option.Name))
            {
                throw new ToolUsageException($"Option '{option.Name}' goes with {AppendTo.Name} only.");
            }
        }
    }

    private static bool IsSlipAlone(string? page) => page?.ToUpperInvariant() switch
    {
        null or "A4" => false,
        "SLIP" => true,
        _ => throw new ToolUsageException($"Invalid page '{page.Printable()}' of {Page.Name}: a4 or slip."),
    };

    private static (SwissQrLanguage Slip, PdfLanguage Text) LanguageOf(string value) => value switch
    {
        "de" => (SwissQrLanguage.German, PdfLanguage.Create(value)),
        "fr" => (SwissQrLanguage.French, PdfLanguage.Create(value)),
        "it" => (SwissQrLanguage.Italian, PdfLanguage.Create(value)),
        "rm" => (SwissQrLanguage.Romansh, PdfLanguage.Create(value)),
        "en" => (SwissQrLanguage.English, PdfLanguage.Create(value)),
        _ => throw new ToolUsageException($"Invalid language '{value.Printable()}' of {Language.Name}: de, fr, it, rm or en."),
    };

    /// <summary>Says what is wrong with a bill: as JSON on the standard output, or as text on <paramref name="writer"/>.</summary>
    private static ToolExitCode Report(ToolArguments arguments, ToolConsole console, TextWriter writer, string path, QrBillFaults faults)
    {
        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(faults, WriteJson);
        }
        else
        {
            WriteFaults(writer, path, faults);
        }

        return faults.Items.Count == 0 ? ToolExitCode.Success : ToolExitCode.Findings;
    }

    private static void WriteFaults(TextWriter writer, string path, QrBillFaults faults)
    {
        foreach (var fault in faults.Items)
        {
            writer.WriteLine($"{fault.Member}: {fault.Message.Printable()} ({fault.Section})");
        }

        var count = faults.Items.Count switch
        {
            0 => "no fault",
            1 => "1 fault",
            var many => string.Create(CultureInfo.InvariantCulture, $"{many} faults"),
        };
        writer.WriteLine($"{path.Printable()}: {count}.");
    }

    private static void WriteText(TextWriter writer, Drawn drawn, string output)
    {
        switch (drawn)
        {
            case DrawnAlone alone:
                writer.WriteLine($"Drew the slip into {output.Printable()}: {alone.BytesWritten} bytes.");
                writer.WriteCountsByCode(alone.Report);
                break;
            case DrawnAfter after:
                var mode = after.Saved.Mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite";
                writer.WriteLine($"Drew the slip on a page put after the others, page {after.Page}, into {output.Printable()}: {mode}, {after.Saved.BytesWritten} bytes.");
                writer.WriteCountsByCode(after.Saved);
                break;
        }
    }

    private static void WriteJson(Utf8JsonWriter writer, QrBillFaults faults)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartArray("faults");

        foreach (var fault in faults.Items)
        {
            writer.WriteStartObject();
            writer.WriteString("member", fault.Member);
            writer.WriteString("message", fault.Message);
            writer.WriteString("section", fault.Section);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteJson(Utf8JsonWriter writer, Drawn drawn)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartArray("faults");
        writer.WriteEndArray();

        switch (drawn)
        {
            case DrawnAlone alone:
                writer.WriteNumber("page", 1);
                writer.WriteNumber("bytesWritten", alone.BytesWritten);
                writer.WriteOperationEntries("report", alone.Report);
                break;
            case DrawnAfter after:
                writer.WriteNumber("page", after.Page);
                writer.WriteString("mode", after.Saved.Mode.ToCamelCase());
                writer.WriteString("version", after.Saved.Version.Value);
                writer.WriteNumber("bytesWritten", after.Saved.BytesWritten);
                writer.WriteOperationEntries("report", after.Saved.Report);
                writer.WriteDiagnostics("diagnostics", after.Saved.Diagnostics);
                break;
        }

        writer.WriteEndObject();
    }

    /// <summary>What a run wrote.</summary>
    private closed record Drawn;

    /// <summary>A document of the slip alone.</summary>
    private sealed record DrawnAlone(long BytesWritten, PdfOperationReport Report) : Drawn;

    /// <summary>A document the slip was added to, on its page of this number, from 1.</summary>
    private sealed record DrawnAfter(int Page, PdfSaveResult Saved) : Drawn;
}
