using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf split FILE --by STRATEGY -o OUT</c>: M07's split — several documents of one, in a folder or a zip archive, or the plan
/// alone.
/// </summary>
internal sealed class SplitCommand(IDocumentOpener opener, Func<PdfSplitOptions, IPdfSplitter> splitters) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-split-1.json";

    private const string CountPrefix = "count=";
    private const string OutlinePrefix = "outline=";
    private const string RangesPrefix = "ranges=";
    private const string SizePrefix = "size=";

    private static readonly ToolOption By =
        new("--by", "Where a part starts: count=N, every N pages; labels, where the style or the prefix of the page labels changes; outline, at each top bookmark, or outline=N, at each of level N; size=32MB, before a part's file is longer than that, a page longer by itself making a longer part; blank, after each blank page, which is left out; or 'ranges=1-3;4-z', a part for each selection of pages.", "STRATEGY");
    private static readonly ToolOption Output = new("--output", "The folder to write the parts in, made if missing, or a zip archive where OUT ends in .zip. No file is replaced.", "OUT", "-o");
    private static readonly ToolOption FileNames = new("--name", "The names of the parts, of {index}, {title} and {label}; {index}-{title} by default.", "PATTERN");
    private static readonly ToolOption FrontMatter =
        new("--front-matter", "With --by outline, where the pages before the first bookmark go: own, a part of their own, the default, or first, the first bookmark's part.", "PART");
    private static readonly ToolOption KeepSeparators = new("--keep-separators", "With --by blank, keep the blank pages: each opens the part that follows it, or ends the last.");
    private static readonly ToolOption Links =
        new("--links", "What a link to a page of another part becomes: remote, the default, which opens that part's file, kept beside, or drop, removed.", "POLICY");
    private static readonly ToolOption Attachments = new("--attachments", "Which parts carry the document's attached files: first, the default, every or none.", "PARTS");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "Split a certified document even though the parts carry no certification.");
    private static readonly ToolOption DryRun = new("--dry-run", "Show the parts, and write nothing; no OUT is needed.");

    /// <inheritdoc/>
    public string Name => "split";

    /// <inheritdoc/>
    public string Summary => "Make several documents of one.";

    /// <inheritdoc/>
    public string Synopsis => "split FILE --by STRATEGY -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [By, Output, FileNames, FrontMatter, KeepSeparators, Links, Attachments, ToolOption.KeepUnusedResources, AllowInvalidating, DryRun, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = arguments.Single("FILE");
        var strategy = StrategyOf(arguments.Required(By));
        var output = arguments.Has(DryRun.Name) ? null : arguments.Required(Output);
        var splitter = splitters(OptionsOf(arguments, strategy));
        // A pipe or a device holds one file: the archive. Opened last, as a pipe waits for its reader.
        using var piped = output is null ? null : OutputFile.Streamed(output, console);
        using var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name));

        // The splitter refuses such a selection as it analyzes, by its part's number: named here as the command line wrote it. A document
        // with no page is the splitter's to refuse, whatever the strategy.
        if (strategy is PdfRangeSplitStrategy ranges && document.Pages.Count > 0)
        {
            foreach (var selection in ranges.Selections)
            {
                selection.ResolveIn(document, refuseRepeats: true);
            }
        }

        var plan = Analyze(splitter, document, input, cancellationToken);
        var result = output is null ? null : piped is null ? Write(splitter, plan, input, output, cancellationToken) : Write(splitter, plan, input, piped, cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((strategy, plan, result), WriteJson);
        }
        else
        {
            WriteText(console.Out, input, output, plan, result);
        }

        return ToolExitCode.Success;
    }

    private static PdfSplitOptions OptionsOf(ToolArguments arguments, PdfSplitStrategy strategy)
    {
        if (arguments.Has(FrontMatter.Name) && strategy is not PdfOutlineSplitStrategy)
        {
            throw new ToolUsageException($"{FrontMatter.Name} takes {By.Name} outline: only a split by bookmark has front matter.");
        }

        if (arguments.Has(KeepSeparators.Name) && strategy is not PdfSeparatorSplitStrategy)
        {
            throw new ToolUsageException($"{KeepSeparators.Name} takes {By.Name} blank: no other split has separators.");
        }

        var options = new PdfSplitOptions
        {
            Strategy = strategy,
            FrontMatter = arguments.Value(FrontMatter.Name) switch
            {
                null or "own" => PdfSplitFrontMatter.OwnPart,
                "first" => PdfSplitFrontMatter.FirstPart,
                var value => throw new ToolUsageException($"Invalid value '{value.Printable()}' of {FrontMatter.Name}: own or first."),
            },
            Separators = arguments.Has(KeepSeparators.Name) ? PdfSplitSeparators.Keep : PdfSplitSeparators.Drop,
            CrossPartLinks = arguments.Value(Links.Name) switch
            {
                null or "remote" => PdfCrossPartLinks.Remote,
                "drop" => PdfCrossPartLinks.Drop,
                var value => throw new ToolUsageException($"Invalid value '{value.Printable()}' of {Links.Name}: remote or drop."),
            },
            Attachments = arguments.Value(Attachments.Name) switch
            {
                null or "first" => PdfSplitAttachments.FirstPart,
                "every" => PdfSplitAttachments.EveryPart,
                "none" => PdfSplitAttachments.None,
                var value => throw new ToolUsageException($"Invalid value '{value.Printable()}' of {Attachments.Name}: first, every or none."),
            },
            SaveOptions = new PdfSaveOptions { Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures, PruneResources = !arguments.Has(ToolOption.KeepUnusedResources.Name) },
        };

        if (arguments.Value(FileNames.Name) is not { } pattern)
        {
            return options;
        }

        try
        {
            return options with { FileNames = pattern };
        }
        catch (ArgumentException exception)
        {
            throw new ToolUsageException($"Invalid value '{pattern.Printable()}' of {FileNames.Name}: {exception.WithoutParameter()}");
        }
    }

    private static PdfSplitStrategy StrategyOf(string value)
    {
        if (value == "labels")
        {
            return PdfSplitStrategy.ByLabels();
        }

        if (value == "blank")
        {
            return PdfSplitStrategy.BySeparator();
        }

        if (value == "outline")
        {
            return PdfSplitStrategy.ByOutline();
        }

        if (NumberAfter(CountPrefix) is { } count)
        {
            return PdfSplitStrategy.ByPageCount(count);
        }

        if (NumberAfter(OutlinePrefix) is { } level)
        {
            return PdfSplitStrategy.ByOutline(level);
        }

        if (value.StartsWith(SizePrefix, StringComparison.Ordinal))
        {
            return LengthOf(value.AsSpan(SizePrefix.Length)) is { } length
                ? PdfSplitStrategy.BySize(length)
                : throw new ToolUsageException($"Invalid size '{value[SizePrefix.Length..].Printable()}': a number of bytes from 1, or of KB, MB or GB, as in size=32MB.");
        }

        return value.StartsWith(RangesPrefix, StringComparison.Ordinal)
            ? PdfSplitStrategy.ByRanges([.. Selections(value[RangesPrefix.Length..]).Select(PageSelections.Parse)])
            : throw new ToolUsageException($"Invalid strategy '{value.Printable()}': count=N or outline=N, N from 1, outline, labels, size=32MB, blank, or ranges=PAGES;PAGES...");

        int? NumberAfter(string prefix) =>
            value.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(value.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
                ? number
                : null;
    }

    /// <summary>
    /// Reads a size: a whole number of bytes, or of KB, MB or GB of a thousand, a million and a billion bytes, the shorter reading
    /// of a unit some count by 1,024, so that a part of 10 MB is taken by whoever takes 10 MB. Null when it is none, or 0.
    /// </summary>
    private static long? LengthOf(ReadOnlySpan<char> text)
    {
        var unit = 1L;

        foreach (var (suffix, bytes) in (ReadOnlySpan<(string, long)>)[("KB", 1_000), ("MB", 1_000_000), ("GB", 1_000_000_000)])
        {
            if (text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                text = text[..^suffix.Length];
                unit = bytes;
                break;
            }
        }

        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 && number <= long.MaxValue / unit
            ? number * unit
            : null;
    }

    /// <summary>Cuts <paramref name="text"/> at its semicolons, but for one a backslash gives as it is, in a label or a title.</summary>
    private static List<string> Selections(string text)
    {
        var selections = new List<string>();
        var start = 0;

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == ';')
            {
                selections.Add(text[start..i]);
                start = i + 1;
            }
        }

        selections.Add(text[start..]);
        return selections;
    }

    private static IPdfSplitPlan Analyze(IPdfSplitter splitter, IPdfDocument document, string input, CancellationToken cancellationToken)
    {
        try
        {
            return splitter.Analyze(document, cancellationToken: cancellationToken);
        }
        catch (ArgumentException exception)
        {
            throw new ToolInputException($"{input}: {exception.WithoutParameter()}", exception);
        }
        catch (IOException exception)
        {
            throw new ToolInputException($"{input}: {exception.Message}", exception);
        }
    }

    private static PdfSplitResult Write(IPdfSplitter splitter, IPdfSplitPlan plan, string input, StreamedOutput output, CancellationToken cancellationToken)
    {
        try
        {
            var result = output.Write(stream => splitter.Write(plan, PdfSplitOutput.ToZip(stream), cancellationToken: cancellationToken));
            output.Commit();
            return result;
        }
        catch (PdfLimitExceededException exception)
        {
            throw new ToolInputException($"{input}: {ToolApplication.ForTheTool(exception)}", exception);
        }
    }

    private static PdfSplitResult Write(IPdfSplitter splitter, IPdfSplitPlan plan, string input, string output, CancellationToken cancellationToken)
    {
        var archive = output.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        var there = Written();

        try
        {
            return splitter.Write(plan, archive ? PdfSplitOutput.ToZip(output) : PdfSplitOutput.ToFolder(output), cancellationToken: cancellationToken);
        }
        catch (PdfLimitExceededException exception)
        {
            throw new ToolInputException($"{input}: {ToolApplication.ForTheTool(exception)}{Left()}", exception);
        }
        // .NET on Linux throws an ArgumentOutOfRangeException for a file longer than its file system holds.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentOutOfRangeException)
        {
            var message = exception is ArgumentOutOfRangeException tooLong ? tooLong.WithoutParameter() : exception.Message;
            throw new ToolOutputException($"{output}: {message}{Left()}", exception);
        }
        // The document is open and the plan its own: only the output is left to be refused, for a file the document is read from.
        catch (ArgumentException exception)
        {
            throw new ToolUsageException($"{output}: {exception.WithoutParameter()}");
        }

        int Written() => plan.Parts.Count(part => File.Exists(Path.Combine(output, part.FileName)));

        // The parts a failure leaves are whole, and the next run would refuse to replace them.
        string Left() => Written() - there is var left and > 0
            ? $" {left} of {plan.Parts.Count} parts were written in {output}: remove them, or name another folder, before another run."
            : string.Empty;
    }

    private static void WriteText(TextWriter writer, string input, string? output, IPdfSplitPlan plan, PdfSplitResult? result)
    {
        var parts = $"{plan.Parts.Count} {(plan.Parts.Count == 1 ? "part" : "parts")}";
        writer.WriteLine(result is null
            ? $"Would split {input.Printable()} into {parts}:"
            : $"Split {input.Printable()} into {parts} in {output!.Printable()}:");

        for (var i = 0; i < plan.Parts.Count; i++)
        {
            var part = plan.Parts[i];
            var size = result is null ? string.Empty : $", {result.Parts[i].BytesWritten} bytes";
            writer.WriteLine($"  {part.FileName.Printable()}: {(part.Pages.Count == 1 ? "page" : "pages")} {Runs(part.Pages)}{size}");
        }

        writer.WriteCountsByCode([plan.Report, .. result?.Parts.Select(part => part.Report) ?? []]);
    }

    /// <summary>Writes <paramref name="pages"/> as the command line does: numbers counted from 1, a run by its two ends.</summary>
    private static string Runs(IReadOnlyList<PdfPageIndex> pages)
    {
        var text = new StringBuilder();

        for (var i = 0; i < pages.Count; i++)
        {
            var first = (int)pages[i] + 1;
            var last = first;

            while (i + 1 < pages.Count && (int)pages[i + 1] == last)
            {
                last++;
                i++;
            }

            text.Append(text.Length == 0 ? string.Empty : ",").Append(CultureInfo.InvariantCulture, $"{first}");

            if (last > first)
            {
                text.Append(CultureInfo.InvariantCulture, $"-{last}");
            }
        }

        return text.ToString();
    }

    private static void WriteJson(Utf8JsonWriter writer, (PdfSplitStrategy Strategy, IPdfSplitPlan Plan, PdfSplitResult? Result) state)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartObject("by");

        switch (state.Strategy)
        {
            case PdfPageCountSplitStrategy count:
                writer.WriteString("kind", "count");
                writer.WriteNumber("pages", count.PagesPerPart);
                break;
            case PdfLabelSplitStrategy:
                writer.WriteString("kind", "labels");
                break;
            case PdfOutlineSplitStrategy outline:
                writer.WriteString("kind", "outline");
                writer.WriteNumber("level", outline.Level);
                break;
            case PdfSizeSplitStrategy size:
                writer.WriteString("kind", "size");
                writer.WriteNumber("maxBytes", size.MaxPartLength);
                break;
            // StrategyOf gives no separator but a blank page.
            case PdfSeparatorSplitStrategy:
                writer.WriteString("kind", "blank");
                break;
            case PdfRangeSplitStrategy ranges:
                writer.WriteString("kind", "ranges");
                writer.WriteStartArray("ranges");

                foreach (var selection in ranges.Selections)
                {
                    writer.WriteStringValue(selection.ToString());
                }

                writer.WriteEndArray();
                break;
        }

        writer.WriteEndObject();
        writer.WriteBoolean("dryRun", state.Result is null);
        writer.WriteStartArray("parts");

        for (var i = 0; i < state.Plan.Parts.Count; i++)
        {
            WritePart(writer, state.Plan.Parts[i], state.Result?.Parts[i]);
        }

        writer.WriteEndArray();
        writer.WriteOperationEntries("report", state.Plan.Report);
        writer.WriteEndObject();
    }

    private static void WritePart(Utf8JsonWriter writer, PdfSplitPart part, PdfSplitPartResult? written)
    {
        writer.WriteStartObject();
        writer.WriteString("file", part.FileName);
        writer.WriteString("title", part.Title);
        writer.WriteStartArray("pages");

        foreach (var page in part.Pages)
        {
            writer.WriteNumberValue((int)page + 1);
        }

        writer.WriteEndArray();

        if (written is not null)
        {
            writer.WriteWritten(written.BytesWritten, written.Report, written.Report.Entries.Select(ToolApplication.ForTheTool));
        }

        writer.WriteEndObject();
    }
}
