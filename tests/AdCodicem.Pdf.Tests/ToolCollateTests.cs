using AdCodicem.Pdf.Cli;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>collate</c> in-process (M07, slice 13): its order, its text, its JSON and its exit codes.</summary>
public class ToolCollateTests
{
    [Theory]
    [InlineData(new[] { 100, 500, 200, 400, 300, 300 })]
    [InlineData(new[] { 100, 500, 200, 400, 300, 300 }, "--by", "pages=1")]
    [InlineData(new[] { 100, 200, 500, 400, 300, 300 }, "--by", "pages=2")]
    [InlineData(new[] { 100, 300, 200, 400, 300, 500 }, "--by", "duplex")]
    [InlineData(new[] { 100, 500, 200, 400, 300, 300 }, "--by=duplex=in-order")]
    public void Collate_takes_the_pages_in_the_order_asked(int[] widths, params string[] by)
    {
        using var directory = new TempDirectory();
        var (five, output) = Files(directory);

        var run = ToolRun.Of(["collate", "-o", output, $"{five}:1-3", $"{five}:5,4,3", .. by]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        ToolPagesTests.Widths(output).Should().Equal(widths);
        run.Output.Should().StartWith($"Collated 2 parts into {output}: 6 pages, {new FileInfo(output).Length} bytes.\n");
    }

    [Fact]
    public void One_part_alone_keeps_its_order_and_uneven_parts_are_reported()
    {
        using var directory = new TempDirectory();
        var (five, output) = Files(directory);

        var one = ToolRun.Of("collate", "-o", output, five);
        ToolPagesTests.Widths(output).Should().Equal(100, 200, 300, 400, 500);
        var uneven = ToolRun.Of("collate", "-o", output, "--overwrite", five, $"{five}:1");

        one.Output.Should().StartWith($"Collated 1 part into {output}: 5 pages, ").And.NotContain("assembly.page-counts-uneven");
        uneven.Output.Should().Contain("  assembly.page-counts-uneven: 1\n");
        ToolPagesTests.Widths(output).Should().Equal(100, 100, 200, 300, 400, 500);
    }

    [Theory]
    [InlineData("pages=2", "\"order\":{\"kind\":\"collate\",\"groupSize\":2}")]
    [InlineData("duplex", "\"order\":{\"kind\":\"duplex\",\"reverseBacks\":true}")]
    [InlineData("duplex=in-order", "\"order\":{\"kind\":\"duplex\",\"reverseBacks\":false}")]
    public void The_json_names_the_order_before_what_a_merge_gives(string by, string order)
    {
        using var directory = new TempDirectory();
        var (five, output) = Files(directory);

        var run = ToolRun.Of("collate", "-o", output, $"{five}:1", $"{five}:2", "--by", by, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = System.Text.Json.JsonDocument.Parse(run.Output);
        ToolRun.Compact(json.RootElement).Should().StartWith($"{{\"$schema\":\"{CollateCommand.SchemaUri}\",{order},\"parts\":[{{\"sourcePages\":5,\"pages\":1}},{{\"sourcePages\":5,\"pages\":1}}],\"pages\":2,\"bytesWritten\":{new FileInfo(output).Length},\"report\":[");
    }

    [Theory]
    [InlineData("Missing argument: IN, one or more.", "-o", "out.pdf")]
    [InlineData("Missing option: -o OUT.", "a.pdf")]
    [InlineData("Option '--by' is duplex, which takes two parts, the fronts then the backs, and 1 is given.", "-o", "out.pdf", "a.pdf", "--by", "duplex")]
    [InlineData("Option '--by' is duplex, which takes two parts, the fronts then the backs, and 3 are given.", "-o", "out.pdf", "a.pdf", "b.pdf", "c.pdf", "--by", "duplex=in-order")]
    [InlineData("Invalid order 'pages=0': pages=N, N from 1, duplex, or duplex=in-order.", "-o", "out.pdf", "a.pdf", "--by", "pages=0")]
    [InlineData("Invalid order 'pages=-1': pages=N, N from 1, duplex, or duplex=in-order.", "-o", "out.pdf", "a.pdf", "--by", "pages=-1")]
    [InlineData("Invalid order 'pages=99999999999': pages=N, N from 1, duplex, or duplex=in-order.", "-o", "out.pdf", "a.pdf", "--by", "pages=99999999999")]
    [InlineData("Invalid order 'group=2': pages=N, N from 1, duplex, or duplex=in-order.", "-o", "out.pdf", "a.pdf", "--by", "group=2")]
    public void A_command_line_collate_cannot_act_on_ends_with_the_usage_code(string message, params string[] arguments)
    {
        var run = ToolRun.Of(["collate", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}\n");
    }

    [Fact]
    public void A_certified_part_is_collated_only_as_the_caller_allows()
    {
        using var directory = new TempDirectory();
        var (five, output) = Files(directory);
        var certified = Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf");

        var refused = ToolRun.Of("collate", "-o", output, five, certified);
        File.Exists(output).Should().BeFalse();
        refused.Error.Should().NotContain("PdfCertifiedPartPolicy").And.EndWith("\nPass --allow-invalidating-signatures to write it anyway.\n");
        var allowed = ToolRun.Of("collate", "-o", output, five, certified, "--allow-invalidating-signatures");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        allowed.ExitCode.Should().Be(ToolExitCode.Success, allowed.Error);
    }

    [Fact]
    public void A_part_that_cannot_be_read_ends_with_the_unreadable_code()
    {
        using var directory = new TempDirectory();
        var (five, output) = Files(directory);

        var run = ToolRun.Of("collate", "-o", output, five, Path.Combine(directory.Path, "missing.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        File.Exists(output).Should().BeFalse();
    }

    private static (string Five, string Output) Files(TempDirectory directory) =>
        (ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages), Path.Combine(directory.Path, "out.pdf"));
}
