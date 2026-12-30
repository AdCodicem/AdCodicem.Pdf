using System.Diagnostics;
using System.IO.Compression;
using System.Net.Sockets;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <c>-o</c> names for the verbs that write one file: a new file, one that exists, a pipe, a device or a descriptor.</summary>
public class ToolOutputPlaceTests
{
    private const string Report = "documents/report/libreoffice-report-fr.pdf";
    private const string Pipes = "Windows has no named pipe in a folder, and no path for a descriptor.";

    public static bool HasPipes => !OperatingSystem.IsWindows();

    /// <summary>Every verb that writes one file, as a command line that ends before <c>-o</c>.</summary>
    public static TheoryData<string> Verbs => ["repair", "pages", "merge", "collate", "images", "outline-import", "outline-export", "attachments-add", "attachments-remove", "unpack", "normalize", "impose", "stamp", "qrbill"];

    [Theory]
    [MemberData(nameof(Verbs))]
    public void A_file_that_exists_is_replaced_only_when_told(string verb)
    {
        using var directory = new TempDirectory();
        var line = Line(verb, directory);
        var output = ToolRun.WriteFile(directory, [1, 2, 3], "there.bin");

        var refused = ToolRun.Of([.. line, "-o", output]);

        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Should().StartWith($"adpdf: {output}: exists. Pass --overwrite to replace it, or name another file after -o.\n");
        File.ReadAllBytes(output).Should().Equal(1, 2, 3);

        // An empty file is one too.
        File.WriteAllBytes(output, []);
        ToolRun.Of([.. line, "-o", output]).ExitCode.Should().Be(ToolExitCode.Usage);

        var told = ToolRun.Of([.. line, "-o", output, "--overwrite"]);

        told.ExitCode.Should().Be(ToolExitCode.Success, told.Error);
        var files = Directory.GetFiles(directory.Path).Length;
        var fresh = Path.Combine(directory.Path, "fresh.bin");
        ToolRun.Of([.. line, "-o", fresh]).ExitCode.Should().Be(ToolExitCode.Success);
        File.ReadAllBytes(output).Should().Equal(File.ReadAllBytes(fresh));
        Directory.GetFiles(directory.Path).Should().HaveCount(files + 1, "no file is left beside the output");
    }

    [Theory]
    [InlineData("repair")]
    [InlineData("pages")]
    [InlineData("merge")]
    [InlineData("collate")]
    [InlineData("normalize")]
    [InlineData("impose")]
    [InlineData("stamp")]
    [InlineData("outline-import")]
    [InlineData("attachments-add")]
    [InlineData("attachments-remove")]
    public void A_document_read_is_edited_in_place_with_no_option(string verb)
    {
        using var directory = new TempDirectory();
        var line = Line(verb, directory);
        var input = Path.Combine(directory.Path, "in.pdf");
        var before = File.ReadAllBytes(input);

        ToolRun.Of([.. line, "-o", input]).ExitCode.Should().Be(ToolExitCode.Success);

        File.ReadAllBytes(input).Should().NotEqual(before);
    }

    [Fact]
    public void The_file_pages_come_from_is_edited_in_place_too()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, File.ReadAllBytes(Corpus.PathOf(Report)));
        var from = ToolRun.WriteFile(directory, File.ReadAllBytes(Corpus.PathOf(Report)), "from.pdf");

        ToolRun.Of("pages", input, "insert", "1", "--from", from, "--to", "1", "-o", from).ExitCode.Should().Be(ToolExitCode.Success);
    }

    [Fact]
    public void The_first_file_a_shell_expands_after_the_option_is_not_replaced()
    {
        // 'adpdf merge -o *.pdf' is run as 'merge -o a.pdf b.pdf'.
        using var directory = new TempDirectory();
        var bytes = File.ReadAllBytes(Corpus.PathOf(Report));
        var first = ToolRun.WriteFile(directory, bytes, "a.pdf");
        var second = ToolRun.WriteFile(directory, bytes, "b.pdf");

        ToolRun.Of("merge", "-o", first, second).ExitCode.Should().Be(ToolExitCode.Usage);

        File.ReadAllBytes(first).Should().Equal(bytes);
    }

    [Theory]
    [InlineData("images")]
    [InlineData("unpack")]
    [InlineData("outline-export")]
    [InlineData("outline-import")]
    [InlineData("attachments-add")]
    public void A_file_read_that_the_output_would_lose_is_refused_whatever_the_options(string verb)
    {
        using var directory = new TempDirectory();
        var line = Line(verb, directory);
        var read = verb switch { "images" => "in.jpg", "outline-import" => "in.json", "attachments-add" => "in.txt", _ => "in.pdf" };
        var path = Path.Combine(directory.Path, read);
        var before = File.ReadAllBytes(path);

        ToolRun.Of([.. line, "-o", path, "--overwrite"]).ExitCode.Should().Be(ToolExitCode.Usage);

        File.ReadAllBytes(path).Should().Equal(before);
    }

    [Theory]
    [InlineData("repair", "in.pdf", true, "a document the verb reads needs no asking")]
    [InlineData("pages", "in.pdf", true, "a document the verb reads needs no asking")]
    [InlineData("merge", "in.pdf", true, "a part needs no asking, the plan and the packet it names are never replaced")]
    [InlineData("collate", "in.pdf", true, "a document the verb reads needs no asking")]
    [InlineData("images", "in.jpg", false, "an IMAGE given is never replaced")]
    [InlineData("qrbill", "in.pdf", true, "the FILE of --append-to needs no asking, BILL.json is never replaced")]
    [InlineData("qrbill", "bill.json", false, "the FILE of --append-to needs no asking, BILL.json is never replaced")]
    [InlineData("unpack", "in.pdf", false, "FILE is never replaced")]
    [InlineData("outline-import", "in.pdf", true, "import: FILE needs no asking, JSON is never replaced; export: FILE is never replaced")]
    [InlineData("outline-import", "in.json", false, "import: FILE needs no asking, JSON is never replaced; export: FILE is never replaced")]
    [InlineData("outline-export", "in.pdf", false, "import: FILE needs no asking, JSON is never replaced; export: FILE is never replaced")]
    [InlineData("attachments-add", "in.pdf", true, "FILE needs no asking, a file to attach is never replaced")]
    [InlineData("attachments-add", "in.txt", false, "FILE needs no asking, a file to attach is never replaced")]
    [InlineData("attachments-remove", "in.pdf", true, "FILE needs no asking, a file to attach is never replaced")]
    public void The_help_says_which_files_a_verb_reads_it_may_replace(string verb, string read, bool replaced, string said)
    {
        using var directory = new TempDirectory();
        var line = Line(verb, directory);
        string[] asked = replaced ? [] : ["--overwrite"];

        ToolRun.Of(line[0], "--help").Output.Should().MatchRegex($"\n  --overwrite +(add, remove: r|R)eplace OUT where it is a file that exists; {said}\\.\n");

        ToolRun.Of([.. line, "-o", Path.Combine(directory.Path, read), .. asked]).ExitCode.Should().Be(replaced ? ToolExitCode.Success : ToolExitCode.Usage);
    }

    [Theory]
    [InlineData("outline", "export")]
    [InlineData("attachments", "list")]
    [InlineData("attachments", "extract", "-o", "out")]
    public void The_option_goes_with_a_file_to_write_only(string verb, params string[] rest) =>
        ToolRun.Of([verb, Corpus.PathOf(Report), .. rest, "--overwrite"]).ExitCode.Should().Be(ToolExitCode.Usage);

    [Fact]
    public void A_file_made_while_the_verb_runs_is_not_replaced()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "late.pdf");

        var write = () =>
        {
            using var console = new ToolConsole(new MemoryStream(), new MemoryStream());
            using var file = OutputFile.For(output, ToolArguments.Parse([], [OutputFile.Overwrite]), console);
            file.Write(stream =>
            {
                stream.WriteByte(9);
                return true;
            });
            File.WriteAllBytes(output, [1]);
            file.Commit();
        };

        write.Should().Throw<ToolOutputException>();
        Directory.GetFiles(directory.Path).Should().Equal(output);
        File.ReadAllBytes(output).Should().Equal(1);
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public void A_link_that_leads_nowhere_is_not_replaced()
    {
        using var directory = new TempDirectory();
        var link = Path.Combine(directory.Path, "link.pdf");
        File.CreateSymbolicLink(link, Path.Combine(directory.Path, "gone.pdf"));

        ToolRun.Of("repair", Corpus.PathOf(Report), "-o", link).ExitCode.Should().Be(ToolExitCode.Usage);

        new FileInfo(link).LinkTarget.Should().NotBeNull();
        ToolRun.Of("repair", Corpus.PathOf(Report), "-o", link, "--overwrite").ExitCode.Should().Be(ToolExitCode.Success);
        new FileInfo(link).LinkTarget.Should().BeNull();
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public void A_link_to_a_folder_is_said_to_be_a_folder()
    {
        using var directory = new TempDirectory();
        var link = Path.Combine(directory.Path, "link");
        File.CreateSymbolicLink(link, directory.Path);

        ToolRun.Of("repair", Corpus.PathOf(Report), "-o", link).Error.Should().Contain("names a folder, not a file to write.");
    }

    [Theory(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    [InlineData("\"$@\" -o /dev/stdout >&- < /dev/null")]
    [InlineData("\"$@\" -o /dev/fd/4 4>&-")]
    [InlineData("\"$@\" -o /dev/fd/5 5>&-")]
    [InlineData("\"$@\" -o /dev/fd/6 6>&-")]
    public async Task A_descriptor_the_shell_did_not_open_is_refused(string script)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux alone tells a descriptor given to the process from its own.");
        using var directory = new TempDirectory();

        var (code, error) = await Shell(directory, script, ["repair", Corpus.PathOf(Report)]);

        code.Should().Be((int)ToolExitCode.OutputFailed);
        error.Should().EndWith(": no such descriptor is open.\n");
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public async Task A_thread_s_name_of_a_descriptor_is_one_too()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux alone lists them.");
        using var directory = new TempDirectory();

        var (code, error) = await Shell(directory, "\"$@\" -o /proc/thread-self/fd/1 > read.pdf", ["repair", Corpus.PathOf(Report)]);

        code.Should().Be(0, error);
        new FileInfo(Path.Combine(directory.Path, "read.pdf")).Length.Should().BePositive();
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public async Task A_report_the_standard_error_does_not_take_ends_the_run_with_the_output_code()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The device that is always full is Linux's.");
        using var directory = new TempDirectory();

        (await Shell(directory, "\"$@\" -o /dev/stdout > read.pdf 2> /dev/full", ["repair", Corpus.PathOf(Report)])).Code.Should().Be((int)ToolExitCode.OutputFailed);
        // A message lost leaves the exit code.
        (await Shell(directory, "\"$@\" 2> /dev/full", ["repair", "missing.pdf", "-o", "out.pdf"])).Code.Should().Be((int)ToolExitCode.Unreadable);
    }

    [Theory(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    [MemberData(nameof(Verbs))]
    public async Task The_standard_output_takes_the_document_alone(string verb)
    {
        using var directory = new TempDirectory();
        var line = Line(verb, directory);
        var written = Path.Combine(directory.Path, "written.bin");
        var file = ToolRun.Of([.. line, "-o", written, "--json"]);
        var redirected = Path.Combine(directory.Path, "redirected.bin");
        File.WriteAllText(redirected, "before\n");

        // Two runs append to what the shell writes before them, and what it writes next comes after.
        var (code, error) = await Shell(directory, "{ echo one; \"$@\" -o /dev/stdout --json; r=$?; echo two; exit $r; } >> redirected.bin", line);

        code.Should().Be(0, error);
        File.ReadAllBytes(redirected).Should().Equal([.. "before\none\n"u8, .. File.ReadAllBytes(written), .. "two\n"u8]);
        error.Should().Be(file.Output, "the report goes beside the document, and says the same");
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public async Task What_the_shell_writes_next_in_the_file_comes_after_the_document()
    {
        using var directory = new TempDirectory();

        // Not opened to append: each writes where the one before left the descriptor.
        var (code, error) = await Shell(directory, "\"$@\" -o written.pdf >&2; { \"$@\" -o /dev/stdout; r=$?; echo two; exit $r; } > redirected.bin", ["repair", Corpus.PathOf(Report)]);

        code.Should().Be(0, error);
        File.ReadAllBytes(Path.Combine(directory.Path, "redirected.bin")).Should()
            .Equal([.. File.ReadAllBytes(Path.Combine(directory.Path, "written.pdf")), .. "two\n"u8]);
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public async Task A_split_into_the_standard_output_is_an_archive()
    {
        using var directory = new TempDirectory();
        string[] line = ["split", Corpus.PathOf(Report), "--by", "count=1"];

        var (code, error) = await Shell(directory, "\"$@\" -o /dev/stdout | cat > parts.bin; exit ${PIPESTATUS[0]}", line);

        code.Should().Be(0, error);
        error.Should().StartWith($"Split {Corpus.PathOf(Report)} into ");
        using var archive = await ZipFile.OpenReadAsync(Path.Combine(directory.Path, "parts.bin"), TestContext.Current.CancellationToken);
        archive.Entries.Should().HaveCountGreaterThan(1);
    }

    [Theory(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    [InlineData("\"$@\" -o /dev/stdout | head -c 9 > head.bin; exit ${PIPESTATUS[0]}")]
    [InlineData("mkfifo p; head -c 9 p > head.bin & \"$@\" -o p")]
    public async Task A_reader_that_leaves_early_ends_the_run_with_the_output_code(string script)
    {
        using var directory = new TempDirectory();
        // Longer than a pipe holds, so that the writer is there when the reader leaves.
        string[] line = ["repair", Corpus.PathOf("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf")];

        var (code, error) = await Shell(directory, script, line);

        code.Should().Be((int)ToolExitCode.OutputFailed, error);
        error.Should().StartWith("adpdf: ").And.NotContain("   at ");
    }

    [Fact]
    public void What_is_streamed_is_written_forward_alone_and_counted()
    {
        using var under = new MemoryStream();
        using var output = new StreamedOutput("a pipe", under);

        var written = output.Write(stream =>
        {
            stream.CanWrite.Should().BeTrue();
            stream.CanRead.Should().BeFalse();
            stream.CanSeek.Should().BeFalse();
            stream.Invoking(refused => refused.ReadByte()).Should().Throw<NotSupportedException>();
            stream.Invoking(refused => refused.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
            stream.Invoking(refused => refused.Position = 0).Should().Throw<NotSupportedException>();
            stream.Invoking(refused => refused.SetLength(0)).Should().Throw<NotSupportedException>();

            stream.Write([0, 1, 2, 3], 1, 3);
            stream.WriteByte(4);

            return (stream.Position, stream.Length);
        });

        written.Should().Be((4, 4));
        // Left open for its owner, who may have more to write after the document.
        under.CanWrite.Should().BeTrue();
        under.ToArray().Should().Equal(1, 2, 3, 4);
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public async Task A_named_pipe_is_written_into_and_stays()
    {
        using var directory = new TempDirectory();
        string[] line = ["repair", Corpus.PathOf(Report)];

        // The reader waits before the verb runs, and must not be let go by a look at the pipe.
        var (code, error) = await Shell(directory, "mkfifo p; cat p > read.pdf & sleep 0.2; \"$@\" -o p; r=$?; wait; test -p p || exit 99; exit $r", line);

        code.Should().Be(0, error);
        var written = Path.Combine(directory.Path, "written.pdf");
        ToolRun.Of([.. line, "-o", written]).ExitCode.Should().Be(ToolExitCode.Success);
        File.ReadAllBytes(Path.Combine(directory.Path, "read.pdf")).Should().Equal(File.ReadAllBytes(written));
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public async Task Another_descriptor_is_written_into()
    {
        using var directory = new TempDirectory();

        var (code, error) = await Shell(directory, "\"$@\" -o /dev/fd/3 3> read.pdf", ["repair", Corpus.PathOf(Report)]);

        code.Should().Be(0, error);
        using var document = new PdfReader().Open(Path.Combine(directory.Path, "read.pdf"));
        document.Pages.Count.Should().BePositive();
    }

    [Theory(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    [InlineData("mkfifo p; ln -s p link; timeout 30 cat p > read.pdf & sleep 0.2; \"$@\" -o link; r=$?; test -p p && test -L link || exit 99; wait; exit $r")]
    // Another process's descriptor, tied to a pipe with no name.
    [InlineData("exec 9> >(cat > read.pdf); reader=$!; \"$@\" -o /proc/$$/fd/9 9>&-; r=$?; exec 9>&-; wait $reader; exit $r")]
    public async Task A_pipe_is_found_through_what_leads_to_it(string script)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux alone lists another process's descriptors.");
        using var directory = new TempDirectory();

        var (code, error) = await Shell(directory, script, ["repair", Corpus.PathOf(Report)]);

        code.Should().Be(0, error);
        using var document = new PdfReader().Open(Path.Combine(directory.Path, "read.pdf"));
        document.Pages.Count.Should().BePositive();
    }

    [Fact]
    public void A_folder_named_as_the_system_s_is_one_as_any_other()
    {
        using var directory = new TempDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(directory.Path, "fd"));
        using var document = new PdfReader().Open(Corpus.PathOf(Report));

        document.Save(Path.Combine(folder.FullName, "1"));
        ToolRun.Of("repair", Corpus.PathOf(Report), "-o", Path.Combine(folder.FullName, "2")).ExitCode.Should().Be(ToolExitCode.Success);

        folder.GetFiles().Should().HaveCount(2).And.OnlyContain(file => file.Length > 0);
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public void A_device_is_written_into_and_a_descriptor_that_is_not_open_is_refused()
    {
        ToolRun.Of("repair", Corpus.PathOf(Report), "-o", "/dev/null").ExitCode.Should().Be(ToolExitCode.Success);
        File.Exists("/dev/null").Should().BeTrue();

        ToolRun.Of("repair", Corpus.PathOf(Report), "-o", "/dev/fd/987654").ExitCode.Should().Be(ToolExitCode.OutputFailed);

        if (OperatingSystem.IsLinux())
        {
            ToolRun.Of("repair", Corpus.PathOf(Report), "-o", "/dev/fd/987654").Error.Should().EndWith(": no such descriptor is open.\n");
            // Beside the descriptors, not one of them.
            ToolRun.Of("repair", Corpus.PathOf(Report), "-o", "/proc/self/fdinfo/1", "--overwrite").Error.Should().Contain("/proc/self/fdinfo/1: ").And.NotContain("descriptor");
        }

        if (OperatingSystem.IsLinux())
        {
            // The device that is always full.
            ToolRun.Of("repair", Corpus.PathOf(Report), "-o", "/dev/full").ExitCode.Should().Be(ToolExitCode.OutputFailed);
        }
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public async Task The_library_refuses_a_path_that_names_no_file()
    {
        using var directory = new TempDirectory();
        using var document = new PdfReader().Open(Corpus.PathOf(Report));
        var pipe = Path.Combine(directory.Path, "p");
        (await Shell(directory, "mkfifo p", [])).Code.Should().Be(0);
        var link = Path.Combine(directory.Path, "link");
        File.CreateSymbolicLink(link, "p");

        foreach (var path in (string[])[pipe, link, "/dev/null", "/dev/stdout", "/dev/fd/1"])
        {
            document.Invoking(refused => refused.Save(path)).Should().Throw<ArgumentException>().WithParameterName("path").WithMessage("The path names a pipe, a device or a descriptor*");
            // Refused at the call, not when the task is awaited.
            Action save = () => document.SaveAsync(path).AsTask();
            save.Should().Throw<ArgumentException>();
        }

        var splitter = new PdfSplitter();
        var plan = splitter.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);

        foreach (var overwrite in (bool[])[false, true])
        {
            splitter.Invoking(refused => refused.Write(plan, PdfSplitOutput.ToZip(pipe, overwrite))).Should().Throw<ArgumentException>();
        }

        Directory.GetFiles(directory.Path).Should().BeEquivalentTo(pipe, link);
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public void The_library_replaces_nothing_it_cannot_open_to_tell_what_it_is()
    {
        // A socket opens to no one, root included.
        using var directory = new TempDirectory();
        using var document = new PdfReader().Open(Corpus.PathOf(Report));
        var path = Path.Combine(directory.Path, "s");
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(path));

        document.Invoking(refused => refused.Save(path)).Should().Throw<IOException>();

        new FileInfo(path).Length.Should().Be(0);
        Directory.GetFileSystemEntries(directory.Path).Should().Equal(path);
        ToolRun.Of("repair", Corpus.PathOf(Report), "-o", path, "--overwrite").ExitCode.Should().Be(ToolExitCode.OutputFailed);
    }

    [Fact]
    public void The_library_replaces_an_empty_file()
    {
        using var directory = new TempDirectory();
        using var document = new PdfReader().Open(Corpus.PathOf(Report));
        var empty = ToolRun.WriteFile(directory, [], "empty.pdf");

        document.Save(empty);

        new FileInfo(empty).Length.Should().BePositive();
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public void The_library_follows_no_link_for_ever_and_takes_no_other_system_file_for_a_descriptor()
    {
        using var directory = new TempDirectory();
        using var document = new PdfReader().Open(Corpus.PathOf(Report));
        var link = Path.Combine(directory.Path, "link.pdf");
        File.CreateSymbolicLink(link, "link.pdf");

        document.Invoking(refused => refused.Save(link)).Should().Throw<IOException>();
        new FileInfo(link).LinkTarget.Should().Be("link.pdf");

        if (OperatingSystem.IsLinux())
        {
            // Nothing can be made there: the system says so.
            document.Invoking(refused => refused.Save("/proc/self/out.pdf")).Should().Throw<Exception>().Which.Should().NotBeOfType<ArgumentException>();
        }
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public void The_library_replaces_a_file_that_may_only_be_read()
    {
        // Its length tells it, with no need to open it, which root alone could.
        using var directory = new TempDirectory();
        using var document = new PdfReader().Open(Corpus.PathOf(Report));
        var file = ToolRun.WriteFile(directory, [1], "read-only.pdf");

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead);
        }

        document.Save(file);

        new FileInfo(file).Length.Should().BeGreaterThan(1);
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public void The_library_replaces_a_link_to_a_file_no_longer_there()
    {
        using var directory = new TempDirectory();
        using var document = new PdfReader().Open(Corpus.PathOf(Report));
        var link = Path.Combine(directory.Path, "latest.pdf");
        File.CreateSymbolicLink(link, "purged.pdf");

        document.Save(link);

        new FileInfo(link).LinkTarget.Should().BeNull();
        new FileInfo(link).Length.Should().BePositive();
    }

    [Theory]
    [InlineData("plan.json")]
    [InlineData("packet.xmp")]
    public void A_merge_replaces_neither_its_plan_nor_the_packet_it_names(string output)
    {
        using var directory = new TempDirectory();
        var plan = ToolRun.WriteFile(directory, [.. """{"metadata":"packet.xmp"}"""u8], "plan.json");
        ToolRun.WriteFile(directory, [.. "<x/>"u8], "packet.xmp");
        var path = Path.Combine(directory.Path, output);
        var before = File.ReadAllBytes(path);

        var run = ToolRun.Of("merge", "--plan", plan, Corpus.PathOf(Report), "-o", path, "--overwrite");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain("is a file the plan is read from; name another file after -o.");
        File.ReadAllBytes(path).Should().Equal(before);
    }

    [Fact(Skip = Pipes, SkipUnless = nameof(HasPipes))]
    public async Task A_split_reads_its_options_before_it_waits_for_a_pipe_s_reader()
    {
        using var directory = new TempDirectory();

        var (code, error) = await Shell(directory, "mkfifo pipe; timeout 60 \"$@\" -o pipe", ["split", Corpus.PathOf(Report), "--by", "count=1", "--links", "bad"]);

        code.Should().Be((int)ToolExitCode.Usage, error);
    }

    private static string[] Line(string verb, TempDirectory directory)
    {
        var input = ToolRun.WriteFile(directory, File.ReadAllBytes(Corpus.PathOf(verb.StartsWith("attachments", StringComparison.Ordinal) || verb == "unpack"
            ? "documents/contract/qpdf-portfolio-fr-folders.pdf"
            : Report)), "in.pdf");

        return verb switch
        {
            "repair" => ["repair", input, "--mode", "rebuild"],
            "pages" => ["pages", input, "rotate", "1"],
            "merge" or "collate" => [verb, input, input],
            "normalize" => ["normalize", input, "--fit", "letter"],
            "impose" => ["impose", input, "--booklet"],
            "stamp" => ["stamp", input, "--text", "COPY"],
            "images" => ["images", ToolRun.WriteFile(directory, ImageFiles.Jpeg(100, 50, 3), "in.jpg")],
            "qrbill" => ["qrbill", ToolRun.WriteFile(directory, [.. ToolQrBillTests.Bill], "bill.json"), "--language", "de", "--append-to", input],
            "outline-import" => ["outline", input, "import", ToolRun.WriteFile(directory, [.. """{"version":1,"items":[]}"""u8], "in.json")],
            "outline-export" => ["outline", input, "export"],
            "attachments-add" => ["attachments", input, "add", ToolRun.WriteFile(directory, [1], "in.txt")],
            "attachments-remove" => ["attachments", input, "remove", "1"],
            _ => ["unpack", input],
        };
    }

    /// <summary>Runs <paramref name="script"/> in <paramref name="directory"/>, its arguments <c>adpdf</c> in a process of its own, then <paramref name="line"/>.</summary>
    private static async Task<(int Code, string Error)> Shell(TempDirectory directory, string script, string[] line)
    {
        var start = new ProcessStartInfo("bash", ["-c", script, "bash", "dotnet", Path.Combine(AppContext.BaseDirectory, "adpdf.dll"), .. line])
        {
            WorkingDirectory = directory.Path,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        _ = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        return (process.ExitCode, await error);
    }
}
