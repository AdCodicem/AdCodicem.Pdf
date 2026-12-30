using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// <c>adpdf</c> as a whole (M06, slice 12): the verbs it lists, its help and version, and the exit code each way a run
/// stops gives, from the one table every verb shares.
/// </summary>
public class ToolApplicationTests
{
    [Fact]
    public void The_refusal_of_a_signed_document_shows_no_control_character_of_its_field()
    {
        var run = ToolRun.Of(new ToolApplication([new Refusing()]), "refuse");

        run.ExitCode.Should().Be(ToolExitCode.Refused);
        run.Error.Should().Be("adpdf: refused: The field a\\u001b[31m signs it.\nPass --allow-invalidating-signatures to write it anyway.\n");
    }

    [Fact]
    public void A_usage_error_shows_no_control_character_of_the_command_line()
    {
        var run = ToolRun.Of("in\u001b[31mfo");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain("in\\u001b[31mfo").And.NotContain("\u001b");
    }

    [Fact]
    public void The_exit_codes_are_the_documented_table()
    {
        Enum.GetValues<ToolExitCode>().Select(code => ((int)code, code.ToString())).Should().Equal(
            (0, "Success"), (1, "Findings"), (2, "Usage"), (3, "Unreadable"), (4, "Refused"), (5, "Undecided"), (6, "Degraded"), (7, "OutputFailed"));
    }

    [Fact]
    public void No_argument_is_a_usage_error_that_lists_the_verbs()
    {
        var run = ToolRun.Of();

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Output.Should().BeEmpty();
        run.Error.Should().Contain("Usage: adpdf <verb> [options]").And.Contain("  info ").And.Contain("  validate ").And.Contain("  repair ");
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    public void Help_lists_the_verbs_and_the_exit_codes(string help)
    {
        var run = ToolRun.Of(help);

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().StartWith("adpdf ").And.Contain("Exit codes: 0 success").And.NotContain("\r");
        run.Error.Should().BeEmpty();
    }

    [Fact]
    public void A_verbs_help_lists_its_options()
    {
        var run = ToolRun.Of("repair", "--help");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().StartWith("Usage: adpdf repair IN -o OUT [options]\n")
            .And.Contain("  -o, --output OUT ")
            .And.Contain("  --mode MODE ")
            .And.Contain("  --allow-invalidating-signatures ")
            .And.Contain("  --json ")
            .And.Contain("  -h, --help ");
    }

    [Theory]
    [InlineData("info", "Usage: adpdf info FILE [options]\n")]
    [InlineData("validate", "Usage: adpdf validate FILE [options]\n")]
    [InlineData("merge", "Usage: adpdf merge -o OUT [--plan PLAN] IN[:PAGES]... [options]\n")]
    [InlineData("collate", "Usage: adpdf collate -o OUT IN[:PAGES]... [options]\n")]
    [InlineData("stamp", "Usage: adpdf stamp IN -o OUT [options]\n")]
    [InlineData("bates", "Usage: adpdf bates IN... -o DIR --prefix TEXT --digits N [options]\n")]
    [InlineData("barcode", "Usage: adpdf barcode SYMBOLOGY --data TEXT -o OUT [options]\n")]
    [InlineData("normalize", "Usage: adpdf normalize IN -o OUT [options]\n")]
    [InlineData("impose", "Usage: adpdf impose IN -o OUT --grid GRID|--booklet [options]\n")]
    [InlineData("images", "Usage: adpdf images -o OUT IMAGE... [options]\n")]
    [InlineData("qrbill", "Usage: adpdf qrbill BILL.json --language LANGUAGE -o OUT | qrbill BILL.json --check [options]\n")]
    [InlineData("outline", "Usage: adpdf outline FILE export [-o OUT] | import JSON -o OUT [options]\n")]
    [InlineData("split", "Usage: adpdf split FILE --by STRATEGY -o OUT [options]\n")]
    [InlineData("unpack", "Usage: adpdf unpack FILE -o OUT [options]\n")]
    public void Each_verbs_help_starts_with_its_synopsis(string verb, string synopsis)
    {
        var run = ToolRun.Of(verb, "-h");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().StartWith(synopsis).And.Contain("  --json ");
    }

    [Theory]
    [InlineData(false, "--version")]
    [InlineData(false, "info", "FILE")]
    [InlineData(false, "info", "FILE", "--json")]
    [InlineData(false, "outline", "FILE", "export")]
    [InlineData(true, "info", "FILE")]
    [InlineData(true, "outline", "FILE", "export")]
    public void A_standard_output_that_cannot_be_written_ends_with_the_output_code(bool closed, params string[] arguments)
    {
        var file = Corpus.PathOf("documents/report/libreoffice-report-fr.pdf");
        using var error = new MemoryStream();
        ToolExitCode code;

        using (var console = new ToolConsole(new Unwritable(closed ? new UnauthorizedAccessException("No space left.") : new IOException("No space left.")), error))
        {
            code = ToolApplication.CreateDefault().Run([.. arguments.Select(argument => argument == "FILE" ? file : argument)], console, TestContext.Current.CancellationToken);
        }

        code.Should().Be(ToolExitCode.OutputFailed);
        System.Text.Encoding.UTF8.GetString(error.ToArray()).Should().Be("adpdf: The standard output cannot be written: No space left.\n");
    }

    [Fact]
    public void A_run_that_failed_keeps_its_exit_code_where_its_text_cannot_be_written()
    {
        using var error = new MemoryStream();
        ToolExitCode code;

        using (var console = new ToolConsole(new Unwritable(new IOException("No space left.")), error))
        {
            code = new ToolApplication([new TalkingThenFailing()]).Run(["talk"], console, TestContext.Current.CancellationToken);
        }

        code.Should().Be(ToolExitCode.Unreadable);
        System.Text.Encoding.UTF8.GetString(error.ToArray()).Should().Be("adpdf: It failed.\n");
    }

    [Fact]
    public void The_version_is_the_assemblys()
    {
        var run = ToolRun.Of("--version");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().Be(ToolApplication.Version + "\n");
        ToolApplication.Version.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("Unknown verb 'nope'.", "nope")]
    [InlineData("Unknown verb '--json'.", "--json")]
    [InlineData("Missing argument: FILE.", "info")]
    [InlineData("Unexpected argument 'b.pdf': one FILE is expected.", "info", "a.pdf", "b.pdf")]
    [InlineData("Unknown option '--mode'.", "info", "a.pdf", "--mode", "rebuild")]
    [InlineData("Missing option: -o OUT.", "repair", "a.pdf")]
    [InlineData("Unknown mode 'fast': conservative or rebuild.", "repair", "a.pdf", "-o", "b.pdf", "--mode", "fast")]
    [InlineData("Unknown profile 'pdfa': this version has 'structural'.", "validate", "a.pdf", "--profile", "pdfa")]
    public void A_command_line_the_tool_cannot_act_on_ends_with_the_usage_code(string message, params string[] arguments)
    {
        var run = ToolRun.Of(arguments);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Output.Should().BeEmpty();
        run.Error.Should().Be($"adpdf: {message}\nRun 'adpdf --help' for the verbs, 'adpdf <verb> --help' for a verb's options.\n");
    }

    [Theory]
    [InlineData("info")]
    [InlineData("validate")]
    [InlineData("repair")]
    public void A_missing_input_ends_with_the_unreadable_code(string verb)
    {
        using var directory = new TempDirectory();
        var missing = Path.Combine(directory.Path, "missing.pdf");

        var run = verb == "repair" ? ToolRun.Of(verb, missing, "-o", Path.Combine(directory.Path, "out.pdf")) : ToolRun.Of(verb, missing);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Output.Should().BeEmpty();
        run.Error.Should().StartWith($"adpdf: {missing}: ");
        File.Exists(Path.Combine(directory.Path, "out.pdf")).Should().BeFalse();
    }

    [Fact]
    public void A_file_that_is_not_a_pdf_ends_with_the_unreadable_code()
    {
        using var directory = new TempDirectory();
        var path = ToolRun.WriteFile(directory, [], "empty.pdf");

        var run = ToolRun.Of("info", path);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {path}: ");
    }

    [Fact]
    public void An_empty_argument_is_refused_as_the_callers_and_a_path_no_file_system_takes_ends_with_the_unreadable_code()
    {
        var empty = ToolRun.Of("validate", "");
        var nul = ToolRun.Of("validate", "a\0b.pdf");

        empty.ExitCode.Should().Be(ToolExitCode.Usage);
        empty.Error.Should().StartWith("adpdf: An empty argument names nothing.");
        nul.ExitCode.Should().Be(ToolExitCode.Unreadable);
        nul.Error.Should().StartWith("adpdf: a\\u0000b.pdf: ");
    }

    [Fact]
    public void A_message_that_quotes_hostile_text_cannot_drive_the_terminal()
    {
        using var directory = new TempDirectory();
        var missing = Path.Combine(directory.Path, "a\u001b[2Jb.pdf");

        var run = ToolRun.Of("info", missing);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Contain("a\\u001b[2Jb.pdf").And.NotContain("\u001b");
    }

    [Fact]
    public void An_application_runs_only_the_verbs_it_was_given()
    {
        var command = new FixedCommand();
        var application = new ToolApplication([command]);

        ToolRun.Of(application, "only", "x", "--json").ExitCode.Should().Be(ToolExitCode.Undecided);
        command.Received.Should().NotBeNull();
        command.Received!.Positionals.Should().Equal("x");
        command.Received.Has("--json").Should().BeTrue();
        ToolRun.Of(application, "info", "x").ExitCode.Should().Be(ToolExitCode.Usage);
        application.Commands.Should().Equal(command);
    }

    [Fact]
    public void A_write_the_library_could_not_make_ends_with_the_output_code()
    {
        var application = new ToolApplication([new FixedCommand(() => throw new PdfWriteException("The disk is full."))]);

        var run = ToolRun.Of(application, "only", "x");

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        run.Error.Should().Be("adpdf: The disk is full.\n");
    }

    [Fact]
    public void A_command_runs_on_a_thread_of_its_own_with_room_for_deep_nesting()
    {
        var caller = Environment.CurrentManagedThreadId;
        var thread = caller;
        var blocks = 0;
        var application = new ToolApplication([new FixedCommand(() =>
        {
            thread = Environment.CurrentManagedThreadId;
            blocks = StackBlocks(0);
        })]);

        ToolRun.Of(application, "only", "x").ExitCode.Should().Be(ToolExitCode.Undecided);

        // Room for 4 MiB of frames at the least: a thread given no size has 1.5 MiB on Windows, as its main thread does,
        // and 512 KiB on macOS; on Linux, glibc gives it the 8 MiB of the main thread's limit.
        thread.Should().NotBe(caller);
        blocks.Should().BeGreaterThanOrEqualTo(4 * 1024 / 64);
    }

    [Fact]
    public void What_a_command_throws_past_the_errors_the_tool_reports_reaches_the_caller()
    {
        var application = new ToolApplication([new FixedCommand(() => throw new InvalidOperationException("A bug."))]);

        var run = () => ToolRun.Of(application, "only", "x");

        run.Should().Throw<InvalidOperationException>().WithMessage("A bug.");
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("tab\there", "tab\\u0009here")]
    [InlineData("\u001b[31mred\u009b", "\\u001b[31mred\\u009b")]
    [InlineData("", "")]
    public void Printable_text_escapes_every_control_character(string text, string expected)
    {
        text.Printable().Should().Be(expected);
    }

    [Fact]
    public void An_enumeration_member_is_named_in_camel_case()
    {
        ToolExitCode.OutputFailed.ToCamelCase().Should().Be("outputFailed");
        ((ToolExitCode)42).ToCamelCase().Should().Be("42");
    }

    /// <summary>
    /// Counts the frames of 64 KiB the thread's stack has room for, stopping where the runtime says it would have no more
    /// room, or at 256, past what any test asks.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int StackBlocks(int depth)
    {
        if (depth == 256 || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return depth;
        }

        Span<byte> block = stackalloc byte[64 * 1024];
        block[^1] = 1;
        return StackBlocks(depth + 1) + block[^1] - 1;
    }

    private sealed class FixedCommand(Action? run = null) : IToolCommand
    {
        public string Name => "only";

        public string Summary => "The only verb.";

        public string Synopsis => "only X";

        public IReadOnlyList<ToolOption> Options { get; } = [ToolOption.Json];

        public ToolArguments? Received { get; private set; }

        public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
        {
            Received = arguments;
            run?.Invoke();
            return ToolExitCode.Undecided;
        }
    }

    /// <summary>A verb that writes text, then finds its input unreadable.</summary>
    private sealed class TalkingThenFailing : IToolCommand
    {
        public string Name => "talk";

        public string Summary => "Talk, then fail.";

        public string Synopsis => "talk";

        public IReadOnlyList<ToolOption> Options => [];

        public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
        {
            console.Out.WriteLine("Talking.");
            throw new ToolInputException("It failed.");
        }
    }

    /// <summary>A stream every write to fails, as one redirected to a full disk does, or one closed.</summary>
    private sealed class Unwritable(Exception failure) : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer) => throw failure;
    }

    private sealed class Refusing : IToolCommand
    {
        public string Name => "refuse";

        public string Summary => string.Empty;

        public string Synopsis => string.Empty;

        public IReadOnlyList<ToolOption> Options => [];

        public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken) =>
            throw new Diagnostics.PdfSignatureInvalidationException("The field a\u001b[31m signs it.");
    }
}
