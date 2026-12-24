using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf unpack FILE -o OUT</c>: M07's portfolio unpacking — one volume of a portfolio, a bookmark for each member, the files
/// that give no page attached.
/// </summary>
internal sealed class UnpackCommand(IDocumentOpener opener, Func<PdfUnpackOptions, IPdfUnpacker> unpackers) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-unpack-1.json";

    /// <summary>
    /// How deep portfolios nest under <c>--no-limits</c>: far past any a person made, and less than the 1,000 levels the JSON holds,
    /// two for each portfolio, or the stack.
    /// </summary>
    private const int UnboundedNesting = 400;

    private static readonly ToolOption Output = new("--output", "-o", "OUT", "The file to write; not FILE itself, which the volume does not hold whole.");
    private static readonly ToolOption TitleField = new("--title-field", null, "KEY", "The portfolio's field that titles the bookmarks; each member's description by default.");
    private static readonly ToolOption MakeImagePages = new("--make-image-pages", null, null, "Make pages of the images, which stay attached by default.");
    private static readonly ToolOption KeepCoverPages = new("--keep-cover-pages", null, null, "Keep the portfolio's own pages, which are dropped by default.");
    private static readonly ToolOption RefuseSignedMembers =
        new("--refuse-signed-members", null, null, "Refuse a portfolio with a signed member; by default its pages are carried unsigned, and its original attached.");
    private static readonly ToolOption DryRun = new("--dry-run", null, null, "Show what each member becomes, and write nothing; no OUT is needed.");
    private static readonly ToolOption NoLimits =
        ToolOption.NoLimits with { Description = "Read without the reader's limits, nor those of the nesting, members and scratch files of an unpacking, for a file you trust." };

    /// <inheritdoc/>
    public string Name => "unpack";

    /// <inheritdoc/>
    public string Summary => "Make one document of a portfolio, a bookmark for each member.";

    /// <inheritdoc/>
    public string Synopsis => "unpack FILE -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, TitleField, MakeImagePages, KeepCoverPages, RefuseSignedMembers, DryRun, NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = arguments.Single("FILE");
        var dryRun = arguments.Has(DryRun.Name);
        var output = dryRun ? null : arguments.Required(Output);

        // The received portfolio is evidence, and the volume does not hold it whole.
        if (output is not null && OutputFile.SameFile(input, output))
        {
            throw new ToolUsageException($"{output}: is the portfolio itself, which the volume would replace.");
        }

        var unbounded = arguments.Has(NoLimits.Name);
        var unpacker = unpackers(OptionsOf(arguments, unbounded));
        using var document = opener.Open(input, allowEncrypted: false, unbounded);

        if (document.Portfolio is null)
        {
            throw new ToolInputException($"{input}: the document is no portfolio. Run adpdf attachments to list the files it carries.");
        }

        // A key no field has titles nothing: a slip of the command line, which the volume would only report.
        if (arguments.Value(TitleField.Name) is { } key && !document.Portfolio.Fields.Any(field => field.Key == key))
        {
            var keys = string.Join(", ", document.Portfolio.Fields.Select(field => field.Key));
            throw new ToolUsageException($"Invalid value '{key}' of {TitleField.Name}: the portfolio has {(keys.Length == 0 ? "no field" : $"the fields {keys}")}.");
        }

        using var plan = Analyze(unpacker, document, input, cancellationToken);
        var written = output is null
            ? null
            : new OutputFile(output, beside: true).Write(stream =>
            {
                var report = unpacker.Write(plan, stream, cancellationToken: cancellationToken);
                return new Volume(stream.Length, report, [.. report.Entries.Select(entry => ForTheTool(entry, unbounded))]);
            });

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((plan, written), WriteJson);
        }
        else
        {
            WriteText(console.Out, plan, output, written);
        }

        return ToolExitCode.Success;
    }

    private static PdfUnpackOptions OptionsOf(ToolArguments arguments, bool unbounded)
    {
        var options = new PdfUnpackOptions
        {
            TitleField = arguments.Value(TitleField.Name),
            ImageMembers = arguments.Has(MakeImagePages.Name) ? PdfImageMemberPolicy.MakePages : PdfImageMemberPolicy.KeepAttached,
            CoverPages = arguments.Has(KeepCoverPages.Name) ? PdfCoverPagePolicy.Keep : PdfCoverPagePolicy.Drop,
            SignedMembers = arguments.Has(RefuseSignedMembers.Name) ? PdfSignedMemberPolicy.Refuse : PdfSignedMemberPolicy.AttachOriginal,
            AssemblyOptions = new PdfAssemblyOptions { ReaderOptions = DocumentOpener.ReaderOptions(unbounded) },
        };

        return unbounded
            ? options with { MaxNestingDepth = UnboundedNesting, MaxMembers = int.MaxValue, MaxScratchLength = long.MaxValue }
            : options;
    }

    private static IPdfUnpackPlan Analyze(IPdfUnpacker unpacker, IPdfDocument document, string input, CancellationToken cancellationToken)
    {
        try
        {
            return unpacker.Analyze(document, cancellationToken: cancellationToken);
        }
        catch (PdfSignatureInvalidationException exception)
        {
            // What follows names the library's policies; the tool has its option.
            var policy = exception.Message.LastIndexOf($": {nameof(PdfSignedMemberPolicy)}.", StringComparison.Ordinal);
            var message = policy < 0 ? exception.Message : exception.Message[..policy];
            throw new ToolRefusedException($"{input}: {message}; {RefuseSignedMembers.Name} refuses it.", exception);
        }
        catch (PdfException exception)
        {
            throw new ToolInputException($"{input}: {ToolApplication.ForTheTool(exception)}", exception);
        }
        // .NET on Linux throws an ArgumentOutOfRangeException for a file longer than its file system holds.
        catch (ArgumentException exception) when (exception is not ArgumentOutOfRangeException)
        {
            throw new ToolInputException($"{input}: {exception.WithoutParameter()}", exception);
        }
        // The document is open: what fails now is a compressed member decoded to a scratch file.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            throw new ToolOutputException($"{input}: a member could not be read, or decoded to a temporary file: {(exception is ArgumentException tooLong ? tooLong.WithoutParameter() : exception.Message)}", exception);
        }
    }

    /// <summary>
    /// Gives <paramref name="entry"/>, its message with the members of the library's options it names turned into the tool's
    /// options; a remedy already taken is left out.
    /// </summary>
    private static PdfOperationEntry ForTheTool(PdfOperationEntry entry, bool unbounded) =>
        ToolApplication.ForTheTool(entry with { Message = Worded(entry.Message, unbounded) });

    private static string Worded(string message, bool unbounded)
    {
        var raise = message.LastIndexOf($" Raise {nameof(PdfUnpackOptions)}.", StringComparison.Ordinal);

        if (raise >= 0)
        {
            return unbounded ? message[..raise] : $"{message[..raise]} Run with {NoLimits.Name} to unpack past it, for a file you trust.";
        }

        // The reader's own remedy, quoted in the middle of the sentence that says why a member gives no page.
        const string Lead = "Raise PdfReaderLimits.";
        const string End = " to read past it";

        if (message.IndexOf(Lead, StringComparison.Ordinal) is var start and >= 0
            && message.IndexOf(' ', start + Lead.Length) is var name and >= 0
            && message.AsSpan(name).StartsWith(End))
        {
            message = $"{message[..start]}Run with {NoLimits.Name}{message[name..]}";
        }

        return message
            .Replace($"{nameof(PdfCoverPagePolicy)}.{nameof(PdfCoverPagePolicy.Keep)} keeps", $"{KeepCoverPages.Name} keeps", StringComparison.Ordinal)
            .Replace($"{nameof(PdfReaderLimits)}.{nameof(PdfReaderLimits.MaxDecodedStreamLength)} admits", $"the reader's limits admit, which {NoLimits.Name} lifts", StringComparison.Ordinal);
    }

    private static void WriteText(TextWriter writer, IPdfUnpackPlan plan, string? output, Volume? written)
    {
        var members = $"{plan.Members.Count} {(plan.Members.Count == 1 ? "member" : "members")}";
        var pages = $"{plan.PageCount} {(plan.PageCount == 1 ? "page" : "pages")}";

        writer.WriteLine(written is null
            ? $"Would unpack {members}: {pages}."
            : $"Unpacked {members} into {output!.Printable()}: {pages}, {written.BytesWritten} bytes.");

        WriteMembers(writer, plan.Members, "  ");

        if (written is not null)
        {
            writer.WriteCountsByCode(written.Report);
        }
    }

    private static void WriteMembers(TextWriter writer, IReadOnlyList<PdfUnpackedMember> members, string indent)
    {
        foreach (var member in members)
        {
            var outcome = member.Outcome switch
            {
                PdfUnpackedPages pages => $"{pages.PageCount} {(pages.PageCount == 1 ? "page" : "pages")}",
                PdfUnpackedPortfolio nested => $"a portfolio of {nested.Members.Count}",
                PdfKeptAttachment kept => $"attached, {Words(kept.Reason)}",
            };

            writer.WriteLine($"{indent}{member.Title.Printable()}: {outcome}");

            if (member.Outcome is PdfUnpackedPortfolio portfolio)
            {
                WriteMembers(writer, portfolio.Members, indent + "  ");
            }
        }
    }

    private static string Words(PdfKeptAttachmentReason reason) => reason switch
    {
        PdfKeptAttachmentReason.NotPdf => "neither a PDF nor an image",
        PdfKeptAttachmentReason.Image => "an image",
        PdfKeptAttachmentReason.Encrypted => "encrypted",
        PdfKeptAttachmentReason.Unreadable => "unreadable",
        PdfKeptAttachmentReason.TooDeep => $"nested too deep, without {ToolOption.NoLimits.Name}",
        PdfKeptAttachmentReason.PastLimit => $"past a limit, which {ToolOption.NoLimits.Name} lifts",
        _ => reason.ToCamelCase(),
    };

    private static void WriteJson(Utf8JsonWriter writer, (IPdfUnpackPlan Plan, Volume? Written) state)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteBoolean("dryRun", state.Written is null);
        WriteMembers(writer, state.Plan.Members);
        writer.WriteNumber("pages", state.Plan.PageCount);

        if (state.Written is { } written)
        {
            writer.WriteWritten(written.BytesWritten, written.Report, written.Entries);
        }

        writer.WriteEndObject();
    }

    private static void WriteMembers(Utf8JsonWriter writer, IReadOnlyList<PdfUnpackedMember> members)
    {
        writer.WriteStartArray("members");

        foreach (var member in members)
        {
            writer.WriteStartObject();
            writer.WriteString("file", member.Member.ToString());
            writer.WriteString("title", member.Title);

            if (member.Member.Folder is { } folder)
            {
                writer.WriteString("folder", folder.Name);
            }

            switch (member.Outcome)
            {
                case PdfUnpackedPages pages:
                    writer.WriteString("outcome", "pages");
                    writer.WriteNumber("pages", pages.PageCount);
                    writer.WriteNumber("part", pages.Part);
                    break;
                case PdfUnpackedPortfolio nested:
                    writer.WriteString("outcome", "portfolio");
                    WriteMembers(writer, nested.Members);
                    break;
                case PdfKeptAttachment kept:
                    writer.WriteString("outcome", "attached");
                    writer.WriteString("reason", kept.Reason.ToCamelCase());
                    break;
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>What the write gave: the size of the volume, the service's report, and its entries in the tool's words.</summary>
    private sealed record Volume(long BytesWritten, PdfOperationReport Report, IReadOnlyList<PdfOperationEntry> Entries);
}
