using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// <c>adpdf merge --plan</c> (M06, debt #963): a JSON file giving the parts and the assembly's policies, read as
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
              },
              "openAction": { "pageIndex": 3, "fit": "XYZ", "left": 10, "top": 700.5, "zoom": 1.25 },
              "basePart": 1,
              "deduplicate": false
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
            OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)3) { Fit = PdfDestinationFit.XYZ, Left = 10, Top = 700.5, Zoom = (PdfMagnification)1.25 }),
            BasePart = 1,
            Deduplicate = false,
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
        merged.OpenAction!.Destination.Should().Be(options.OpenAction.Destination);
        Evaluate(plan);
    }

    [Fact]
    public void A_plan_gives_the_document_its_information_and_its_metadata_as_the_service_does()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);
        var packet = Encoding.UTF8.GetBytes("""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/"><xmpMM:DocumentID>uuid:case</xmpMM:DocumentID></rdf:Description>
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """);
        Directory.CreateDirectory(Path.Combine(directory.Path, "meta"));
        File.WriteAllBytes(Path.Combine(directory.Path, "meta", "packet.xmp"), packet);
        var plan = WritePlan(directory, """
            {
              "parts": [{ "file": "five.pdf" }, { "file": "two.pdf" }],
              "information": {
                "title": "Dossier", "author": "Cabinet; Associés", "subject": "Litige", "keywords": "a, b", "creator": "Word", "producer": "adpdf",
                "creationDate": "2026-12-18t10:30:15.25+01:00", "modificationDate": "2026-12-19T08:00:00z"
              },
              "metadata": "meta/packet.xmp"
            }
            """);

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan);

        var options = new PdfAssemblyOptions
        {
            Information = new PdfDocumentInformation
            {
                Title = "Dossier",
                Author = "Cabinet; Associés",
                Subject = "Litige",
                Keywords = "a, b",
                Creator = "Word",
                Producer = "adpdf",
                CreationDate = new DateTimeOffset(2026, 12, 18, 10, 30, 15, 250, TimeSpan.FromHours(1)),
                ModificationDate = new DateTimeOffset(2026, 12, 19, 8, 0, 0, TimeSpan.Zero),
            },
            Metadata = packet,
        };
        var assembler = new PdfAssembler(options);
        var written = new MemoryStream();
        assembler.Write(assembler.Analyze([PdfAssemblyPart.FromFile(five), PdfAssemblyPart.FromFile(two)], cancellationToken: TestContext.Current.CancellationToken), written);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        File.ReadAllBytes(output).Should().Equal(written.ToArray(), "the plan gives the service the options it names");
        using var merged = new PdfReader().Open(output);
        merged.Info!.GetText(PdfName.Get("ModDate")).Should().Be("D:20261219080000Z");
        merged.Info!.GetText(PdfName.Get("CreationDate")).Should().Be("D:20261218103015+01'00");
        Encoding.UTF8.GetString(merged.Catalog!.GetStream(PdfName.Metadata)!.Data.GetBytes().Span).Should().Contain("uuid:case").And.Contain("Dossier");
        Evaluate(plan);
    }

    [Fact]
    public void A_plan_whose_packet_cannot_be_read_or_edited_ends_as_unreadable_input_naming_the_file()
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        File.WriteAllText(Path.Combine(directory.Path, "broken.xmp"), "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"/>");
        File.WriteAllText(Path.Combine(directory.Path, "empty.xmp"), string.Empty);

        using (var large = File.Create(Path.Combine(directory.Path, "large.xmp")))
        {
            large.SetLength(MergePlan.MaxMetadataLength + 1L);
        }

        var missing = ToolRun.Of("merge", "-o", output, "--plan", WritePlan(directory, """{ "metadata": "missing.xmp" }"""), five);
        var tooLong = ToolRun.Of("merge", "-o", output, "--plan", WritePlan(directory, """{ "metadata": "large.xmp" }"""), five);
        var broken = ToolRun.Of("merge", "-o", output, "--plan", WritePlan(directory, """{ "metadata": "broken.xmp" }"""), five);
        var empty = ToolRun.Of("merge", "-o", output, "--plan", WritePlan(directory, """{ "metadata": "empty.xmp" }"""), five);
        var unnamed = ToolRun.Of("merge", "-o", output, "--plan", WritePlan(directory, """{ "metadata": "packet\u0000.xmp" }"""), five);

        missing.ExitCode.Should().Be(ToolExitCode.Unreadable);
        missing.Error.Should().Contain("plan.json: metadata: ").And.Contain("missing.xmp");
        tooLong.ExitCode.Should().Be(ToolExitCode.Unreadable);
        tooLong.Error.Should().Contain("large.xmp: the packet is 16777217 bytes long, past the 16777216 it may take.");
        broken.ExitCode.Should().Be(ToolExitCode.Unreadable);
        broken.Error.Should().StartWith($"adpdf: {Path.Combine(directory.Path, "broken.xmp")}: PdfAssemblyOptions.Metadata is no XMP packet the library can edit")
            .And.NotContain("(Parameter", "the message is the tool's line, not the runtime's");
        empty.ExitCode.Should().Be(ToolExitCode.Unreadable, "an empty packet is no packet, which the plan names all the same");
        empty.Error.Should().Contain($"plan.json: metadata: {Path.Combine(directory.Path, "empty.xmp")} is empty, which is no XMP packet.");
        unnamed.ExitCode.Should().Be(ToolExitCode.Unreadable, "a path the file system refuses names no file the tool can read");
        unnamed.Error.Should().Contain("plan.json: metadata: ");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_plan_that_names_no_part_takes_them_from_the_command_line_with_their_pages()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);
        var plan = WritePlan(directory, """{ "pageLabels": [{ "startIndex": 0, "style": "lowerRoman" }, { "startIndex": 1, "style": "decimal", "prefix": "A-", "firstNumber": 5 }], "pageMode": null, "pageLayout": null, "viewerPreferences": null, "openAction": null, "information": null, "metadata": null }""");

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan, $"{five}:z", two);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var merged = new PdfReader().Open(output);
        merged.Pages.Select(page => (int)page.MediaBox.Width).Should().Equal(500, 600, 700);
        merged.Pages.Select((_, index) => merged.Pages.Labels.GetLabel((PdfPageIndex)index)).Should().Equal("i", "A-5", "A-6");
        merged.PageMode.Should().BeNull("null keeps the first part's, which has none");
        merged.PageLayout.Should().BeNull("null keeps the first part's, which has none");
        merged.ViewerPreferences.Should().Be(PdfViewerPreferences.None, "null keeps the first part's, which has none");
        merged.OpenAction.Should().BeNull("null keeps the first part's, which has none");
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
    [InlineData("""{ "pageLabels": [{ "startIndex": 0, "style": "decimal", "prefix": "\ud800" }] }""", "the plan holds a string that is no text")]
    [InlineData("""{ "\udc00": 1 }""", "the plan holds a string that is no text")]
    [InlineData("""{ "a": [[[[[[[]]]]]]] }""", "the plan has a member 'a' that adpdf-merge-plan-1.json does not name.")]
    [InlineData("""{ "a": [[[[[[[[]]]]]]]] }""", "the plan is not JSON")]
    [InlineData("""{ "structure": "flat" }""", "structure is 'flat', none of nest, keep, drop.")]
    [InlineData("""{ "structure": 1 }""", "structure is not a string.")]
    [InlineData("""{ "parts": [] }""", "parts names no part")]
    [InlineData("""{ "parts": {} }""", "parts is not an array.")]
    [InlineData("""{ "parts": ["five.pdf"] }""", "parts[0] is not an object.")]
    [InlineData("""{ "parts": [{ "pages": "1" }] }""", "parts[0] names no file")]
    [InlineData("""{ "parts": [{ "file": "" }] }""", "parts[0].file is empty")]
    [InlineData("""{ "parts": [{ "file": "a\u0000b" }] }""", "parts[0].file is 'a\\u0000b', which names no file.")]
    [InlineData("""{ "parts": [{ "file": "five.pdf", "page": "1" }] }""", "parts[0] has a member 'page'")]
    [InlineData("""{ "parts": [{ "file": "five.pdf", "pages": "1--2" }] }""", "parts[0].pages: Invalid pages '1--2'")]
    [InlineData("""{ "parts": [{ "file": "five.pdf", "fieldGroupName": "a.b" }] }""", "parts[0].fieldGroupName is a partial field name")]
    [InlineData("""{ "parts": [{ "file": "five.pdf", "outline": "nested" }] }""", "parts[0].outline is 'nested', none of keep, nest, drop.")]
    [InlineData("""{ "pageOrder": "shuffled" }""", "pageOrder is 'shuffled', none of sequential, collate, duplex.")]
    [InlineData("""{ "pageOrder": 2 }""", "pageOrder is not one of sequential, collate, duplex, or an object giving its kind.")]
    [InlineData("""{ "pageOrder": { "groupSize": 2 } }""", "pageOrder names no kind: give its kind.")]
    [InlineData("""{ "pageOrder": { "kind": "collate", "groupSize": 0 } }""", "pageOrder.groupSize is not a whole number from 1 to 2147483647.")]
    [InlineData("""{ "pageOrder": { "kind": "duplex", "groupSize": 2 } }""", "pageOrder.groupSize goes with the kind collate only.")]
    [InlineData("""{ "pageOrder": { "kind": "collate", "reverseBacks": true } }""", "pageOrder.reverseBacks goes with the kind duplex only.")]
    [InlineData("""{ "pageOrder": { "kind": "duplex", "turned": true } }""", "pageOrder has a member 'turned'")]
    [InlineData("""{ "pageLabels": "roman" }""", "pageLabels is 'roman', none of keep, continuous, perPart.")]
    [InlineData("""{ "pageLabels": {} }""", "pageLabels is not one of keep, continuous, perPart, or an array of ranges.")]
    [InlineData("""{ "pageLabels": [{ "startIndex": 0 }] }""", "pageLabels[0] needs its startIndex and its style.")]
    [InlineData("""{ "pageLabels": [{ "startIndex": -1, "style": "decimal" }] }""", "pageLabels[0].startIndex is not a whole number from 0 to 2147483647.")]
    [InlineData("""{ "pageLabels": [{ "startIndex": 0, "style": "decimal", "start": 1 }] }""", "pageLabels[0] has a member 'start'")]
    [InlineData("""{ "pageLabels": [{ "startIndex": 2, "style": "decimal" }, { "startIndex": 1, "style": "decimal" }] }""", "pageLabels: The range at page 1 does not start past the one before it")]
    [InlineData("""{ "pageMode": "" }""", "pageMode is '', which is no PDF name.")]
    [InlineData("""{ "viewerPreferences": { "fitWindow": "yes" } }""", "viewerPreferences.fitWindow is not true or false.")]
    [InlineData("""{ "viewerPreferences": { "numCopies": 0 } }""", "viewerPreferences.numCopies is not a whole number from 1 to 2147483647.")]
    [InlineData("""{ "viewerPreferences": { "printPageRange": [[3, 1]] } }""", "viewerPreferences.printPageRange[0] ends before it starts.")]
    [InlineData("""{ "viewerPreferences": { "printPageRange": [[1]] } }""", "viewerPreferences.printPageRange[0] is not a [first, last] pair")]
    [InlineData("""{ "viewerPreferences": { "printPageRange": [] } }""", "viewerPreferences.printPageRange names no range")]
    [InlineData("""{ "viewerPreferences": { "enforce": [] } }""", "viewerPreferences.enforce: Enforce names each preference")]
    [InlineData("""{ "viewerPreferences": { "zoom": 2 } }""", "viewerPreferences has a member 'zoom'")]
    [InlineData("""{ "viewerPreferences": { "numCopies": 2.5 } }""", "viewerPreferences.numCopies is not a whole number from 1 to 2147483647.")]
    [InlineData("""{ "viewerPreferences": { "numCopies": 2147483648 } }""", "viewerPreferences.numCopies is not a whole number from 1 to 2147483647.")]
    [InlineData("""{ "viewerPreferences": { "numCopies": 1e20 } }""", "viewerPreferences.numCopies is not a whole number from 1 to 2147483647.")]
    [InlineData("""{ "viewerPreferences": { "enforce": ["AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"] } }""", "viewerPreferences.enforce[0] is 'AAAA")]
    [InlineData("""{ "viewerPreferences": { "enforce": ["PrintScaling", ""] } }""", "viewerPreferences.enforce[1] is '', which is no PDF name.")]
    [InlineData("""{ "viewerPreferences": { "enforce": ["A\u0000B"] } }""", "viewerPreferences.enforce[0] is 'A\\u0000B', which is no PDF name.")]
    [InlineData("""{ "pageMode": "Use\u20ac" }""", "pageMode is 'Use€', which is no PDF name.")]
    [InlineData("""{ "allowInvalidatingSignatures": 1 }""", "allowInvalidatingSignatures is not true or false.")]
    [InlineData("""{ "basePart": -1 }""", "basePart is not a whole number from 0 to 2147483647.")]
    [InlineData("""{ "basePart": 1.5 }""", "basePart is not a whole number from 0 to 2147483647.")]
    [InlineData("""{ "basePart": 2147483648 }""", "basePart is not a whole number from 0 to 2147483647.")]
    [InlineData("""{ "deduplicate": "no" }""", "deduplicate is not true or false.")]
    [InlineData("""{ "information": 1 }""", "information is not an object.")]
    [InlineData("""{ "information": { "name": "Dossier" } }""", "information has a member 'name'")]
    [InlineData("""{ "information": { "title": 1 } }""", "information.title is not a string.")]
    [InlineData("""{ "information": { "creationDate": 20261218 } }""", "information.creationDate is not a string.")]
    [InlineData("""{ "information": { "creationDate": "2026-12-18T10:30:00" } }""", "information.creationDate is '2026-12-18T10:30:00', which is no date and time with its offset as RFC 3339 writes one")]
    [InlineData("""{ "information": { "modificationDate": "2026-12-18" } }""", "information.modificationDate is '2026-12-18', which is no date and time")]
    [InlineData("""{ "information": { "modificationDate": "2026-02-30T10:30:00Z" } }""", "information.modificationDate is '2026-02-30T10:30:00Z', which names no moment a date can hold: a month, day, hour, minute or second past its range")]
    [InlineData("""{ "information": { "creationDate": "2026-12-18T10:30:00+0100" } }""", "information.creationDate is '2026-12-18T10:30:00+0100', which is no date and time")]
    [InlineData("""{ "information": { "creationDate": "2026-12-18T10:30:00.+01:00" } }""", "information.creationDate is '2026-12-18T10:30:00.+01:00', which is no date and time")]
    [InlineData("""{ "information": { "creationDate": "2026-12-18T10:30:00+15:00" } }""", "information.creationDate is '2026-12-18T10:30:00+15:00', which names no moment a date can hold")]
    [InlineData("""{ "information": { "creationDate": "2026-12-18T10:30:60Z" } }""", "information.creationDate is '2026-12-18T10:30:60Z', which names no moment a date can hold")]
    [InlineData("""{ "information": { "creationDate": "2026-12-18T25:00:00Z" } }""", "information.creationDate is '2026-12-18T25:00:00Z', which names no moment a date can hold")]
    [InlineData("""{ "information": { "creationDate": "0001-01-01T00:00:00+01:00" } }""", "information.creationDate is '0001-01-01T00:00:00+01:00', which names no moment a date can hold")]
    [InlineData("""{ "information": { "title": "Dossier\u000bde plaidoirie" } }""", "information.title: The text holds U+000B at character 7, which XML cannot hold: the document's metadata could not take it.")]
    [InlineData("""{ "metadata": "" }""", "metadata names no file")]
    [InlineData("""{ "metadata": 1 }""", "metadata is not a string.")]
    [InlineData("""{ "openAction": 1 }""", "openAction is not an object.")]
    [InlineData("""{ "openAction": { "fit": "Fit" } }""", "openAction needs its pageIndex.")]
    [InlineData("""{ "openAction": { "pageIndex": -1 } }""", "openAction.pageIndex is not a whole number from 0 to 2147483647.")]
    [InlineData("""{ "openAction": { "pageIndex": 0, "page": 1 } }""", "openAction has a member 'page'")]
    [InlineData("""{ "openAction": { "pageIndex": 0, "fit": "FitX" } }""", "openAction.fit is 'FitX', none of XYZ, Fit, FitH, FitV, FitR, FitB, FitBH, FitBV.")]
    [InlineData("""{ "openAction": { "pageIndex": 0, "fit": "XYZ", "left": "1" } }""", "openAction.left is not a finite number.")]
    [InlineData("""{ "openAction": { "pageIndex": 0, "fit": "XYZ", "top": null } }""", "openAction.top is not a finite number.")]
    [InlineData("""{ "openAction": { "pageIndex": 0, "fit": "XYZ", "zoom": 1e400 } }""", "openAction.zoom is not a finite number.")]
    [InlineData("""{ "openAction": { "pageIndex": 0, "fit": "XYZ", "zoom": -0.5 } }""", "openAction.zoom is negative")]
    [InlineData("""{ "openAction": { "pageIndex": 0, "top": 5 } }""", "openAction.top is a number its fit Fit does not take.")]
    [InlineData("""{ "openAction": { "pageIndex": 0, "fit": "FitR", "left": 0, "top": 1, "right": 1 } }""", "openAction is a FitR without its bottom: the rectangle needs its left, top, right and bottom.")]
    public void A_plan_that_does_not_follow_its_schema_is_refused_naming_the_member_at_fault_and_nothing_is_written(string text, string problem)
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        var plan = WritePlan(directory, text);

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan, five);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: {plan}: {problem}");
        File.Exists(output).Should().BeFalse();

        if (!BeyondTheSchema.Contains(text))
        {
            using var json = JsonDocument.Parse(text);
            Schema.Value.Evaluate(json.RootElement).IsValid.Should().BeFalse("the schema refuses what the tool refuses, where it can tell");
        }
    }

    [Fact]
    public void A_plan_reads_each_policy_by_the_name_its_schema_gives()
    {
        using var directory = new TempDirectory();

        foreach (var name in SchemaNames("signedParts"))
        {
            Read(directory, $$"""{ "signedParts": "{{name}}" }""").Options.SignedParts.Should().Be(Enum.Parse<PdfSignedPartPolicy>(name, ignoreCase: true));
        }

        foreach (var name in SchemaNames("certifiedParts"))
        {
            Read(directory, $$"""{ "certifiedParts": "{{name}}" }""").Options.CertifiedParts.Should().Be(Enum.Parse<PdfCertifiedPartPolicy>(name, ignoreCase: true));
        }

        foreach (var name in SchemaNames("fieldCollisions"))
        {
            Read(directory, $$"""{ "fieldCollisions": "{{name}}" }""").Options.FieldCollisions.Should().Be(Enum.Parse<PdfFieldCollisionPolicy>(name, ignoreCase: true));
        }

        foreach (var name in SchemaNames("structure"))
        {
            Read(directory, $$"""{ "structure": "{{name}}" }""").Options.Structure.Should().Be(Enum.Parse<PdfStructurePolicy>(name, ignoreCase: true));
        }

        foreach (var name in SchemaNames("parts", "items", "properties", "outline"))
        {
            Read(directory, $$"""{ "parts": [{ "file": "a.pdf", "outline": "{{name}}" }] }""").Parts![0].Options.Outline.Should().Be(Enum.Parse<PdfOutlinePlacement>(name, ignoreCase: true));
        }

        foreach (var name in SchemaNames("pageOrder", "oneOf", "0"))
        {
            var order = name switch
            {
                "sequential" => (PdfPageOrder)PdfPageOrder.Sequential,
                "collate" => PdfPageOrder.Collate(),
                _ => PdfPageOrder.Duplex(),
            };
            Read(directory, $$"""{ "pageOrder": "{{name}}" }""").Options.PageOrder.Should().Be(order);
            Read(directory, $$"""{ "pageOrder": { "kind": "{{name}}" } }""").Options.PageOrder.Should().Be(order);
        }

        SchemaNames("pageOrder", "oneOf", "1", "properties", "kind").Should().Equal(SchemaNames("pageOrder", "oneOf", "0"));
        Read(directory, """{ "pageOrder": { "groupSize": 3, "kind": "collate" } }""").Options.PageOrder.Should().Be(PdfPageOrder.Collate(3));
        Read(directory, """{ "pageOrder": { "kind": "duplex", "reverseBacks": false } }""").Options.PageOrder.Should().Be(PdfPageOrder.Duplex(reverseBacks: false));

        foreach (var name in SchemaNames("pageLabels", "oneOf", "0"))
        {
            Read(directory, $$"""{ "pageLabels": "{{name}}" }""").Options.PageLabels.Should().Be(name switch
            {
                "keep" => PdfPageLabelPlan.Keep,
                "continuous" => PdfPageLabelPlan.Continuous,
                "perPart" => PdfPageLabelPlan.PerPart,
                _ => throw new InvalidOperationException($"The schema names a plan this test does not know: {name}."),
            });
        }

        foreach (var name in SchemaNames("pageLabels", "oneOf", "1", "items", "properties", "style"))
        {
            Read(directory, $$"""{ "pageLabels": [{ "startIndex": 0, "style": "{{name}}" }] }""").Options.PageLabels.Should().BeOfType<PdfExplicitPageLabels>().Which.Labels.Ranges[0].Style.Should().Be(Enum.Parse<PdfPageLabelStyle>(name, ignoreCase: true));
        }

        foreach (var name in SchemaNames("openAction", "oneOf", "0", "properties", "fit"))
        {
            var fit = Read(directory, $$"""{ "openAction": { "pageIndex": 0, "fit": "{{name}}"{{(name == "FitR" ? """, "left": 0, "top": 1, "right": 1, "bottom": 0""" : "")}} } }""").Options.OpenAction!.Destination!.Fit;
            fit.Should().Be(PdfDestinationFit.Create(name));
        }

        var part = Read(directory, """{ "parts": [{ "file": "a.pdf", "title": "A", "labelPrefix": "A-", "fieldGroupName": "annex" }] }""").Parts![0].Options;
        part.Should().Be(PdfAssemblyPartOptions.Default with { Title = "A", LabelPrefix = "A-", FieldGroupName = "annex" });
    }

    [Fact]
    public void A_plan_reads_a_whole_number_as_its_schema_counts_one_and_a_first_number_past_32_bits()
    {
        using var directory = new TempDirectory();

        var plan = Read(directory, """{ "viewerPreferences": { "numCopies": 2.0, "printPageRange": [[1e0, 3.0E0]] }, "pageLabels": [{ "startIndex": 0, "style": "decimal", "firstNumber": 3000000000 }] }""");
        var bounds = Read(directory, $$"""{ "viewerPreferences": { "numCopies": 2147483647, "enforce": ["{{new string('A', 127)}}"] } }""");

        bounds.Options.ViewerPreferences!.NumCopies.Should().Be(int.MaxValue);
        bounds.Options.ViewerPreferences.Enforce.Should().ContainSingle().Which.Value.Should().HaveLength(127);
        plan.Options.ViewerPreferences!.NumCopies.Should().Be(2);
        plan.Options.ViewerPreferences.PrintPageRange.Should().Equal(new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)2));
        plan.Options.PageLabels.Should().BeOfType<PdfExplicitPageLabels>().Which.Labels.Ranges[0].FirstNumber.Should().Be(3_000_000_000);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Fit")]
    [InlineData("FitB")]
    [InlineData("XYZ", "left", "top", "zoom")]
    [InlineData("FitH", "top")]
    [InlineData("FitBH", "top")]
    [InlineData("FitV", "left")]
    [InlineData("FitBV", "left")]
    [InlineData("FitR", "left", "top", "right", "bottom")]
    public void A_plan_opening_takes_the_numbers_its_fit_takes_and_refuses_each_other_as_its_schema_does(string? fit, params string[] taken)
    {
        using var directory = new TempDirectory();
        string[] numbers = ["left", "top", "right", "bottom", "zoom"];
        var named = fit is null ? "" : $$""", "fit": "{{fit}}" """;
        var rectangle = fit == "FitR" ? """, "left": 1, "top": 4, "right": 3, "bottom": 2""" : "";

        foreach (var number in numbers)
        {
            var text = fit == "FitR" && number != "zoom"
                ? $$"""{ "openAction": { "pageIndex": 2{{named}}{{rectangle}} } }"""
                : $$"""{ "openAction": { "pageIndex": 2{{named}}{{rectangle}}, "{{number}}": 0.5 } }""";
            using var json = JsonDocument.Parse(text);
            var valid = Schema.Value.Evaluate(json.RootElement).IsValid;

            if (taken.Contains(number))
            {
                var destination = Read(directory, text).Options.OpenAction!.Destination!;
                destination.Page.Should().Be((PdfPageIndex)2);
                destination.Fit.Should().Be(fit is null ? PdfDestinationFit.Fit : PdfDestinationFit.Create(fit));
                Given(destination, number).Should().Be(fit == "FitR" ? Rectangle(number) : 0.5, $"{fit} takes {number}");
                valid.Should().BeTrue($"the schema lets {fit} take {number}");
            }
            else
            {
                var read = () => Read(directory, text);
                read.Should().Throw<ToolUsageException>().WithMessage($"*: openAction.{number} is a number its fit {fit ?? "Fit"} does not take.", $"{fit} takes no {number}");
                valid.Should().BeFalse($"the schema refuses {number} on {fit}");
            }
        }

        static double? Given(PdfDestination destination, string number) => number switch
        {
            "left" => destination.Left,
            "top" => destination.Top,
            "right" => destination.Right,
            "bottom" => destination.Bottom,
            _ => destination.Zoom,
        };

        static double Rectangle(string number) => number switch
        {
            "left" => 1,
            "bottom" => 2,
            "right" => 3,
            _ => 4,
        };
    }

    [Theory]
    [InlineData("left")]
    [InlineData("top")]
    [InlineData("right")]
    [InlineData("bottom")]
    public void A_plan_opening_at_a_rectangle_that_lacks_one_of_its_four_numbers_is_refused_as_its_schema_does(string lacking)
    {
        using var directory = new TempDirectory();
        var given = string.Join(", ", RectangleNumbers.Where(number => number != lacking).Select(number => $"\"{number}\": 1"));
        var text = $$"""{ "openAction": { "pageIndex": 0, "fit": "FitR", {{given}} } }""";

        var read = () => Read(directory, text);

        read.Should().Throw<ToolUsageException>().WithMessage($"*: openAction is a FitR without its {lacking}: the rectangle needs its left, top, right and bottom.");
        using var json = JsonDocument.Parse(text);
        Schema.Value.Evaluate(json.RootElement).IsValid.Should().BeFalse();
    }

    [Fact]
    public void A_plan_reads_a_magnification_of_zero_and_a_page_index_at_its_bound()
    {
        using var directory = new TempDirectory();

        var opening = Read(directory, """{ "openAction": { "pageIndex": 2147483647, "fit": "XYZ", "zoom": 0, "left": -1e300 } }""").Options.OpenAction!.Destination!;
        var bounds = Read(directory, """{ "basePart": 2147483647, "deduplicate": true }""").Options;

        opening.Page.Should().Be((PdfPageIndex)int.MaxValue);
        opening.Zoom.Should().BeNull();
        opening.Left.Should().Be(-1e300);
        bounds.BasePart.Should().Be(int.MaxValue);
        bounds.Deduplicate.Should().BeTrue();
        Read(directory, """{ "deduplicate": false }""").Options.Deduplicate.Should().BeFalse();
        Read(directory, "{}").Options.Should().Be(new PdfAssemblyOptions(), "a member left out keeps the library's default");
    }

    [Fact]
    public void An_opening_past_the_last_page_or_a_base_past_the_last_part_is_refused_naming_the_plan_before_anything_is_written()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);

        var pastPage = WritePlan(directory, """{ "openAction": { "pageIndex": 7 } }""");
        var refusedPage = ToolRun.Of("merge", "-o", output, "--plan", pastPage, five, two);
        refusedPage.ExitCode.Should().Be(ToolExitCode.Usage, refusedPage.Error);
        refusedPage.Error.Should().StartWith($"adpdf: {pastPage}: openAction opens at pageIndex 7, past the 7 pages merged.\n");
        File.Exists(output).Should().BeFalse();

        var one = WritePlan(directory, """{ "openAction": { "pageIndex": 1 } }""");
        ToolRun.Of("merge", "-o", output, "--plan", one, $"{five}:1").Error.Should().StartWith($"adpdf: {one}: openAction opens at pageIndex 1, past the 1 page merged.\n");

        var pastPart = WritePlan(directory, """{ "basePart": 2 }""");
        var refusedPart = ToolRun.Of("merge", "-o", output, "--plan", pastPart, five, two);
        refusedPart.ExitCode.Should().Be(ToolExitCode.Usage, refusedPart.Error);
        refusedPart.Error.Should().StartWith($"adpdf: {pastPart}: basePart is 2, past the 2 parts merged.\n");
        ToolRun.Of("merge", "-o", output, "--plan", WritePlan(directory, """{ "basePart": 1 }"""), five).Error.Should().StartWith("adpdf: ").And.Contain("basePart is 1, past the 1 part merged.\n");
        File.Exists(output).Should().BeFalse();
        Directory.GetFiles(directory.Path).Should().HaveCount(3);

        var last = WritePlan(directory, """{ "openAction": { "pageIndex": 6, "fit": "FitV", "left": 12 }, "basePart": 1 }""");
        var run = ToolRun.Of("merge", "-o", output, "--plan", last, five, two);
        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var merged = new PdfReader().Open(output);
        merged.OpenAction!.Destination.Should().Be(new PdfDestination((PdfPageIndex)6) { Fit = PdfDestinationFit.FitV, Left = 12 });
        Evaluate(last);
    }

    [Fact]
    public void Explicit_page_labels_past_the_last_page_merged_are_refused_naming_the_plan_before_anything_is_written()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);
        var past = WritePlan(directory, """{ "pageLabels": [{ "startIndex": 0, "style": "decimal" }, { "startIndex": 7, "style": "lowerRoman" }] }""");

        var refused = ToolRun.Of("merge", "-o", output, "--plan", past, five, two);

        refused.ExitCode.Should().Be(ToolExitCode.Usage, refused.Error);
        refused.Error.Should().StartWith($"adpdf: {past}: pageLabels gives a range at startIndex 7, past the 7 pages merged.\n");
        File.Exists(output).Should().BeFalse();
        Directory.GetFiles(directory.Path).Should().HaveCount(3);

        var one = WritePlan(directory, """{ "pageLabels": [{ "startIndex": 1, "style": "decimal" }] }""");
        ToolRun.Of("merge", "-o", output, "--plan", one, $"{five}:1").Error.Should().StartWith($"adpdf: {one}: pageLabels gives a range at startIndex 1, past the 1 page merged.\n");

        var last = WritePlan(directory, """{ "pageLabels": [{ "startIndex": 0, "style": "decimal" }, { "startIndex": 6, "style": "lowerRoman" }] }""");
        ToolRun.Of("merge", "-o", output, "--plan", last, five, two).ExitCode.Should().Be(ToolExitCode.Success);
        using var merged = new PdfReader().Open(output);
        merged.Pages.Labels.GetLabel((PdfPageIndex)6).Should().Be("i");
    }

    [Fact]
    public void A_plan_is_read_as_utf8_with_or_without_a_byte_order_mark_and_other_encodings_are_refused()
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        var plan = Path.Combine(directory.Path, "plan.json");

        File.WriteAllBytes(plan, [0xEF, 0xBB, 0xBF, .. "{ \"pageLayout\": \"OneColumn\" }"u8]);
        var marked = ToolRun.Of("merge", "-o", output, "--plan", plan, five);
        marked.ExitCode.Should().Be(ToolExitCode.Success, marked.Error);

        File.WriteAllBytes(plan, [.. "{ \"parts\": [{ \"file\": \"Pi"u8, 0xE8, .. "ce.pdf\" }] }"u8]);
        var windows1252 = ToolRun.Of("merge", "-o", output, "--plan", plan);
        windows1252.ExitCode.Should().Be(ToolExitCode.Usage, windows1252.Error);
        windows1252.Error.Should().StartWith($"adpdf: {plan}: the plan ");

        File.WriteAllText(plan, "{}", new System.Text.UnicodeEncoding(bigEndian: false, byteOrderMark: true));
        var utf16 = ToolRun.Of("merge", "-o", output, "--plan", plan, five);
        utf16.ExitCode.Should().Be(ToolExitCode.Usage, utf16.Error);
        utf16.Error.Should().StartWith($"adpdf: {plan}: the plan is not JSON");
    }

    [Fact]
    public void A_part_whose_pages_the_plan_names_past_its_end_is_refused_naming_its_file()
    {
        using var directory = new TempDirectory();
        var (_, two, output) = Files(directory);
        var plan = WritePlan(directory, """{ "parts": [{ "file": "two.pdf", "pages": "3" }] }""");

        var run = ToolRun.Of("merge", "-o", output, "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: {two}: Invalid pages '3': The selection names page 3, past the last page, 2.");
    }

    [Fact]
    public void A_plan_piped_in_finds_its_parts_from_the_working_directory_and_one_read_from_a_file_from_its_folder()
    {
        using var directory = new TempDirectory();
        var packet = Path.Combine(directory.Path, "packet.xmp");
        File.WriteAllText(packet, "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"/>");
        var plan = WritePlan(directory, $$"""{ "parts": [{ "file": "a.pdf" }, { "file": "case/b.pdf" }], "metadata": {{JsonSerializer.Serialize(packet)}} }""");

        var piped = MergePlan.Read(new ForwardOnlyStream(File.ReadAllBytes(plan)), Path.Combine(directory.Path, "fifo"));
        var filed = MergePlan.Read(plan);

        piped.Parts!.Select(part => part.Path).Should().Equal("a.pdf", "case/b.pdf");
        filed.Parts!.Select(part => part.Path).Should().Equal(Path.Combine(directory.Path, "a.pdf"), Path.Combine(directory.Path, "case/b.pdf"));
        piped.MetadataPath.Should().Be(packet, "a packet named by its full path is found there, whatever the plan's folder");
        filed.MetadataPath.Should().Be(packet);
    }

    [Fact]
    public void A_relative_packet_file_is_found_from_the_working_directory_for_a_plan_piped_in_and_from_its_folder_for_one_filed()
    {
        using var directory = new TempDirectory();
        var packet = Path.Combine(directory.Path, "packet.xmp");
        File.WriteAllText(packet, "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"/>");
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, packet);
        var text = $$"""{ "parts": [{ "file": "a.pdf" }], "metadata": {{JsonSerializer.Serialize(relative)}} }""";

        var piped = MergePlan.Read(new ForwardOnlyStream(Encoding.UTF8.GetBytes(text)), Path.Combine(directory.Path, "fifo"));
        var filed = MergePlan.Read(WritePlan(directory, """{ "parts": [{ "file": "a.pdf" }], "metadata": "packet.xmp" }"""));

        piped.MetadataPath.Should().Be(relative, "a plan piped in has no folder: the working directory's is the packet's");
        filed.MetadataPath.Should().Be(packet);
    }

    [Fact]
    public void A_plan_a_shell_names_as_a_descriptor_finds_its_parts_from_the_working_directory_though_it_is_a_file()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A shell names a descriptor under /dev and /proc on Unix only.");
        using var directory = new TempDirectory();
        var plan = WritePlan(directory, """{ "parts": [{ "file": "a.pdf" }] }""");
        using var seekable = new MemoryStream();

        foreach (var name in new[] { "/dev/stdin", "/dev/fd/0", "/proc/self/fd/0", "/proc/4242/fd/63", "/proc/4242/task/4243/fd/5" })
        {
            using var file = File.OpenRead(plan);
            MergePlan.Read(file, name).Parts![0].Path.Should().Be("a.pdf", $"{name} is a descriptor, standard input redirected from a file");
        }

        PlanFile.FolderOf(seekable, "/dev/shm/job/plan.json").Should().Be("/dev/shm/job", "a file under /dev is no descriptor");
        PlanFile.FolderOf(seekable, "/proc/self/plan.json").Should().Be("/proc/self");
        PlanFile.FolderOf(seekable, "/dev/stdin.json").Should().Be("/dev");
    }

    [Fact]
    public void A_plan_nests_eight_levels()
    {
        static int Read(int levels) => PlanFile.Read(
            new MemoryStream([.. Enumerable.Repeat((byte)'[', levels), .. Enumerable.Repeat((byte)']', levels)]), "plan.json", "plan-1.json", static (_, root, _) => root.GetArrayLength());

        Read(8).Should().Be(1);
        var refused = () => Read(9);
        refused.Should().Throw<ToolUsageException>().WithMessage("plan.json*is not JSON*");
    }

    [Fact]
    public void A_plan_piped_in_is_read_to_its_end_within_the_same_bound()
    {
        var small = "{}"u8.ToArray();
        var longest = new byte[PlanFile.MaxLength];
        var tooLong = new byte[PlanFile.MaxLength + 1];

        PlanFile.ReadAll(new ForwardOnlyStream(small), "pipe", PlanFile.MaxLength, "plan").ToArray().Should().Equal(small);
        PlanFile.ReadAll(new ForwardOnlyStream(longest), "pipe", PlanFile.MaxLength, "plan").Length.Should().Be(PlanFile.MaxLength);
        var refused = () => PlanFile.ReadAll(new ForwardOnlyStream(tooLong), "pipe", PlanFile.MaxLength, "plan");

        refused.Should().Throw<ToolInputException>().WithMessage("pipe: the plan is longer than the 1048576 bytes it may take.");
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(NotSupportedException))]
    public void A_plan_whose_reading_fails_ends_as_unreadable_input_naming_the_plan(Type failure)
    {
        var broken = (Exception)Activator.CreateInstance(failure, "the pipe broke")!;

        var read = () => MergePlan.Read(new ForwardOnlyStream("{}"u8.ToArray(), broken), "fifo");

        read.Should().Throw<ToolInputException>().WithMessage("fifo: the pipe broke").WithInnerException(failure);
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
        File.WriteAllText(large, "{" + new string(' ', PlanFile.MaxLength - 1) + "}");

        var missing = ToolRun.Of("merge", "-o", output, "--plan", Path.Combine(directory.Path, "missing.json"), five);
        var tooLong = ToolRun.Of("merge", "-o", output, "--plan", large, five);

        missing.ExitCode.Should().Be(ToolExitCode.Unreadable);
        tooLong.ExitCode.Should().Be(ToolExitCode.Unreadable);
        tooLong.Error.Should().Contain("is 1048577 bytes long, past the 1048576 it may take");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_plan_as_long_as_a_plan_may_be_is_read()
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        var longest = Path.Combine(directory.Path, "longest.json");
        File.WriteAllText(longest, "{" + new string(' ', PlanFile.MaxLength - 2) + "}");

        var run = ToolRun.Of("merge", "-o", output, "--plan", longest, five);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        new FileInfo(longest).Length.Should().Be(PlanFile.MaxLength);
    }

    [Fact]
    public void A_plan_s_page_order_puts_the_backs_behind_their_fronts_and_takes_two_parts()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);
        var plan = WritePlan(directory, """{ "pageOrder": "duplex" }""");

        var merged = ToolRun.Of("merge", "-o", output, "--plan", plan, $"{five}:1,2", two);
        var refused = ToolRun.Of("merge", "-o", Path.Combine(directory.Path, "none.pdf"), "--plan", plan, five);

        merged.ExitCode.Should().Be(ToolExitCode.Success, merged.Error);
        using var written = new PdfReader().Open(output);
        written.Pages.Count.Should().Be(4);
        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Should().StartWith($"adpdf: {plan}: pageOrder is duplex, which takes two parts, the fronts then the backs, and 1 is merged.");
        File.Exists(Path.Combine(directory.Path, "none.pdf")).Should().BeFalse();
    }

    [Theory]
    [InlineData("outline:Annexes", true)]
    [InlineData("1,!outline:Annexes/Exhibit 3:odd,z", true)]
    [InlineData(@"outline:Terms\\, conditions/A\\/B", true)]
    [InlineData("label:A/1", true)]
    [InlineData("outline:", false)]
    [InlineData("outline:/a", false)]
    [InlineData("outline:a//b", false)]
    [InlineData("outline:a/", false)]
    public void The_schema_takes_the_bookmarks_a_selection_does(string pages, bool taken)
    {
        using var json = JsonDocument.Parse($$"""{ "parts": [{ "file": "five.pdf", "pages": "{{pages}}" }] }""");

        Schema.Value.Evaluate(json.RootElement).IsValid.Should().Be(taken);
        PdfPageSelection.TryParse(json.RootElement.GetProperty("parts")[0].GetProperty("pages").GetString()!, out _, out _).Should().Be(taken);
    }

    private static void Evaluate(string plan)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(plan));
        var results = Schema.Value.Evaluate(json.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        results.IsValid.Should().BeTrue("a plan the tool reads follows its schema");
    }

    private static readonly string[] RectangleNumbers = ["left", "top", "right", "bottom"];

    /// <summary>The refusals no schema tells: text that is not JSON, a member given twice, an order, a member that goes with another's value, a string that is no text, a number past what a double holds.</summary>
    private static readonly HashSet<string> BeyondTheSchema =
    [
        "{",
        """{ "structure": "drop", "structure": "keep" }""",
        """{ "pageLabels": [{ "startIndex": 2, "style": "decimal" }, { "startIndex": 1, "style": "decimal" }] }""",
        """{ "pageOrder": { "kind": "duplex", "groupSize": 2 } }""",
        """{ "pageOrder": { "kind": "collate", "reverseBacks": true } }""",
        """{ "pageLabels": [{ "startIndex": 0, "style": "decimal", "prefix": "\ud800" }] }""",
        """{ "\udc00": 1 }""",
        """{ "viewerPreferences": { "printPageRange": [[3, 1]] } }""",
        """{ "openAction": { "pageIndex": 0, "fit": "XYZ", "zoom": 1e400 } }""",
        """{ "information": { "modificationDate": "2026-02-30T10:30:00Z" } }""",
        """{ "information": { "creationDate": "2026-12-18T10:30:00+15:00" } }""",
        """{ "information": { "creationDate": "2026-12-18T10:30:60Z" } }""",
        """{ "information": { "title": "Dossier\u000bde plaidoirie" } }""",
        """{ "information": { "creationDate": "2026-12-18T25:00:00Z" } }""",
        """{ "information": { "creationDate": "0001-01-01T00:00:00+01:00" } }""",
    ];

    private static MergePlan Read(TempDirectory directory, string text) => MergePlan.Read(WritePlan(directory, text));

    /// <summary>The names the schema allows at a path through its properties, as its <c>enum</c> lists them.</summary>
    private static List<string> SchemaNames(params string[] path)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(Corpus.Root, "..", "..", "docs", "website", "static", "schemas", "adpdf-merge-plan-1.json")));
        var node = schema.RootElement.GetProperty("properties");

        foreach (var step in path)
        {
            node = int.TryParse(step, out var index) ? node[index] : node.GetProperty(step);
        }

        var names = node.GetProperty("enum").EnumerateArray().Select(name => name.GetString()!).ToList();
        names.Should().NotBeEmpty();
        return names;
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

    /// <summary>
    /// A stream with no length and no seek, as a pipe is, giving its bytes a few at a time — or throwing
    /// <paramref name="failure"/> on its first read, as a pipe whose writer died does.
    /// </summary>
    private sealed class ForwardOnlyStream(byte[] bytes, Exception? failure = null) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (failure is not null)
            {
                throw failure;
            }

            var read = Math.Min(Math.Min(count, 1000), bytes.Length - _position);
            Array.Copy(bytes, _position, buffer, offset, read);
            _position += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
