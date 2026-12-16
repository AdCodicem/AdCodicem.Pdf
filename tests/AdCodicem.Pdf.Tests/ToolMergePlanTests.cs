using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// <c>adpdf merge --plan</c> (M06, debt #963): a JSON file giving the parts and every option of the assembly, read as
/// <c>adpdf-merge-plan-1.json</c> describes it, and refused, naming the member at fault, where it does not follow it.
/// </summary>
public class ToolMergePlanTests
{
    private static readonly Lazy<JsonSchema> Schema = new(() => JsonSchema.FromText(File.ReadAllText(
        Path.Combine(Corpus.Root, "..", "..", "docs", "website", "static", "schemas", "adpdf-merge-plan-1.json"))));

    /// <summary>Two pages, 600 and 700 points wide.</summary>
    private static readonly string[] TwoPages =
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 700 800] >>",
    ];

    [Fact]
    public void A_plan_merges_its_parts_under_its_options_as_the_service_does()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);
        var plan = WritePlan(directory, """
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-plan-1.json",
              "parts": [
                { "file": "five.pdf", "pages": "2-3", "title": "Five", "outline": "nest", "labelPrefix": "F-", "fieldGroupName": "five" },
                { "file": "two.pdf", "title": "Two", "outline": "drop" }
              ],
              "signedParts": "refuse",
              "certifiedParts": "refuse",
              "fieldCollisions": "nest",
              "structure": "drop",
              "pageLabels": "perPart",
              "pageMode": "UseThumbs",
              "pageLayout": "TwoColumnLeft",
              "viewerPreferences": {
                "hideToolbar": true, "hideMenubar": false, "hideWindowUI": true, "fitWindow": true, "centerWindow": false,
                "displayDocTitle": true, "nonFullScreenPageMode": "UseOutlines", "direction": "R2L", "printScaling": "None",
                "duplex": "DuplexFlipLongEdge", "pickTrayByPdfSize": true, "printPageRange": [[1, 2], [4, 4]], "numCopies": 2,
                "enforce": ["PrintScaling"]
              }
            }
            """);

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan);

        var options = new PdfAssemblyOptions
        {
            SignedParts = PdfSignedPartPolicy.Refuse,
            CertifiedParts = PdfCertifiedPartPolicy.Refuse,
            FieldCollisions = PdfFieldCollisionPolicy.Nest,
            Structure = PdfStructurePolicy.Drop,
            PageLabels = PdfPageLabelPlan.PerPart,
            PageMode = PdfPageMode.UseThumbs,
            PageLayout = PdfPageLayout.TwoColumnLeft,
            ViewerPreferences = new PdfViewerPreferences
            {
                HideToolbar = true,
                HideMenubar = false,
                HideWindowUI = true,
                FitWindow = true,
                CenterWindow = false,
                DisplayDocTitle = true,
                NonFullScreenPageMode = PdfPageMode.UseOutlines,
                Direction = PdfReadingDirection.RightToLeft,
                PrintScaling = PdfPrintScaling.None,
                Duplex = PdfDuplex.DuplexFlipLongEdge,
                PickTrayByPdfSize = true,
                PrintPageRange = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)1), PdfPageRange.Of((PdfPageIndex)3)],
                NumCopies = 2,
                Enforce = [PdfName.Get("PrintScaling")],
            },
        };
        var assembler = new PdfAssembler(options);
        var parts = new[]
        {
            PdfAssemblyPart.FromFile(five, new PdfAssemblyPartOptions
            {
                Pages = [new PdfPageRange((PdfPageIndex)1, (PdfPageIndex)2)], Title = "Five", Outline = PdfOutlinePlacement.Nest, LabelPrefix = "F-", FieldGroupName = "five",
            }),
            PdfAssemblyPart.FromFile(two, new PdfAssemblyPartOptions { Title = "Two", Outline = PdfOutlinePlacement.Drop }),
        };
        var written = new MemoryStream();
        assembler.Write(assembler.Analyze(parts, cancellationToken: TestContext.Current.CancellationToken), written);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        File.ReadAllBytes(output).Should().Equal(written.ToArray(), "the plan gives the service the options it names");
        using var merged = new PdfReader().Open(output);
        merged.Pages.Select(page => (int)page.MediaBox.Width).Should().Equal(200, 300, 600, 700);
        merged.Pages.Labels.GetLabel((PdfPageIndex)0).Should().Be("F-1");
        merged.PageMode.Should().Be(PdfPageMode.UseThumbs);
        merged.ViewerPreferences.NumCopies.Should().Be(2);
        Evaluate(plan);
    }

    [Fact]
    public void A_plan_that_names_no_part_takes_them_from_the_command_line_with_their_pages()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);
        var plan = WritePlan(directory, """{ "pageLabels": [{ "startIndex": 0, "style": "lowerRoman" }, { "startIndex": 1, "style": "decimal", "prefix": "A-", "firstNumber": 5 }], "pageMode": null, "viewerPreferences": null }""");

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan, $"{five}:z", two);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var merged = new PdfReader().Open(output);
        merged.Pages.Select(page => (int)page.MediaBox.Width).Should().Equal(500, 600, 700);
        merged.Pages.Select((_, index) => merged.Pages.Labels.GetLabel((PdfPageIndex)index)).Should().Equal("i", "A-5", "A-6");
        merged.PageMode.Should().BeNull("null keeps the first part's, which has none");
        merged.ViewerPreferences.Should().Be(PdfViewerPreferences.None, "null keeps the first part's, which has none");
        Evaluate(plan);
    }

    [Fact]
    public void A_plan_finds_a_part_named_by_a_relative_path_from_its_own_folder_and_may_allow_a_voided_certification()
    {
        using var directory = new TempDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(directory.Path, "case")).FullName;
        File.Copy(Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf"), Path.Combine(folder, "certified.pdf"));
        var plan = Path.Combine(folder, "plan.json");
        File.WriteAllText(plan, """{ "parts": [{ "file": "certified.pdf" }], "allowInvalidatingSignatures": true }""");
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Contain("assembly.certification-voided");
        Evaluate(plan);
    }

    [Theory]
    [InlineData("{", "the plan is not JSON")]
    [InlineData("[]", "the plan is not an object.")]
    [InlineData("""{ "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-1.json" }""", "$schema names another schema")]
    [InlineData("""{ "structures": "drop" }""", "the plan has a member 'structures' that adpdf-merge-plan-1.json does not name.")]
    [InlineData("""{ "structure": "drop", "structure": "keep" }""", "the plan is not JSON")]
    [InlineData("""{ "a": [[[[[[[]]]]]]] }""", "the plan has a member 'a' that adpdf-merge-plan-1.json does not name.")]
    [InlineData("""{ "a": [[[[[[[[]]]]]]]] }""", "the plan is not JSON")]
    [InlineData("""{ "structure": "flat" }""", "structure is 'flat', none of nest, keep, drop.")]
    [InlineData("""{ "structure": 1 }""", "structure is not a string.")]
    [InlineData("""{ "parts": [] }""", "parts names no part")]
    [InlineData("""{ "parts": {} }""", "parts is not an array.")]
    [InlineData("""{ "parts": ["five.pdf"] }""", "parts[0] is not an object.")]
    [InlineData("""{ "parts": [{ "pages": "1" }] }""", "parts[0] names no file")]
    [InlineData("""{ "parts": [{ "file": "" }] }""", "parts[0].file is empty")]
    [InlineData("""{ "parts": [{ "file": "five.pdf", "page": "1" }] }""", "parts[0] has a member 'page'")]
    [InlineData("""{ "parts": [{ "file": "five.pdf", "pages": "1--2" }] }""", "parts[0].pages: Invalid pages '1--2'")]
    [InlineData("""{ "parts": [{ "file": "five.pdf", "fieldGroupName": "a.b" }] }""", "parts[0].fieldGroupName is a partial field name")]
    [InlineData("""{ "parts": [{ "file": "five.pdf", "outline": "nested" }] }""", "parts[0].outline is 'nested', none of keep, nest, drop.")]
    [InlineData("""{ "pageLabels": "roman" }""", "pageLabels is 'roman', none of keep, continuous, perPart.")]
    [InlineData("""{ "pageLabels": {} }""", "pageLabels is not one of keep, continuous, perPart, or an array of ranges.")]
    [InlineData("""{ "pageLabels": [{ "startIndex": 0 }] }""", "pageLabels[0] needs its startIndex and its style.")]
    [InlineData("""{ "pageLabels": [{ "startIndex": -1, "style": "decimal" }] }""", "pageLabels[0].startIndex is not a whole number from 0.")]
    [InlineData("""{ "pageLabels": [{ "startIndex": 0, "style": "decimal", "start": 1 }] }""", "pageLabels[0] has a member 'start'")]
    [InlineData("""{ "pageLabels": [{ "startIndex": 2, "style": "decimal" }, { "startIndex": 1, "style": "decimal" }] }""", "pageLabels: The range at page 1 does not start past the one before it")]
    [InlineData("""{ "pageMode": "" }""", "pageMode is '', which is no PDF name.")]
    [InlineData("""{ "viewerPreferences": { "fitWindow": "yes" } }""", "viewerPreferences.fitWindow is not true or false.")]
    [InlineData("""{ "viewerPreferences": { "numCopies": 0 } }""", "viewerPreferences.numCopies is not a whole number from 1.")]
    [InlineData("""{ "viewerPreferences": { "printPageRange": [[3, 1]] } }""", "viewerPreferences.printPageRange[0] ends before it starts.")]
    [InlineData("""{ "viewerPreferences": { "printPageRange": [[1]] } }""", "viewerPreferences.printPageRange[0] is not a [first, last] pair")]
    [InlineData("""{ "viewerPreferences": { "printPageRange": [] } }""", "viewerPreferences.printPageRange names no range")]
    [InlineData("""{ "viewerPreferences": { "enforce": [] } }""", "viewerPreferences.enforce: Enforce names each preference")]
    [InlineData("""{ "viewerPreferences": { "zoom": 2 } }""", "viewerPreferences has a member 'zoom'")]
    [InlineData("""{ "allowInvalidatingSignatures": 1 }""", "allowInvalidatingSignatures is not true or false.")]
    public void A_plan_that_does_not_follow_its_schema_is_refused_naming_the_member_at_fault_and_nothing_is_written(string text, string problem)
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        var plan = WritePlan(directory, text);

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan, five);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: {plan}: {problem}");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_plan_that_names_its_parts_takes_none_from_the_command_line()
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        var plan = WritePlan(directory, """{ "parts": [{ "file": "five.pdf" }] }""");

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan, five);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith("adpdf: The plan names its parts: give no IN beside it");
        ToolRun.Of("merge", "-o", output, "--plan", WritePlan(directory, "{}")).Error.Should().StartWith("adpdf: Missing argument: IN, one or more.");
    }

    [Fact]
    public void A_plan_that_cannot_be_read_ends_with_the_unreadable_code()
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        var large = Path.Combine(directory.Path, "large.json");
        File.WriteAllText(large, "{" + new string(' ', MergePlan.MaxLength - 1) + "}");

        var missing = ToolRun.Of("merge", "-o", output, "--plan", Path.Combine(directory.Path, "missing.json"), five);
        var tooLong = ToolRun.Of("merge", "-o", output, "--plan", large, five);

        missing.ExitCode.Should().Be(ToolExitCode.Unreadable);
        tooLong.ExitCode.Should().Be(ToolExitCode.Unreadable);
        tooLong.Error.Should().Contain("is 1048577 bytes long, past the 1048576 a plan may take");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_plan_as_long_as_a_plan_may_be_is_read()
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        var longest = Path.Combine(directory.Path, "longest.json");
        File.WriteAllText(longest, "{" + new string(' ', MergePlan.MaxLength - 2) + "}");

        var run = ToolRun.Of("merge", "-o", output, "--plan", longest, five);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        new FileInfo(longest).Length.Should().Be(MergePlan.MaxLength);
    }

    private static void Evaluate(string plan)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(plan));
        var results = Schema.Value.Evaluate(json.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        results.IsValid.Should().BeTrue("a plan the tool reads follows its schema");
    }

    private static string WritePlan(TempDirectory directory, string text)
    {
        var path = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(path, text);
        return path;
    }

    private static (string Five, string Two, string Output) Files(TempDirectory directory) =>
        (ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages),
         ToolPagesTests.Write(directory, "two.pdf", TwoPages),
         Path.Combine(directory.Path, "out.pdf"));
}
