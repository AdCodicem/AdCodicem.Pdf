using System.Reflection;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf</c>: finds the verb, parses its arguments, runs it, and turns what stopped it into the exit code the table
/// gives. Messages go to the standard error, results to the standard output.
/// </summary>
internal sealed class ToolApplication(IReadOnlyList<IToolCommand> commands)
{
    /// <summary>The application with every verb this version has.</summary>
    public static ToolApplication CreateDefault()
    {
        var opener = new DocumentOpener();
        return new ToolApplication([new InfoCommand(opener), new ValidateCommand(opener), new RepairCommand(opener), new PagesCommand(opener), new MergeCommand(opener, options => new PdfAssembler(options)), new AttachmentsCommand(opener)]);
    }

    /// <summary>The tool's version, as the package carries it.</summary>
    public static string Version { get; } =
        typeof(ToolApplication).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>The verbs.</summary>
    public IReadOnlyList<IToolCommand> Commands { get; } = commands;

    /// <summary>Runs the command line <paramref name="arguments"/>, writing to <paramref name="console"/>.</summary>
    public ToolExitCode Run(ReadOnlySpan<string> arguments, ToolConsole console, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(console);

        try
        {
            return Dispatch(arguments, console, cancellationToken);
        }
        catch (ToolUsageException exception)
        {
            console.Error.WriteLine($"adpdf: {exception.Message}");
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
            console.Error.WriteLine($"adpdf: refused: {exception.Message}");
            console.Error.WriteLine("Pass --allow-invalidating-signatures to write it anyway.");
            return ToolExitCode.Refused;
        }
        catch (PdfConformanceException exception)
        {
            // The message quotes the file's metadata, whose control characters a terminal must not obey.
            console.Error.WriteLine($"adpdf: refused: {exception.Message.Printable()}");
            return ToolExitCode.Refused;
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
            console.Out.Flush();
        }
    }

    /// <summary>
    /// Gives <paramref name="exception"/>'s message, a guard's remedy — a property of the library's options, which the tool
    /// does not take — turned into the option that lifts it.
    /// </summary>
    internal static string ForTheTool(PdfException exception)
    {
        if (exception is PdfLimitExceededException limit
            && exception.Message.EndsWith($" Raise PdfReaderLimits.{limit.LimitName} to read past it.", StringComparison.Ordinal))
        {
            var cut = exception.Message.Length - $"Raise PdfReaderLimits.{limit.LimitName} to read past it.".Length;
            return $"{exception.Message[..cut]}Run with {ToolOption.NoLimits.Name} to read past it, for a file you trust.";
        }

        return exception.Message;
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
