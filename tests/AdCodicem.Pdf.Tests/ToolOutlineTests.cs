using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The verb <c>outline</c> in-process (M07, slice 13): the bookmarks written out and put back, the bounds of the JSON it reads,
/// its text, its JSON and its exit codes.
/// </summary>
public class ToolOutlineTests
{
    [Theory]
    [InlineData("real/p.pdf", "alias/p.pdf")]
    [InlineData("real/link.pdf", "real/p.pdf")]
    [InlineData("alias/link.pdf", "nested/p.pdf")]
    public void An_export_never_replaces_the_document_it_reads_through_a_link(string input, string output)
    {
        using var directory = new TempDirectory();
        var real = Directory.CreateDirectory(Path.Combine(directory.Path, "real")).FullName;
        var document = Path.Combine(real, "p.pdf");
        File.Copy(Corpus.PathOf("documents/report/libreoffice-report-fr.pdf"), document);
        var before = File.ReadAllBytes(document);

        try
        {
            Directory.CreateSymbolicLink(Path.Combine(directory.Path, "alias"), "real");
            Directory.CreateSymbolicLink(Path.Combine(directory.Path, "nested"), Path.Combine(directory.Path, "alias"));
            File.CreateSymbolicLink(Path.Combine(real, "link.pdf"), "p.pdf");
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows lets only some users make a link.");
        }

        var run = ToolRun.Of("outline", Path.Combine(directory.Path, input), "export", "-o", Path.Combine(directory.Path, output));

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        File.ReadAllBytes(document).Should().Equal(before);
    }

    [Fact]
    public void A_chain_of_as_many_links_as_linux_follows_is_followed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a link.");
        using var directory = new TempDirectory();
        var file = Path.Combine(directory.Path, "p.pdf");
        var last = "p.pdf";

        for (var link = 0; link < 40; link++)
        {
            File.CreateSymbolicLink(Path.Combine(directory.Path, $"l{link}"), last);
            last = $"l{link}";
        }

        OutputFile.SameFile(Path.Combine(directory.Path, last), file).Should().BeTrue();
    }

    [Fact]
    public void Links_that_turn_in_a_circle_end_the_comparison()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a link.");
        using var directory = new TempDirectory();
        var (one, two) = (Path.Combine(directory.Path, "one"), Path.Combine(directory.Path, "two"));
        File.CreateSymbolicLink(one, "two");
        File.CreateSymbolicLink(two, "one");

        OutputFile.SameFile(one, Path.Combine(directory.Path, "other")).Should().BeFalse();
    }

    private const string TwoLevels =
        """{"version":1,"items":[{"title":"One","page":1,"children":[{"title":"Two","page":2}]},{"title":"Three","page":5}]}""";

    [Fact]
    public void Export_without_an_output_writes_the_outline_alone_on_the_standard_output()
    {
        using var directory = new TempDirectory();
        var (input, _, output) = Files(directory, TwoLevels);

        var text = ToolRun.Of("outline", output, "export");
        var json = ToolRun.Of("outline", output, "export", "--json");

        using var document = new PdfReader().Open(output);
        text.ExitCode.Should().Be(ToolExitCode.Success, text.Error);
        text.Output.Should().Be(document.Outline.ToJson(document.Pages.Labels) + "\n");
        text.Error.Should().BeEmpty();
        json.Should().Be(text, "the outline is JSON already");
        input.Should().NotBe(output);
    }

    [Fact]
    public void Export_to_a_file_says_how_many_bookmarks_it_wrote()
    {
        using var directory = new TempDirectory();
        var (_, _, input) = Files(directory, TwoLevels);
        var exported = Path.Combine(directory.Path, "exported.json");

        var text = ToolRun.Of("outline", input, "export", "-o", exported);
        var json = ToolRun.Of("outline", input, "export", "-o", exported, "--overwrite", "--json");

        var length = new FileInfo(exported).Length;
        text.Output.Should().Be($"Exported 3 bookmarks, 2 levels deep, into {exported}: {length} bytes.\n");
        json.Output.Should().Be(
            $$"""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-outline-1.json",
              "action": "export",
              "items": 3,
              "depth": 2,
              "bytesWritten": {{length}},
              "diagnostics": []
            }

            """.ReplaceLineEndings("\n"));
        File.ReadAllText(exported).Should().Be(ToolRun.Of("outline", input, "export").Output);
    }

    [Fact]
    public void What_the_reader_met_goes_beside_an_outline_on_the_standard_output()
    {
        using var directory = new TempDirectory();
        var (_, _, input) = Files(directory, TwoLevels);
        var bytes = File.ReadAllBytes(input);
        bytes[Encoding.Latin1.GetString(bytes).LastIndexOf("startxref", StringComparison.Ordinal) + 1] = (byte)'x';
        var broken = ToolRun.WriteFile(directory, bytes, "broken.pdf");
        var exported = Path.Combine(directory.Path, "exported.json");

        var piped = ToolRun.Of("outline", broken, "export");
        var written = ToolRun.Of("outline", broken, "export", "-o", exported);
        var json = ToolRun.Of("outline", broken, "export", "-o", exported, "--overwrite", "--json");

        using var outline = JsonDocument.Parse(piped.Output);
        outline.RootElement.GetProperty("items").GetArrayLength().Should().Be(2);
        piped.Error.Should().NotBeEmpty();
        written.Output.Should().EndWith(piped.Error).And.StartWith("Exported 3 bookmarks");
        using var document = JsonDocument.Parse(json.Output);
        document.RootElement.GetProperty("diagnostics").GetArrayLength().Should().BePositive();
    }

    [Fact]
    public void Import_replaces_the_bookmarks_and_may_write_over_its_input()
    {
        using var directory = new TempDirectory();
        var (_, _, input) = Files(directory, TwoLevels);
        var other = Json(directory, """{"version":1,"items":[{"title":"Alone","page":3}]}""");

        var run = ToolRun.Of("outline", input, "import", other, "-o", input);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().StartWith($"Imported 1 bookmark into {input}: full rewrite, {new FileInfo(input).Length} bytes.\n");
        using var document = new PdfReader().Open(input);
        document.Outline.Items.Select(item => item.Title).Should().Equal("Alone");
    }

    [Fact]
    public void An_outline_without_items_removes_the_bookmarks_and_a_document_without_any_exports_one()
    {
        using var directory = new TempDirectory();
        var (_, _, input) = Files(directory, TwoLevels);
        var empty = Json(directory, """{"version":1,"items":[]}""");
        var output = Path.Combine(directory.Path, "bare.pdf");

        var import = ToolRun.Of("outline", input, "import", empty, "-o", output);
        var export = ToolRun.Of("outline", output, "export", "-o", empty, "--overwrite");

        import.Output.Should().StartWith($"Imported no bookmark into {output}: ");
        export.Output.Should().StartWith($"Exported no bookmark into {empty}: ");
        using var document = new PdfReader().Open(output);
        document.Outline.Count.Should().Be(0);
    }

    [Fact]
    public void Import_reports_what_the_json_held_that_the_bookmarks_do_not()
    {
        using var directory = new TempDirectory();
        var (input, _, output) = Files(directory, TwoLevels);
        var json = Json(directory, """{"version":1,"items":[{"title":"Script","action":"JavaScript"},{"title":"Two","action":"Launch"}]}""");

        var text = ToolRun.Of("outline", input, "import", json, "-o", output, "--overwrite");
        var machine = ToolRun.Of("outline", input, "import", json, "-o", output, "--overwrite", "--incremental", "--json");

        text.Output.Should().StartWith($"Imported 2 bookmarks, 1 level deep, into {output}: ").And.Contain("  outline.action-dropped: 2\n");
        using var document = JsonDocument.Parse(machine.Output);
        var root = document.RootElement;
        root.EnumerateObject().Select(member => member.Name)
            .Should().Equal("$schema", "action", "items", "depth", "mode", "version", "bytesWritten", "report", "diagnostics");
        root.GetProperty("action").GetString().Should().Be("import");
        root.GetProperty("mode").GetString().Should().Be("incremental");
        root.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length);
        root.GetProperty("report").EnumerateArray().Select(entry => entry.GetProperty("code").GetString())
            .Should().Equal("outline.action-dropped", "outline.action-dropped");
        File.ReadAllBytes(output).AsSpan(0, (int)new FileInfo(input).Length).SequenceEqual(File.ReadAllBytes(input)).Should().BeTrue();
    }

    [Fact]
    public void An_import_that_voids_a_signature_is_refused_unless_it_is_an_update_or_allowed()
    {
        using var directory = new TempDirectory();
        var signed = Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf");
        var json = Json(directory, """{"version":1,"items":[{"title":"One","page":1}]}""");
        var output = Path.Combine(directory.Path, "signed.pdf");

        var refused = ToolRun.Of("outline", signed, "import", json, "-o", output);
        File.Exists(output).Should().BeFalse();
        var update = ToolRun.Of("outline", signed, "import", json, "-o", output, "--incremental");
        var allowed = ToolRun.Of("outline", signed, "import", json, "-o", output, "--overwrite", "--allow-invalidating-signatures");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        update.Output.Should().Contain(": incremental update, ");
        allowed.Output.Should().Contain(": full rewrite, ");
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("")]
    [InlineData("""{"version":1,"items":[{"page":1}]}""")]
    [InlineData("""{"version":1,"items":[{"title":"Far","page":6}]}""")]
    public void Json_that_is_no_outline_of_the_document_ends_with_the_usage_code_naming_its_file(string content)
    {
        using var directory = new TempDirectory();
        var (input, _, _) = Files(directory, TwoLevels);
        var json = Json(directory, content);
        var output = Path.Combine(directory.Path, "none.pdf");

        var run = ToolRun.Of("outline", input, "import", json, "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {json}: ").And.NotContain("(Parameter");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void The_jsons_bounds_hold_unless_the_option_lifts_them()
    {
        using var directory = new TempDirectory();
        var (input, _, _) = Files(directory, TwoLevels);
        var output = Path.Combine(directory.Path, "bounded.pdf");
        var most = PdfOutlineJsonOptions.Default;
        var deep = Json(directory, Nested(most.MaxDepth + 1), "deep.json");
        var titled = Json(directory, $$"""{"version":1,"items":[{"title":"{{new string('t', most.MaxTitleLength + 1)}}"}]}""", "titled.json");

        foreach (var json in (string[])[deep, titled])
        {
            var refused = ToolRun.Of("outline", input, "import", json, "-o", output);
            refused.ExitCode.Should().Be(ToolExitCode.Usage, json);
            refused.Error.Should().NotContain(nameof(PdfOutlineJsonOptions)).And.Contain(". Run with --no-limits to read past it, for a file you trust.\n");
            File.Exists(output).Should().BeFalse();
        }

        ToolRun.Of("outline", input, "import", Json(directory, Nested(most.MaxDepth)), "-o", output).ExitCode.Should().Be(ToolExitCode.Success);
        ToolRun.Of("outline", input, "import", deep, "-o", output, "--overwrite", "--no-limits").Output
            .Should().StartWith($"Imported {most.MaxDepth + 1} bookmarks, {most.MaxDepth + 1} levels deep, into ");
        ToolRun.Of("outline", input, "import", titled, "-o", output, "--overwrite", "--no-limits").ExitCode.Should().Be(ToolExitCode.Success);
    }

    [Fact]
    public void The_option_leaves_no_bound_on_the_json()
    {
        var unbounded = OutlineCommand.Unbounded;

        (unbounded.MaxDepth, unbounded.MaxItems, unbounded.MaxTitleLength).Should().Be((int.MaxValue, int.MaxValue, int.MaxValue));
        MergePlan.Grown(4096, 5000).Should().Be(5001);
        MergePlan.Grown(4096, 9000).Should().Be(8192);
        MergePlan.Grown(1 << 30, Array.MaxLength - 1).Should().Be(Array.MaxLength, "twice a gibibyte is past what an int counts");
    }

    [Fact]
    public void Json_longer_than_the_bound_is_not_read_unless_the_option_lifts_it()
    {
        using var directory = new TempDirectory();
        var (input, _, _) = Files(directory, TwoLevels);
        var output = Path.Combine(directory.Path, "long.pdf");
        var json = Json(directory, TwoLevels);

        // Spaces after the outline are part of the JSON: the file is as long as wanted, and as cheap to read.
        Pad(json, OutlineCommand.MaxLength + 1);
        var refused = ToolRun.Of("outline", input, "import", json, "-o", output);
        var lifted = ToolRun.Of("outline", input, "import", json, "-o", output, "--no-limits");
        Pad(json, OutlineCommand.MaxLength);
        var within = ToolRun.Of("outline", input, "import", json, "-o", output, "--overwrite");

        refused.ExitCode.Should().Be(ToolExitCode.Unreadable);
        refused.Error.Should().StartWith($"adpdf: {json}: ").And.EndWith(" it may take. Run with --no-limits to read past it, for a file you trust.\n");
        lifted.ExitCode.Should().Be(ToolExitCode.Success, lifted.Error);
        within.ExitCode.Should().Be(ToolExitCode.Success, within.Error);

        static void Pad(string path, int length)
        {
            var bytes = new byte[length];
            bytes.AsSpan().Fill((byte)' ');
            Encoding.UTF8.GetBytes(TwoLevels, bytes);
            File.WriteAllBytes(path, bytes);
        }
    }

    [Fact]
    public void An_outline_nested_past_what_is_indented_is_written_on_one_line_as_the_library_writes_it()
    {
        using var directory = new TempDirectory();
        var (input, _, _) = Files(directory, TwoLevels);
        var output = Path.Combine(directory.Path, "deep.pdf");

        foreach (var depth in (int[])[16, 17, 900])
        {
            ToolRun.Of("outline", input, "import", Json(directory, Nested(depth)), "-o", output, "--overwrite").ExitCode.Should().Be(ToolExitCode.Success);
            using var document = new PdfReader().Open(output);
            var run = ToolRun.Of("outline", output, "export");
            run.Output.Should().Be(document.Outline.ToJson(document.Pages.Labels) + "\n");
            run.Output.Count(character => character == '\n').Should().Be(depth > 16 ? 1 : run.Output.Split('\n').Length - 1);
        }
    }

    [Fact]
    public void An_output_that_is_what_the_verb_reads_is_refused()
    {
        using var directory = new TempDirectory();
        var (input, json, _) = Files(directory, TwoLevels);
        var before = (File.ReadAllBytes(input), File.ReadAllBytes(json));

        var export = ToolRun.Of("outline", input, "export", "-o", input);
        var import = ToolRun.Of("outline", input, "import", json, "-o", json);

        export.ExitCode.Should().Be(ToolExitCode.Usage);
        export.Error.Should().StartWith($"adpdf: {input}: is the document itself");
        import.ExitCode.Should().Be(ToolExitCode.Usage);
        import.Error.Should().StartWith($"adpdf: {json}: is the JSON to import");
        File.ReadAllBytes(input).Should().Equal(before.Item1);
        File.ReadAllBytes(json).Should().Equal(before.Item2);
    }

    [Fact]
    public void A_file_that_cannot_be_read_or_written_ends_with_its_code()
    {
        using var directory = new TempDirectory();
        var (input, json, _) = Files(directory, TwoLevels);
        var missing = Path.Combine(directory.Path, "missing");
        var output = Path.Combine(directory.Path, "written.pdf");

        ToolRun.Of("outline", missing, "export").ExitCode.Should().Be(ToolExitCode.Unreadable);
        ToolRun.Of("outline", input, "import", missing, "-o", output).ExitCode.Should().Be(ToolExitCode.Unreadable);
        ToolRun.Of("outline", input, "export", "-o", Path.Combine(missing, "outline.json")).ExitCode.Should().Be(ToolExitCode.OutputFailed);
        ToolRun.Of("outline", input, "import", json, "-o", Path.Combine(missing, "out.pdf")).ExitCode.Should().Be(ToolExitCode.OutputFailed);
    }

    [Fact]
    public void A_document_with_no_catalog_is_given_no_outline()
    {
        using var directory = new TempDirectory();
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Pages /Count 1 /Kids [2 0 R] >>")
            .WithObject(2, "<< /Type /Page /Parent 1 0 R /MediaBox [0 0 100 100] >>");
        var input = ToolRun.WriteFile(directory, builder.BuildClassic(rootNumber: 9), "in.pdf");
        var json = Json(directory, """{"version":1,"items":[]}""");
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("outline", input, "import", json, "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {input}: The document has no catalog, which holds its outline: it cannot be given one.");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_document_whose_outline_cannot_be_put_ends_with_the_unreadable_code_and_the_remedy()
    {
        // The input names the last object number there is: an update has none left for the outline's own objects.
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, HighNumberFile.Of(2147483647, 2147483647L), "high.pdf");
        var json = Json(directory, """{"version":1,"items":[{"title":"One"}]}""");

        var run = ToolRun.Of("outline", input, "import", json, "-o", Path.Combine(directory.Path, "out.pdf"), "--incremental");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {input}: ").And.EndWith("Run adpdf repair first, with --mode rebuild where the default repair is not enough.\n");
    }

    [Theory]
    [InlineData("Missing arguments: FILE, then the action.")]
    [InlineData("Missing argument: the action, export or import.", "a.pdf")]
    [InlineData("Unknown action 'list': export or import.", "a.pdf", "list")]
    [InlineData("Unknown action 'a.pdf': export or import.", "export", "a.pdf")]
    [InlineData("Missing argument: the JSON file to import.", "a.pdf", "import", "-o", "out.pdf")]
    [InlineData("Missing option: -o OUT.", "a.pdf", "import", "o.json")]
    [InlineData("Unexpected argument 'o.json'.", "a.pdf", "export", "o.json")]
    [InlineData("Unexpected argument 'b.json'.", "a.pdf", "import", "a.json", "b.json", "-o", "out.pdf")]
    [InlineData("Option '--incremental' goes with import only.", "a.pdf", "export", "--incremental")]
    [InlineData("Option '--allow-invalidating-signatures' goes with import only.", "a.pdf", "export", "--allow-invalidating-signatures")]
    public void A_command_line_outline_cannot_act_on_ends_with_the_usage_code(string message, params string[] arguments)
    {
        var run = ToolRun.Of(["outline", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}\n");
    }

    /// <summary>Five pages without bookmarks, <paramref name="outline"/> in a file, and the document it was imported into.</summary>
    private static (string Input, string Json, string Output) Files(TempDirectory directory, string outline)
    {
        var input = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var json = Json(directory, outline, "two-levels.json");
        var output = Path.Combine(directory.Path, "outlined.pdf");
        ToolRun.Of("outline", input, "import", json, "-o", output).ExitCode.Should().Be(ToolExitCode.Success);
        return (input, json, output);
    }

    private static string Json(TempDirectory directory, string content, string name = "outline.json") =>
        ToolRun.WriteFile(directory, Encoding.UTF8.GetBytes(content), name);

    private static string Nested(int depth)
    {
        var json = new StringBuilder("""{"version":1,"items":[""");

        for (var level = 1; level < depth; level++)
        {
            json.Append("""{"title":"t","children":[""");
        }

        json.Append("""{"title":"t"}""");
        return json.Insert(json.Length, "]}", depth).ToString();
    }
}
