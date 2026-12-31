using System.Reflection;
using System.Runtime.ExceptionServices;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf</c>: finds the verb, parses its arguments, runs it, and turns what stopped it into the exit code the table
/// gives. Messages go to the standard error, results to the standard output.
/// </summary>
internal sealed class ToolApplication(IReadOnlyList<IToolCommand> commands)
{
    private static readonly string Unlimited = $"it may without {ToolOption.NoLimits.Name}";

    /// <summary>The application with every verb this version has.</summary>
    public static ToolApplication CreateDefault()
    {
        var opener = new DocumentOpener();
        static PdfStamper Stamper(PdfStampOptions options) => new(options: options);
        static PdfAnnotator Annotator(PdfAnnotatorOptions options) => new(options: options);
        static PdfAssembler Assembler(PdfAssemblyOptions options) => new(options);
        static PdfFontRegistry Fonts() => new(options => options.AddLiberationFonts());
        return new ToolApplication([new InfoCommand(opener), new ValidateCommand(opener), new RepairCommand(opener), new PagesCommand(opener), new NormalizeCommand(opener), new ImposeCommand(opener, options => new PdfImposer(options)), new StampCommand(opener, Stamper, Annotator), new BatesCommand(opener, Stamper), new BarcodeCommand(new PdfGenerator()), new QrBillCommand(opener, Fonts, (fonts, options) => new PdfGenerator(options, fonts), (fonts, options) => new PdfStamper(fonts, options)), new MergeCommand(opener, Assembler), new CollateCommand(opener, Assembler), new SplitCommand(opener, options => new PdfSplitter(options)), new ImagesCommand(Assembler), new OutlineCommand(opener), new UnpackCommand(opener, options => new PdfUnpacker(options)), new AttachmentsCommand(opener), new AnnotationsCommand(opener, Annotator), new FlattenCommand(opener, Annotator), new LayersCommand(opener), new FontsCommand(opener)]);
    }

    /// <summary>The tool's version, as the package carries it.</summary>
    public static string Version { get; } =
        typeof(ToolApplication).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>The verbs.</summary>
    public IReadOnlyList<IToolCommand> Commands { get; } = commands;

    /// <summary>
    /// The stack of the thread a command runs on: a main thread's on Linux and macOS, where Windows gives its main thread
    /// 1.5 MiB.
    /// </summary>
    private const int StackSize = 8 * 1024 * 1024;

    /// <summary>Runs the command line <paramref name="arguments"/>, writing to <paramref name="console"/>.</summary>
    /// <remarks>
    /// The command runs on a thread of its own, with the stack of <see cref="StackSize"/>. Under Native AOT on musl the
    /// main thread's stack is taken to be the few pages it has touched so far, so the runtime's check of the room left
    /// fails from the first nested object and every document reads as nested too deep (#1075); and one size gives the
    /// same room on every system. What the command throws past the errors it reports is thrown again here.
    /// </remarks>
    public ToolExitCode Run(ReadOnlySpan<string> arguments, ToolConsole console, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(console);

        var copied = arguments.ToArray();
        var exitCode = ToolExitCode.Success;
        ExceptionDispatchInfo? failure = null;
        var command = new Thread(
            () =>
            {
                try
                {
                    exitCode = RunHere(copied, console, cancellationToken);
                }
#pragma warning disable CA1031 // Carried to the caller's thread and thrown there: no exception is swallowed.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    failure = ExceptionDispatchInfo.Capture(exception);
                }
            },
            StackSize);
        command.Start();
        command.Join();
        failure?.Throw();
        return exitCode;
    }

    private ToolExitCode RunHere(ReadOnlySpan<string> arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        try
        {
            var exitCode = Dispatch(arguments, console, cancellationToken);
            console.Out.Flush();
            return exitCode;
        }
        catch (ToolUsageException exception)
        {
            console.Error.WriteLine($"adpdf: {exception.Message.Printable()}");
            console.Error.WriteLine("Run 'adpdf --help' for the verbs, 'adpdf <verb> --help' for a verb's options.");
            return ToolExitCode.Usage;
        }
        catch (ToolInputException exception)
        {
            console.Error.WriteLine($"adpdf: {exception.Message.Printable()}");
            return ToolExitCode.Unreadable;
        }
        catch (PdfSignatureInvalidationException exception)
        {
            return Refused(SignatureRefusals.Of(exception), console);
        }
        catch (PdfConformanceException exception)
        {
            // The message quotes the file's metadata, whose control characters a terminal must not obey.
            console.Error.WriteLine($"adpdf: refused: {MarkRefusals.OfClaim(exception).Printable()}");
            return ToolExitCode.Refused;
        }
        catch (ToolRefusedException exception)
        {
            return Refused(exception, console);
        }
        catch (ToolOutputException exception)
        {
            console.Error.WriteLine($"adpdf: {exception.Message.Printable()}");
            return ToolExitCode.OutputFailed;
        }
        catch (PdfWriteException exception)
        {
            console.Error.WriteLine($"adpdf: {exception.Message.Printable()}");
            return ToolExitCode.OutputFailed;
        }
        catch (PdfException exception)
        {
            // What the library throws for a file it cannot read on, whichever verb and phase met it — a guard a valid file
            // reaches while a part is copied or a number is given to a new object included —: the input's fault, never a crash.
            console.Error.WriteLine($"adpdf: {ForTheTool(exception).Printable()}");
            return ToolExitCode.Unreadable;
        }
        finally
        {
            try
            {
                console.Out.Flush();
            }
            catch (ToolOutputException)
            {
                // Only a run that failed has text left here: its own exit code says so already.
            }
        }
    }

    private static ToolExitCode Refused(ToolRefusedException exception, ToolConsole console)
    {
        console.Error.WriteLine($"adpdf: refused: {exception.Message.Printable()}");

        if (exception.Remedy is { } remedy)
        {
            console.Error.WriteLine(remedy);
        }

        return ToolExitCode.Refused;
    }

    /// <summary>
    /// Gives <paramref name="exception"/>'s message, a guard's remedy — a property of the library's options, which the tool
    /// does not take — turned into the option that lifts it.
    /// </summary>
    internal static string ForTheTool(PdfException exception) =>
        exception is PdfLimitExceededException ? WithTheOption(exception.Message) : exception.Message;

    /// <summary>
    /// Gives <paramref name="diagnostic"/>'s message, the remedy of a guard's report turned into the option that lifts it.
    /// </summary>
    internal static string ForTheTool(PdfDiagnostic diagnostic) =>
        diagnostic.Code.Value.StartsWith("limit.", StringComparison.Ordinal) ? WithTheOption(diagnostic.Message) : diagnostic.Message;

    /// <summary>
    /// Gives <paramref name="entry"/> without the library's policy its message names as what let a certification be voided: the
    /// tool's user gave an option, or nothing; and with the option that lifts it in place of the limit that ended the search for
    /// unused resources.
    /// </summary>
    internal static PdfOperationEntry ForTheTool(PdfOperationEntry entry) => entry with
    {
        Message = entry.Message.Replace($", as {nameof(PdfCertifiedPartPolicy)}.{nameof(PdfCertifiedPartPolicy.Insist)} allowed", string.Empty, StringComparison.Ordinal)
            .Replace($"{nameof(PdfReaderLimits)}.{nameof(PdfReaderLimits.MaxResourceSearchMemory)} lets it", Unlimited, StringComparison.Ordinal)
            .Replace($"{nameof(PdfReaderLimits)}.{nameof(PdfReaderLimits.MaxContentCheckLength)} lets it", Unlimited, StringComparison.Ordinal),
    };

    /// <summary>
    /// Gives <paramref name="message"/> with the remedy a guard's message ends with — the property that lifts it, or its
    /// standing at the most the reader can hold — turned into what the tool's user can do; any other message as it is.
    /// </summary>
    private static string WithTheOption(string message)
    {
        return Replaced(" Raise PdfReaderLimits.", " to read past it.", $" Run with {ToolOption.NoLimits.Name} to read past it, for a file you trust.")
            ?? Replaced(" PdfReaderLimits.", " is already at the most the reader can hold.", " The reader cannot read past it, whatever the options.")
            ?? message;

        string? Replaced(string lead, string end, string remedy)
        {
            var start = message.LastIndexOf(lead, StringComparison.Ordinal);

            // The property's name, and nothing else, between the remedy's two parts.
            return start >= 0
                && message.EndsWith(end, StringComparison.Ordinal)
                && message.IndexOf(' ', start + lead.Length) == message.Length - end.Length
                    ? string.Concat(message.AsSpan(0, start), remedy)
                    : null;
        }
    }

    private ToolExitCode Dispatch(ReadOnlySpan<string> arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        if (arguments.IsEmpty)
        {
            WriteHelp(console.Error);
            return ToolExitCode.Usage;
        }

        var verb = arguments[0];

        switch (verb)
        {
            case "-h" or "--help" or "help":
                WriteHelp(console.Out);
                return ToolExitCode.Success;
            case "--version":
                console.Out.WriteLine(Version);
                return ToolExitCode.Success;
        }

        var command = Find(verb) ?? throw new ToolUsageException($"Unknown verb '{verb}'.");
        var parsed = ToolArguments.Parse(arguments[1..], command.Options);

        if (parsed.HelpRequested)
        {
            WriteHelp(console.Out, command);
            return ToolExitCode.Success;
        }

        return command.Run(parsed, console, cancellationToken);
    }

    private IToolCommand? Find(string verb)
    {
        foreach (var command in Commands)
        {
            if (command.Name == verb)
            {
                return command;
            }
        }

        return null;
    }

    private void WriteHelp(TextWriter writer)
    {
        writer.WriteLine($"adpdf {Version}: inspect, validate, repair and edit PDF files.");
        writer.WriteLine();
        writer.WriteLine("Usage: adpdf <verb> [options]");
        writer.WriteLine();
        writer.WriteLine("Verbs:");

        foreach (var command in Commands)
        {
            writer.WriteLine($"  {command.Name,-12}{command.Summary}");
        }

        writer.WriteLine();
        writer.WriteLine("Exit codes: 0 success, 1 findings at error severity, 2 usage, 3 unreadable input,");
        writer.WriteLine("4 refused by policy, 5 undecided, 6 done at a lower level, 7 output not written.");
    }

    private static void WriteHelp(TextWriter writer, IToolCommand command)
    {
        writer.WriteLine($"Usage: adpdf {command.Synopsis} [options]");
        writer.WriteLine();
        writer.WriteLine(command.Summary);
        writer.WriteLine();
        writer.WriteLine("Options:");

        foreach (var option in command.Options)
        {
            var names = option.Alias is null ? option.Name : $"{option.Alias}, {option.Name}";
            var label = option.ValueName is null ? names : $"{names} {option.ValueName}";
            writer.WriteLine($"  {label,-34}{option.Description}");
        }

        writer.WriteLine($"  {"-h, --help",-34}Show this help.");
    }
}
