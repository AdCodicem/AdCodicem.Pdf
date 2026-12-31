using System.Diagnostics;
using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>layers</c> in-process (M11, slice 12): the layers listed with what is seen of each, those of one name removed, the text, the JSON and the exit codes.</summary>
public class ToolLayersTests
{
    /// <summary>Two layers of one name, one hidden, one only seen on the screen and one only on paper, each drawing one rectangle.</summary>
    private const string Properties = """
        << /OCGs [10 0 R 11 0 R 12 0 R 13 0 R] /D << /OFF [11 0 R] /Locked [10 0 R]
           /AS [<< /Event /View /Category [/View] /OCGs [12 0 R 13 0 R] >> << /Event /Print /Category [/Print] /OCGs [12 0 R 13 0 R] >>] >> >>
        """;

    [Fact]
    public void Each_layer_is_listed_with_what_is_seen_of_it()
    {
        using var directory = new TempDirectory();
        var input = Layered(directory);

        var text = ToolRun.Of("layers", input, "list");
        var json = ToolRun.Of("layers", input, "list", "--json");

        text.ExitCode.Should().Be(ToolExitCode.Success);
        text.Output.ReplaceLineEndings("\n").Should().Be($"""
            4 layers in {input}:
              Draft: shown and printed, locked
              Draft: hidden
              Screen: shown, not printed
              (no name): printed, not shown

            """.ReplaceLineEndings("\n"));
        using var listed = JsonDocument.Parse(json.Output);
        CorpusToolTests.Evaluate(CorpusToolTests.LayersSchema.Value, listed, "list");
        listed.RootElement.GetProperty("layers").EnumerateArray().Select(static layer => (
                layer.GetProperty("name").GetString(),
                layer.GetProperty("object").GetProperty("number").GetInt32(),
                layer.GetProperty("shown").GetBoolean(),
                layer.GetProperty("printed").GetBoolean(),
                layer.GetProperty("exported").GetBoolean(),
                layer.GetProperty("locked").GetBoolean()))
            .Should().Equal(("Draft", 10, true, true, true, true), ("Draft", 11, false, false, false, false), ("Screen", 12, true, false, true, false), (string.Empty, 13, false, true, true, false));
    }

    [Fact]
    public void Every_layer_of_the_name_is_removed_with_what_it_draws()
    {
        using var directory = new TempDirectory();
        var input = Layered(directory);
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("layers", input, "remove", "Draft", "-o", output, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.Evaluate(CorpusToolTests.LayersSchema.Value, json, "remove");
        var root = json.RootElement;
        (root.GetProperty("name").GetString(), root.GetProperty("removed").GetInt32(), root.GetProperty("hidden").GetInt32(), root.GetProperty("count").GetProperty("before").GetInt32(), root.GetProperty("count").GetProperty("after").GetInt32())
            .Should().Be(("Draft", 2, 0, 4, 2));
        using var document = new PdfReader().Open(output);
        document.Layers.Select(static layer => layer.Name).Should().Equal("Screen", string.Empty);
        ToolRun.Of("layers", input, "remove", "Screen", "-o", output, "--overwrite", "--incremental").Output
            .Should().StartWith($"Removed 1 layer named Screen from {output}: 3 layers left, incremental update, ");
    }

    [Fact]
    public void A_layer_that_stays_hidden_is_said_and_the_exit_code_says_it_too()
    {
        using var directory = new TempDirectory();
        var input = Layered(directory, "<< /Length 6 /Filter /FlateDecode >>\nstream\nabcdef\nendstream");
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("layers", input, "remove", "Screen", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Undecided);
        run.Output.Should().StartWith($"Removed no layer named Screen from {output}: 4 layers left, ")
            .And.Contain("  1 layer of that name stayed, hidden: a page that draws in it could not be read.")
            .And.Contain("optional-content.content-unreadable: 1");
        using var document = new PdfReader().Open(output);
        document.Layers.VisibilityFor(Layers.PdfLayerEvent.View).Shows(document.Layers.ElementAt(2)).Should().BeFalse();
    }

    [Fact]
    public void An_unknown_name_is_answered_with_those_of_the_document()
    {
        using var directory = new TempDirectory();
        var input = Layered(directory);
        var bare = ToolRun.WriteFile(directory, ToolStampTests.ThreePages(), "bare.pdf");
        var output = Path.Combine(directory.Path, "out.pdf");

        var unknown = ToolRun.Of("layers", input, "remove", "draft", "-o", output);
        var none = ToolRun.Of("layers", bare, "remove", "Draft", "-o", output);

        (unknown.ExitCode, none.ExitCode).Should().Be((ToolExitCode.Usage, ToolExitCode.Usage));
        unknown.Error.Should().Contain($"{input}: no layer is named 'draft'; the document has: Draft, Screen.");
        none.Error.Should().Contain($"{bare}: the document has no layer.");
        File.Exists(output).Should().BeFalse();
        ToolRun.Of("layers", bare, "list").Output.TrimEnd().Should().Be($"no layer in {bare}.");
    }

    [Fact]
    public void A_refusal_says_where_a_name_it_cannot_show_whole_is_whole()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Document("<< /OCGs [10 0 R] /D << >> >>").WithObject(10, "<< /Type /OCG /Name <FEFF0061000A> >>").BuildClassic(1));

        ToolRun.Of("layers", input, "remove", "a\\u000a", "-o", Path.Combine(directory.Path, "out.pdf")).Error.Should().Contain("; the document has: a\\u000a; list --json gives a name whole.");
    }

    [Fact]
    public void Names_too_long_in_all_are_not_given_as_json_unless_the_file_is_trusted()
    {
        using var directory = new TempDirectory();

        // Eight layers of one name, which is past the bound with a character more.
        string Of(int length) => ToolRun.WriteFile(
            directory,
            Enumerable.Range(10, 8).Aggregate(
                Document($"<< /OCGs [{string.Join(' ', Enumerable.Range(10, 8).Select(static group => $"{group} 0 R"))}] /D << >> >>"),
                static (builder, group) => builder.WithObject(group, "<< /Type /OCG /Name 9 0 R >>")).WithObject(9, $"({new string('a', length)})").BuildClassic(1),
            $"{length}.pdf");

        var held = ToolRun.Of("layers", Of(LayersCommand.MaxNames / 8), "list", "--json");
        var past = Of((LayersCommand.MaxNames / 8) + 1);
        var refused = ToolRun.Of("layers", past, "list", "--json");

        held.ExitCode.Should().Be(ToolExitCode.Success);
        (refused.ExitCode, refused.Output).Should().Be((ToolExitCode.Unreadable, string.Empty));
        refused.Error.Should().Contain("the names of its layers have more than 16777216 characters in all. Run with --no-limits");
        ToolRun.Of("layers", past, "list", "--json", "--no-limits").ExitCode.Should().Be(ToolExitCode.Success);
        ToolRun.Of("layers", past, "list").ExitCode.Should().Be(ToolExitCode.Success);

        // The eight share a name, which is said once, cut, and without a hint to what refuses to give it whole.
        var unknown = ToolRun.Of("layers", past, "remove", "b", "-o", Path.Combine(directory.Path, "out.pdf"));
        unknown.ExitCode.Should().Be(ToolExitCode.Usage);
        unknown.Error.Should().MatchRegex(@"no layer is named 'b'; the document has: a{70,80}…?\.\r?\n");
        ToolRun.Of("layers", Of(LayersCommand.MaxNames / 8), "remove", "b", "-o", Path.Combine(directory.Path, "out.pdf")).Error.Should().Contain("; list --json gives a name whole.");
    }

    [Fact]
    public void Json_is_written_as_the_layers_are_described()
    {
        using var directory = new TempDirectory();
        var groups = Enumerable.Range(10, 1_000).ToArray();
        var input = ToolRun.WriteFile(
            directory,
            groups.Aggregate(
                Document($"<< /OCGs [{string.Join(' ', groups.Select(static group => $"{group} 0 R"))}] /D << >> >>"),
                static (builder, group) => builder.WithObject(group, "<< /Type /OCG /Name 9 0 R >>")).WithObject(9, $"({new string('a', 300)})").BuildClassic(1),
            "layers.pdf");
        using var output = new LargestWrite();

        using (var console = new ToolConsole(output, System.IO.Stream.Null))
        {
            ToolApplication.CreateDefault().Run(["layers", input, "list", "--json"], console, TestContext.Current.CancellationToken).Should().Be(ToolExitCode.Success);
        }

        output.Length.Should().BeGreaterThan(300_000);
        output.Largest.Should().BeLessThan(80_000);
    }

    [Fact]
    public void Layers_that_share_a_name_are_removed_in_one_reading_of_the_document()
    {
        using var directory = new TempDirectory();
        const int Same = 5_000;
        const int All = 20_000;
        var groups = Enumerable.Range(10, All).ToArray();
        var input = ToolRun.WriteFile(
            directory,
            groups.Aggregate(
                Document($"<< /OCGs [{string.Join(' ', groups.Select(static group => $"{group} 0 R"))}] /D << >> >>"),
                static (builder, group) => builder.WithObject(group, $"<< /Type /OCG /Name ({(group < 10 + Same ? "a" : "b")}) >>")).BuildClassic(1),
            "layers.pdf");
        var output = Path.Combine(directory.Path, "out.pdf");
        var clock = Stopwatch.StartNew();

        var run = ToolRun.Of("layers", input, "remove", "a", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "a reading of the document for each layer takes many minutes");
        using var document = new PdfReader().Open(output);
        document.Layers.Count.Should().Be(All - Same);
        document.Layers.Should().OnlyContain(static layer => layer.Name == "b");
    }

    [Fact]
    public void The_help_names_what_the_verb_does()
    {
        ToolRun.Of("--help").Output.Should().Contain("  layers ").And.Contain("List the layers of a document, or remove one with all it holds.");
        ToolRun.Of("layers", "--help").Output.Should().StartWith("Usage: adpdf layers FILE list | remove NAME -o OUT [options]\n");
    }

    [Fact]
    public void A_refusal_lists_twenty_names_at_most()
    {
        using var directory = new TempDirectory();
        var groups = Enumerable.Range(10, 21).ToList();
        var builder = Document($"<< /OCGs [{string.Join(' ', groups.Select(static group => $"{group} 0 R"))}] /D << >> >>");

        foreach (var group in groups)
        {
            builder.WithObject(group, $"<< /Type /OCG /Name (L{group}) >>");
        }

        var input = ToolRun.WriteFile(directory, builder.BuildClassic(1));

        ToolRun.Of("layers", input, "remove", "L", "-o", Path.Combine(directory.Path, "out.pdf")).Error.Should().Contain("L28, L29, ….").And.NotContain("L30");
    }

    [Theory]
    [InlineData("Missing arguments: FILE, then the action.")]
    [InlineData("Missing argument: the action, list or remove.", "a.pdf")]
    [InlineData("Unknown action 'show': list or remove.", "a.pdf", "show")]
    [InlineData("Unexpected argument 'b': list takes none.", "a.pdf", "list", "b")]
    [InlineData("Unexpected argument 'c': one layer is removed at a time, and a name with a space is quoted.", "a.pdf", "remove", "b", "c")]
    [InlineData("Missing argument: the name of the layer to remove, as list shows it.", "a.pdf", "remove")]
    [InlineData("Option '--output' goes with remove only.", "a.pdf", "list", "-o", "b.pdf")]
    [InlineData("Missing option: -o OUT.", "a.pdf", "remove", "b")]
    public void A_wrong_command_line_is_refused(string because, params string[] arguments)
    {
        var run = ToolRun.Of(["layers", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain(because);
    }

    [Fact]
    public void A_document_whose_layers_cannot_be_edited_is_left_to_a_repair()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(10, "<< /Type /OCG /Name (Draft) >>")
            .BuildClassic(2, trailerEntries: "/Root << /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [10 0 R] /D << >> >> >>"));

        var run = ToolRun.Of("layers", input, "remove", "Draft", "-o", Path.Combine(directory.Path, "out.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Contain("repair the document first");
    }

    private static string Stream(string data) => $"<< /Length {data.Length} >>\nstream\n{data}\nendstream";

    private static TestPdfBuilder Document(string properties) => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties {properties} >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 6 0 R /Resources << /Properties << /A 10 0 R /B 11 0 R /C 12 0 R /D 13 0 R >> >> >>");

    private static string Layered(TempDirectory directory, string? content = null) => ToolRun.WriteFile(directory, Document(Properties)
        .WithObject(6, content ?? Stream("/OC /A BDC 0 0 1 1 re f EMC /OC /B BDC 0 0 2 2 re f EMC /OC /C BDC 0 0 3 3 re f EMC /OC /D BDC 0 0 4 4 re f EMC"))
        .WithObject(10, "<< /Type /OCG /Name (Draft) >>")
        .WithObject(11, "<< /Type /OCG /Name (Draft) >>")
        .WithObject(12, "<< /Type /OCG /Name (Screen) /Usage << /View << /ViewState /ON >> /Print << /PrintState /OFF >> >> >>")
        .WithObject(13, "<< /Type /OCG /Usage << /View << /ViewState /OFF >> /Print << /PrintState /ON >> >> >>")
        .BuildClassic(1));

    /// <summary>Keeps how long the longest write was.</summary>
    private sealed class LargestWrite : MemoryStream
    {
        public int Largest { get; private set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Largest = Math.Max(Largest, count);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer) => Write(buffer.ToArray(), 0, buffer.Length);
    }
}
