using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// <c>adpdf</c> over every committed document (M06, slice 12), in-process: each verb's JSON follows its published schema and
/// agrees with the manifest and with the library. The Native AOT binary is held to the same output by the CI job that
/// builds it.
/// </summary>
public class CorpusToolTests
{
    private static readonly Lazy<JsonSchema> InfoSchema = new(() => LoadSchema("adpdf-info-1.json"));
    private static readonly Lazy<JsonSchema> RepairSchema = new(() => LoadSchema("adpdf-repair-1.json"));
    private static readonly Lazy<JsonSchema> PagesSchema = new(() => LoadSchema("adpdf-pages-1.json"));
    private static readonly Lazy<JsonSchema> CollateSchema = new(() => LoadSchema("adpdf-collate-1.json"));
    private static readonly Lazy<JsonSchema> NormalizeSchema = new(() => LoadSchema("adpdf-normalize-1.json"));
    private static readonly Lazy<JsonSchema> ImposeSchema = new(() => LoadSchema("adpdf-impose-1.json"));
    internal static readonly Lazy<JsonSchema> StampSchema = new(() => LoadSchema("adpdf-stamp-1.json"));
    internal static readonly Lazy<JsonSchema> AnnotationsSchema = new(() => LoadSchema("adpdf-annotations-1.json"));
    internal static readonly Lazy<JsonSchema> LayersSchema = new(() => LoadSchema("adpdf-layers-1.json"));
    internal static readonly Lazy<JsonSchema> FlattenSchema = new(() => LoadSchema("adpdf-flatten-1.json"));
    internal static readonly Lazy<JsonSchema> BarcodeSchema = new(() => LoadSchema("adpdf-barcode-1.json"));
    internal static readonly Lazy<JsonSchema> BatesSchema = new(() => LoadSchema("adpdf-bates-1.json"));
    private static readonly Lazy<JsonSchema> FontsSchema = new(() => LoadSchema("adpdf-fonts-1.json"));
    private static readonly Lazy<JsonSchema> ImagesSchema = new(() => LoadSchema("adpdf-images-1.json"));
    internal static readonly Lazy<JsonSchema> QrBillSchema = new(() => LoadSchema("adpdf-qrbill-1.json"));
    internal static readonly Lazy<JsonSchema> QrBillFileSchema = new(() => LoadSchema("adpdf-qrbill-bill-1.json"));
    private static readonly Lazy<JsonSchema> OutlineSchema = new(() => LoadSchema("adpdf-outline-1.json"));
    private static readonly Lazy<JsonSchema> SplitSchema = new(() => LoadSchema("adpdf-split-1.json"));
    private static readonly Lazy<JsonSchema> UnpackSchema = new(() => LoadSchema("adpdf-unpack-1.json"));
    private static readonly Lazy<JsonSchema> MergeSchema = new(() => LoadSchema("adpdf-merge-1.json"));
    /// <summary>The page every document of the corpus is given by <c>pages insert</c>: Word's tagged invoice, as wide as A4.</summary>
    private const string InsertedInvoice = "documents/invoice/word-invoice-fr.pdf";

    private const int InsertedInvoiceWidth = 595;

    private static readonly Lazy<JsonSchema> AttachmentsSchema = new(() => LoadSchema("adpdf-attachments-1.json"));

    public static TheoryData<string> AllDocuments => [.. Corpus.Paths];

    public static TheoryData<string> WritableDocuments => [.. Corpus.PathsWhere(document => !document.Expect.Encrypted)];

    /// <summary>
    /// The committed documents the reader opens: an insertion in place reads each one's structure, form and page tree, which
    /// the remote ones, the largest, would put on the nightly job's bounded time (ADR 32).
    /// </summary>
    public static TheoryData<string> CommittedWritableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Origin != "remote")];

    public static TheoryData<string> CarryingDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.Attachments is { Length: > 0 })];

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public void Info_matches_the_manifest(string file)
    {
        var entry = Corpus.Get(file);

        var run = ToolRun.Of("info", Corpus.PathOf(file), "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(InfoSchema.Value, json, entry.Name);
        var root = json.RootElement;
        root.GetProperty("encrypted").GetBoolean().Should().Be(entry.Expect.Encrypted, entry.Name);

        if (entry.Expect.Pages is { } pages && !entry.Expect.Encrypted)
        {
            root.GetProperty("pages").GetInt32().Should().Be(pages, entry.Name);
        }

        if (entry.Expect.PageLabels is { Length: > 0 } && !entry.Expect.Encrypted)
        {
            root.GetProperty("pageLabels").GetArrayLength().Should().BePositive(entry.Name);
        }

        root.TryGetProperty("attachments", out _).Should().Be(!entry.Expect.Encrypted, entry.Name);
        root.TryGetProperty("outline", out var outline).Should().Be(!entry.Expect.Encrypted, entry.Name);

        if (!entry.Expect.Encrypted)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            (outline.GetProperty("count").GetInt32(), outline.GetProperty("depth").GetInt32())
                .Should().Be((document.Outline.Count, document.Outline.Depth), entry.Name);
        }

        root.TryGetProperty("pages", out _).Should().Be(!entry.Expect.Encrypted, entry.Name);

        if (entry.Expect.ExpectedRevisions is { } revisions)
        {
            root.GetProperty("revisions").GetProperty("count").GetInt32().Should().Be(revisions, entry.Name);
        }

        if (entry.Expect.Signatures is { } signatures)
        {
            root.GetProperty("signatures").GetArrayLength().Should().Be(signatures.Length, entry.Name);
        }

        ToolRun.Of("info", Corpus.PathOf(file)).ExitCode.Should().Be(ToolExitCode.Success, "the text describes what the JSON does");
    }

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public void Validate_writes_the_librarys_report_on_every_document(string file)
    {
        var path = Corpus.PathOf(file);
        using var document = new PdfReader(PdfReaderOptions.Default with { ThrowOnEncrypted = false }).Open(path);
        var report = new PdfValidator().Validate(document, cancellationToken: TestContext.Current.CancellationToken);

        var run = ToolRun.Of("validate", path, "--json");

        run.ExitCode.Should().Be(report.HasErrors ? ToolExitCode.Findings : ToolExitCode.Success, file);
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(ValidationReportJsonTests.Schema.Value, json, file);
        json.RootElement.GetProperty("counts").GetProperty("errors").GetInt32().Should().Be(report.ErrorCount, file);
        json.RootElement.GetProperty("findings").GetArrayLength().Should().Be(report.Findings.Count, file);
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Repair_writes_a_file_and_a_report_for_every_document_it_can_write(string file)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "repaired.pdf");

        var entry = Corpus.Get(file);

        var run = ToolRun.Of("repair", Corpus.PathOf(file), "-o", output, "--json");

        if (run.ExitCode == ToolExitCode.Refused && Corpus.Locks(entry))
        {
            // A remedy that changes what a certification or a field lock covers is written only for a caller that insists.
            run.Error.Should().Contain("Pass --allow-invalidating-signatures to write it anyway.", file);
            run = ToolRun.Of("repair", Corpus.PathOf(file), "-o", output, "--json", "--allow-invalidating-signatures");
        }

        run.ExitCode.Should().BeOneOf([ToolExitCode.Success, ToolExitCode.Findings], $"{file}: {run.Error}");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(RepairSchema.Value, json, file);
        json.RootElement.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length, file);

        // A document whose catalog the reader cannot find is repaired conservatively, and still has none.
        using var repaired = new PdfReader().Open(output);
        (repaired.Catalog is not null).Should().Be(entry.Expect.CatalogRecoverable, file);
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Pages_keeps_the_last_page_then_the_first_of_every_document_whose_tree_it_can_edit(string file)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "pages.pdf");
        int count;

        using (var source = new PdfReader().Open(Corpus.PathOf(file)))
        {
            count = source.Pages.Count;
        }

        var run = ToolRun.Of("pages", Corpus.PathOf(file), "-o", output, "select", "z,1", "--incremental", "--allow-invalidating-signatures", "--json");

        if (count < 2 || run.ExitCode == ToolExitCode.Unreadable)
        {
            // One page names itself twice; a tree an edit cannot change in place asks for a repair first.
            run.ExitCode.Should().Be(count < 2 ? ToolExitCode.Usage : ToolExitCode.Unreadable, $"{file}: {run.Error}");
            run.Error.Should().EndWith(count < 2 ? "Run 'adpdf --help' for the verbs, 'adpdf <verb> --help' for a verb's options.\n" : "Run adpdf repair first, with --mode rebuild where the default repair is not enough.\n", file);
            return;
        }

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(PagesSchema.Value, json, file);
        json.RootElement.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length, file);

        using var edited = new PdfReader().Open(output);
        edited.Pages.Count.Should().Be(2, file);
    }

    [Theory]
    [MemberData(nameof(CommittedWritableDocuments))]
    public void Pages_inserts_a_tagged_page_after_the_first_of_every_document_whose_tree_it_can_edit(string file)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "inserted.pdf");
        int count;

        using (var source = new PdfReader().Open(Corpus.PathOf(file)))
        {
            count = source.Pages.Count;
        }

        var run = ToolRun.Of(
            "pages", Corpus.PathOf(file), "-o", output, "insert", "1", "--from", Corpus.PathOf(InsertedInvoice), "--to", $"{Math.Min(2, count + 1)}",
            "--incremental", "--allow-invalidating-signatures", "--json");

        if (run.ExitCode == ToolExitCode.Unreadable)
        {
            // A file whose catalog names no page tree, which the reader stands in for with none: nothing is written.
            run.Error.Should().StartWith($"adpdf: {Corpus.PathOf(file)}: The document has no page tree node to edit", file)
                .And.EndWith("Run adpdf repair first, with --mode rebuild where the default repair is not enough.\n", file);
            count.Should().Be(0, file);
            File.Exists(output).Should().BeFalse(file);
            return;
        }

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(PagesSchema.Value, json, file);
        json.RootElement.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length, file);

        using var edited = new PdfReader().Open(output);
        edited.Pages.Count.Should().Be(count + 1, file);
        ((int)edited.Pages[(PdfPageIndex)Math.Min(1, count)].MediaBox.Width).Should().Be(InsertedInvoiceWidth, file);
    }

    [Fact]
    public void Pages_insert_matches_the_api()
    {
        // The German chapter, Kraxi's invoice inserted before its eleventh page by adpdf and by the page collection under
        // the part and the options the tool gives it: the same bytes and the same report.
        const string Chapter = "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf";
        const string Invoice = "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf";
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "inserted.pdf");

        var run = ToolRun.Of("pages", Corpus.PathOf(Chapter), "-o", output, "insert", "1", "--from", Corpus.PathOf(Invoice), "--to", "11", "--json");

        using var document = new PdfReader().Open(Corpus.PathOf(Chapter), cancellationToken: TestContext.Current.CancellationToken);
        using var source = new PdfReader().Open(Corpus.PathOf(Invoice), cancellationToken: TestContext.Current.CancellationToken);
        document.Pages.Insert(
            (PdfPageIndex)10, source, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] }, new PdfPageInsertOptions { CertifiedParts = PdfCertifiedPartPolicy.Refuse });
        var written = new MemoryStream();
        var result = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, Signatures = PdfSignaturePolicy.ProtectSignatures }, cancellationToken: TestContext.Current.CancellationToken);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        File.ReadAllBytes(output).Should().Equal(written.ToArray(), "adpdf pages insert writes what the page collection writes");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(PagesSchema.Value, json, "the chapter");
        using var expected = JsonDocument.Parse(result.Report.ToJson());
        ToolRun.Compact(json.RootElement.GetProperty("report")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("entries")), "the JSON lists the save's report");
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Merge_joins_the_last_page_and_the_first_of_every_document_it_can_read(string file)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "merged.pdf");
        var path = Corpus.PathOf(file);

        int count;

        using (var source = new PdfReader().Open(path))
        {
            count = source.Pages.Count;
        }

        // A certified document's pages are merged as the caller allows: its certification is voided and reported.
        var run = ToolRun.Of("merge", "-o", output, path + ":z", path + ":1", "--allow-invalidating-signatures", "--json");

        if (count == 0)
        {
            // A file whose tree the reader could not find gives no page to take.
            run.ExitCode.Should().Be(ToolExitCode.Unreadable, $"{file}: {run.Error}");
            run.Error.Should().EndWith("the document has no page to take.\n", file);
            return;
        }

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(MergeSchema.Value, json, file);
        json.RootElement.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length, file);

        using var merged = new PdfReader().Open(output);
        merged.Pages.Count.Should().Be(2, file);
    }

    [Fact]
    public void Merge_leads_the_links_between_the_parts_of_a_split_back_into_the_volume()
    {
        // The parts of a guide split by its outline link to one another's files; put back together, every link is internal again.
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "merged.pdf");
        using var source = new PdfReader().Open(Corpus.PathOf("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf"));
        var splitter = new PdfSplitter(split => split.SplitByOutline());
        var plan = splitter.Analyze(source);
        var paths = plan.Parts.Select(part => Path.Combine(directory.Path, part.FileName)).ToList();
        _ = splitter.Write(plan, PdfSplitOutput.To(part => File.Create(paths[part.Index])));

        var run = ToolRun.Of(["merge", "-o", output, .. paths, "--json"]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(MergeSchema.Value, json, "the parts of a split");
        paths.Sum(Remote).Should().BePositive();
        Remote(output).Should().Be(0);
        json.RootElement.GetProperty("report").EnumerateArray().Select(entry => entry.GetProperty("code").GetString())
            .Should().Contain("link.made-internal").And.NotContain(["link.unresolved", "link.destination-missing", "link.ambiguous"]);

        static int Remote(string path)
        {
            using var document = new PdfReader().Open(path);
            return document.Pages.Sum(page => (page.Dictionary.Get(PdfName.Get("Annots"))?.AsArray() ?? [])
                .Count(annotation => annotation.AsDictionary()?.Get(PdfName.Get("A"))?.AsDictionary()?.Get(PdfName.Get("S")) is PdfName { Value: "GoToR" }));
        }
    }

    [Fact]
    public void Merge_matches_the_api()
    {
        // M06's acceptance: the contract set merged by adpdf and by the assembly service under the options the tool gives
        // it, the same bytes and the same report. That the Native AOT binary writes these bytes too is CI's tool job.
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "merged.pdf");
        var paths = AssemblyVolumes.Contract.Select(Corpus.PathOf).ToList();

        var run = ToolRun.Of(["merge", "-o", output, .. paths, "--json"]);

        var assembler = new PdfAssembler(new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { Signatures = PdfSignaturePolicy.ProtectSignatures } });
        var written = new MemoryStream();
        var report = assembler.Write(assembler.Analyze([.. paths.Select(path => PdfAssemblyPart.FromFile(path))], cancellationToken: TestContext.Current.CancellationToken), written);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        File.ReadAllBytes(output).Should().Equal(written.ToArray(), "adpdf merge writes what the assembly service writes");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(MergeSchema.Value, json, "the contract set");
        using var expected = JsonDocument.Parse(report.ToJson());
        ToolRun.Compact(json.RootElement.GetProperty("report")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("entries")), "the JSON lists the service's report");
        ToolRun.Compact(json.RootElement.GetProperty("diagnostics")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("diagnostics")), "the JSON lists the service's diagnostics");
        json.RootElement.GetProperty("suppressedDiagnostics").GetInt32().Should().Be(report.SuppressedCount);
    }

    [Theory]
    [InlineData("pages=1")]
    [InlineData("pages=3")]
    [InlineData("duplex")]
    [InlineData("duplex=in-order")]
    public void Collate_matches_the_api(string by)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "collated.pdf");
        var paths = AssemblyVolumes.Contract.Select(Corpus.PathOf).Take(2).ToList();
        PdfPageOrder order = by switch
        {
            "duplex" => PdfPageOrder.Duplex(),
            "duplex=in-order" => PdfPageOrder.Duplex(reverseBacks: false),
            _ => PdfPageOrder.Collate(by[^1] - '0'),
        };

        var run = ToolRun.Of(["collate", "-o", output, .. paths, "--by", by, "--json"]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        var report = Written([.. paths.Select(path => PdfAssemblyPart.FromFile(path))], new PdfAssemblyOptions { PageOrder = order }, output);
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(CollateSchema.Value, json, by);
        Reported(json, report);
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Normalize_writes_what_the_api_writes_of_every_document(string file)
    {
        // Every change at once, in the order the tool makes them: the same bytes and the same report, or the same refusal.
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "normalized.pdf");
        var token = TestContext.Current.CancellationToken;

        var run = ToolRun.Of("normalize", Corpus.PathOf(file), "-o", output, "--boxes", "trim=remove;art=remove", "--crop", "1,2,3,4", "--flatten-rotation", "--fit", "a4", "--margins", "10", "--allow-invalidating-signatures", "--json");

        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: token);

        if (document.Pages.Count == 0)
        {
            run.ExitCode.Should().Be(ToolExitCode.Unreadable, file);
            File.Exists(output).Should().BeFalse(file);
            return;
        }

        var written = new MemoryStream();
        PdfSaveResult result;

        try
        {
            document.Pages.SetBoxes(boxes => boxes.RemoveTrim().RemoveArt());
            document.Pages.Crop(PdfCropArea.Margins(1, 2, 3, 4));
            document.Pages.FlattenRotation();
            document.Pages.FitTo(PdfPageSize.A4, fit => fit.KeepMargins(10));
            result = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or PdfException)
        {
            run.ExitCode.Should().Be(exception is ArgumentException ? ToolExitCode.Usage : ToolExitCode.Unreadable, $"{file}: {exception.Message}");
            File.Exists(output).Should().BeFalse(file);
            return;
        }

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        File.ReadAllBytes(output).AsSpan().SequenceEqual(written.ToArray()).Should().BeTrue($"{file}: the tool writes what the page collection writes");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(NormalizeSchema.Value, json, file);
        using var expected = JsonDocument.Parse(result.Report.ToJson());
        ToolRun.Compact(json.RootElement.GetProperty("report")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("entries")), file);
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Impose_writes_what_the_api_writes_of_every_document(string file)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "imposed.pdf");
        var token = TestContext.Current.CancellationToken;

        var run = ToolRun.Of("impose", Corpus.PathOf(file), "-o", output, "--grid", "2x3", "--order", "down", "--sheet", "a4", "--allow-invalidating-signatures", "--json");

        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: token);
        var imposer = new PdfImposer(options => options.AsGridReadDown(2, 3).OnSheets(PdfPageSize.A4).SaveWith(save => save.AllowInvalidatingSignatures()));
        var written = new MemoryStream();
        IPdfImpositionPlan plan;
        PdfOperationReport report;

        try
        {
            plan = imposer.Analyze(document, cancellationToken: token);
            report = imposer.Write(plan, written, cancellationToken: token);
        }
        catch (Exception exception) when (exception is ArgumentException or PdfException)
        {
            run.ExitCode.Should().Be(ToolExitCode.Unreadable, $"{file}: {exception.Message}");
            File.Exists(output).Should().BeFalse(file);
            return;
        }

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        File.ReadAllBytes(output).AsSpan().SequenceEqual(written.ToArray()).Should().BeTrue($"{file}: the tool writes what the imposer writes");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(ImposeSchema.Value, json, file);
        json.RootElement.GetProperty("sheets").GetArrayLength().Should().Be(plan.Sheets.Count, file);
        Reported(json, report);
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Stamp_writes_what_the_api_writes_of_every_document(string file)
    {
        // A plan of each kind of mark: the same bytes and the same report, or the same refusal.
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "stamped.pdf");
        var plan = Path.Combine(directory.Path, "plan.json");
        var logo = Corpus.PathOf("vendor/pngsuite/ch1n3p04.png");
        File.WriteAllText(plan, $$"""
            { "marks": [
              { "kind": "stamp", "elements": [{ "kind": "text", "text": "Received {label}" }, { "kind": "image", "file": {{JsonSerializer.Serialize(logo)}} }, { "kind": "barcode", "barcode": "qr?data=ABC-1&width=60" }], "place": "topRight", "frame": {} },
              { "kind": "exhibit", "french": { "firm": "Cabinet Martin" }, "separators": "{piece}", "place": "topLeft", "pieces": [{ "number": "2.1" }] },
              { "kind": "headerFooter", "footer": { "center": "Page {page} / {pages}" } }
            ] }
            """);
        var token = TestContext.Current.CancellationToken;

        var run = ToolRun.Of("stamp", Corpus.PathOf(file), "-o", output, "--plan", plan, "--remove-broken-claims", "--allow-invalidating-signatures", "--json");

        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: token);

        if (document.Pages.Count == 0)
        {
            run.ExitCode.Should().Be(ToolExitCode.Unreadable, file);
            File.Exists(output).Should().BeFalse(file);
            return;
        }

        var stamper = new PdfStamper(options => options.RemoveBrokenClaims());
        var written = new MemoryStream();
        PdfSaveResult result;

        try
        {
            stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Received {label}").Image(PdfImageSource.FromFile(logo)).Barcode(QrCode.Create("ABC-1"), 60).AtTopRight().Framed(PdfLineFrame.Default).Build());
            stamper.Stamp(document, PdfExhibitStamp.French("Cabinet Martin").ToBuilder().InsertSeparators("{piece}").AtTopLeft().Build(), [new PdfPiece(PdfExhibitNumber.Create("2.1"))]);
            stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("Page {page} / {pages}")).Build());
            result = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfException)
        {
            run.ExitCode.Should().Be(exception is PdfConformanceException ? ToolExitCode.Refused : ToolExitCode.Unreadable, $"{file}: {exception.Message}");
            File.Exists(output).Should().BeFalse(file);
            return;
        }

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        File.ReadAllBytes(output).AsSpan().SequenceEqual(written.ToArray()).Should().BeTrue($"{file}: the tool writes what the stamper and the save write");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(StampSchema.Value, json, file);
        json.RootElement.GetProperty("marked").GetInt32().Should().Be(document.Pages.Count, file);
        using var expected = JsonDocument.Parse(result.Report.ToJson());
        ToolRun.Compact(json.RootElement.GetProperty("report")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("entries")), file);
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Annotations_flatten_and_layers_match_the_api(string file)
    {
        using var directory = new TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Corpus.PathOf(file);
        var output = Path.Combine(directory.Path, "out.pdf");
        var notes = Path.Combine(directory.Path, "notes.json");
        File.WriteAllText(notes, """
            { "annotations": [
              { "page": 1, "type": "Highlight", "area": [100, 600, 300, 612], "by": "Me Martin", "saying": "À voir", "at": "2026-12-31T12:00:00Z", "replies": [{ "by": "Me Durand", "saying": "Vu", "at": "2027-01-01T12:00:00Z" }] },
              { "page": 1, "type": "FreeText", "area": [100, 500, 300, 540], "saying": "To be signed" },
              { "page": 1, "type": "Link", "area": [100, 400, 300, 412], "saying": "Site", "target": { "uri": "https://example.com" } } ] }
            """);
        using var document = new PdfReader().Open(input, cancellationToken: token);
        var annotations = ToolRun.Of("annotations", input, "list", "--json");
        annotations.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {annotations.Error}");
        annotations.Output.TrimEnd().Should().Be(document.Annotations.ToJson(), file);
        var layers = ToolRun.Of("layers", input, "list", "--json");
        layers.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {layers.Error}");

        using (var json = JsonDocument.Parse(layers.Output))
        {
            Evaluate(LayersSchema.Value, json, file);
            var (view, print) = (document.Layers.VisibilityFor(PdfLayerEvent.View), document.Layers.VisibilityFor(PdfLayerEvent.Print));
            json.RootElement.GetProperty("layers").EnumerateArray().Select(static layer => (layer.GetProperty("name").GetString(), layer.GetProperty("shown").GetBoolean(), layer.GetProperty("printed").GetBoolean()))
                .Should().Equal(document.Layers.Select(layer => ((string?)layer.Name, view.Shows(layer), print.Shows(layer))), file);
        }

        var add = ToolRun.Of("annotations", input, "add", notes, "-o", output, "--remove-broken-claims", "--allow-invalidating-signatures", "--json");

        if (document.Pages.Count == 0)
        {
            add.ExitCode.Should().Be(ToolExitCode.Unreadable, file);
            return;
        }

        var annotator = new PdfAnnotator(options => options.RemoveBrokenClaims());
        Same(add, AnnotationsSchema.Value, edited =>
        {
            var highlight = annotator.Add(edited, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(100, 600, 300, 612)) with { Author = "Me Martin", Contents = "À voir", Date = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero) });
            annotator.Reply(edited, highlight, PdfReply.CreateBuilder().Build() with { Author = "Me Durand", Contents = "Vu", Date = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero) });
            annotator.Add(edited, (PdfPageIndex)0, PdfFreeText.In(new PdfRectangle(100, 500, 300, 540), "To be signed"));
            annotator.Add(edited, (PdfPageIndex)0, PdfLink.In(new PdfRectangle(100, 400, 300, 412), PdfLinkTarget.ToUri("https://example.com")) with { Contents = "Site" });
        });

        if (add.ExitCode == ToolExitCode.Success)
        {
            // From the document with our own on it, so that every document has some to take out and to draw.
            var added = Path.Combine(directory.Path, "added.pdf");
            File.Copy(output, added);
            Same(ToolRun.Of("annotations", added, "remove", "--by", "Me Martin", "--type", "highlight", "-o", output, "--overwrite", "--allow-invalidating-signatures", "--json"), AnnotationsSchema.Value, edited =>
                annotator.Remove(edited, PdfAnnotationFilter.CreateBuilder().By("Me Martin").OfSubtype(PdfAnnotationSubtype.Highlight).Build()), added);
            Same(ToolRun.Of("flatten", added, "--as", "printed", "--layers", "--remove-broken-claims", "-o", output, "--overwrite", "--allow-invalidating-signatures", "--json"), FlattenSchema.Value, edited =>
            {
                _ = annotator.Flatten(edited, PdfFlattenOptions.CreateBuilder().AsPrinted().ApplyLayers().Build());
                edited.Layers.Flatten(PdfLayerEvent.Print);
            }, added);
        }

        if (document.Layers.Count == 0)
        {
            return;
        }

        var name = document.Layers.First().Name;
        Same(ToolRun.Of("layers", input, "remove", name, "-o", output, "--overwrite", "--allow-invalidating-signatures", "--json"), LayersSchema.Value, edited =>
        {
            foreach (var layer in edited.Layers.Where(layer => layer.Name == name).ToList())
            {
                edited.Layers.Remove(layer);
            }
        });

        void Same(ToolRun run, JsonSchema schema, Action<IPdfDocument> edit, string? source = null)
        {
            using var edited = new PdfReader().Open(source ?? input, cancellationToken: token);
            var written = new MemoryStream();
            PdfSaveResult result;

            try
            {
                edit(edited);
                result = edited.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
            }
            catch (Exception exception) when (exception is InvalidOperationException or PdfException)
            {
                run.ExitCode.Should().Be(ToolExitCode.Unreadable, $"{file}: {exception.Message}");
                return;
            }

            // A layer that a page that could not be read may draw in stays.
            var stays = schema == FlattenSchema.Value && edited.Layers.Count > 0;
            run.ExitCode.Should().Be(stays ? ToolExitCode.Undecided : ToolExitCode.Success, $"{file}: {run.Error}");
            File.ReadAllBytes(output).AsSpan().SequenceEqual(written.ToArray()).Should().BeTrue($"{file}: the tool writes what the library writes");
            using var json = JsonDocument.Parse(run.Output);
            Evaluate(schema, json, file);
            using var expected = JsonDocument.Parse(result.Report.ToJson());
            ToolRun.Compact(json.RootElement.GetProperty("report")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("entries")), file);
        }
    }

    /// <summary>What a person does with the notes on one copy of a document: the list, put on a copy without them, says the same.</summary>
    [Theory]
    [MemberData(nameof(CommittedWritableDocuments))]
    public void What_the_list_of_every_document_says_is_written_or_left_out_with_a_reason(string file)
    {
        using var directory = new TempDirectory();
        var list = ToolRun.Of("annotations", Corpus.PathOf(file), "list", "--json").Output;
        using var given = JsonDocument.Parse(list);
        var annotations = given.RootElement.GetProperty("annotations").EnumerateArray().ToList();

        if (annotations.Count == 0)
        {
            return;
        }

        var notes = Path.Combine(directory.Path, "notes.json");
        File.WriteAllText(notes, list);
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        var bare = ToolRun.WriteFile(directory, ImposedDocument.Of([.. document.Pages.Select(static page => $"/MediaBox [{page.MediaBox.Left:0.##} {page.MediaBox.Bottom:0.##} {page.MediaBox.Right:0.##} {page.MediaBox.Top:0.##}]")]));
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("annotations", bare, "add", notes, "-o", output, "--json");

        if (run.ExitCode == ToolExitCode.Usage)
        {
            run.Error.Should().Contain("holds no annotation that is written", file);
            return;
        }

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        using var said = JsonDocument.Parse(run.Output);
        var leftOut = said.RootElement.GetProperty("leftOut").EnumerateArray().Select(static left => left.GetProperty("where").GetString()!).ToHashSet(StringComparer.Ordinal);
        using var again = JsonDocument.Parse(ToolRun.Of("annotations", output, "list", "--json").Output);
        var written = new Queue<JsonElement>(again.RootElement.GetProperty("annotations").EnumerateArray().Where(static annotation => annotation.GetProperty("type").GetString() != "Popup"));

        for (var at = 0; at < annotations.Count; at++)
        {
            if (!leftOut.Contains($"annotations[{at}]") && annotations[at].GetProperty("type").GetString() != "Popup")
            {
                Kept(annotations[at], written.Dequeue(), $"annotations[{at}]");
            }
        }

        written.Should().BeEmpty(file);

        void Kept(JsonElement one, JsonElement other, string where)
        {
            foreach (var member in (ReadOnlySpan<string>)[
                "page", "type", "name", "by", "about", "saying", "color", "opacity", "layer", "state", "icon", "open", "paragraph", "typewritten", "callout", "calloutEnding", "lineWidth", "points",
                "endings", "fill", "captioned", "leaders", "strokes", "quads", "target"])
            {
                (member == "color" && !one.TryGetProperty(member, out _) && other.TryGetProperty(member, out _) && !leftOut.Contains($"{where}.color")).Should().BeFalse($"{file}: {where} got a color in silence");

                if (leftOut.Contains($"{where}.{member}") || !one.TryGetProperty(member, out var value) || (member == "color" && value.GetArrayLength() == 0))
                {
                    continue;
                }

                other.TryGetProperty(member, out var kept).Should().BeTrue($"{file}: {where}.{member}: {other.GetRawText()}");

                // A callout is drawn again from the point it shows to the text, by a bend of the library's own.
                (member == "callout" ? Close(value[0], kept[0]) : Close(value, kept)).Should().BeTrue($"{file}: {where}.{member}: {ToolRun.Compact(value)} is written as {ToolRun.Compact(kept)}");
            }

            var replies = one.TryGetProperty("replies", out var given) ? given.EnumerateArray().Select(static (reply, i) => (reply, i)).Where(reply => !leftOut.Contains($"{where}.replies[{reply.i}]")).ToList() : [];
            var answered = other.TryGetProperty("replies", out var all) ? all.EnumerateArray().ToList() : [];
            answered.Should().HaveCount(replies.Count, $"{file}: {where}");

            foreach (var ((reply, i), answer) in replies.Zip(answered))
            {
                (reply.GetProperty("type").GetString() == "Text" || leftOut.Contains($"{where}.replies[{i}].type")).Should().BeTrue($"{file}: {where}.replies[{i}]");

                foreach (var member in (ReadOnlySpan<string>)["by", "about", "saying", "state"])
                {
                    if (reply.TryGetProperty(member, out var value))
                    {
                        answer.GetProperty(member).GetString().Should().Be(value.GetString(), $"{file}: {where}.replies[{i}].{member}");
                    }
                }
            }
        }

        static bool Close(JsonElement one, JsonElement other) => one.ValueKind == other.ValueKind && one.ValueKind switch
        {
            JsonValueKind.Number => Math.Abs(one.GetDouble() - other.GetDouble()) < 0.01,
            JsonValueKind.Array => one.GetArrayLength() == other.GetArrayLength() && one.EnumerateArray().Zip(other.EnumerateArray()).All(static pair => Close(pair.First, pair.Second)),
            JsonValueKind.Object => one.EnumerateObject().All(member => other.TryGetProperty(member.Name, out var kept) && Close(member.Value, kept)),
            _ => one.ToString() == other.ToString(),
        };
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Bates_writes_what_the_api_writes_of_every_document(string file)
    {
        // Two documents, so that each is numbered after another: the same bytes and the same numbers, or the same refusal and no file.
        using var directory = new TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Corpus.PathOf(file);
        var first = ToolRun.WriteFile(directory, ToolStampTests.ThreePages(), "first of the set");
        var output = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of("bates", first, input, "-o", output, "--prefix", "É-", "--digits", "5", "--labels", "--remove-broken-claims", "--allow-invalidating-signatures", "--json");

        using var document = new PdfReader().Open(input, cancellationToken: token);

        if (document.Pages.Count == 0)
        {
            run.ExitCode.Should().Be(ToolExitCode.Unreadable, file);
            Directory.Exists(output).Should().BeFalse(file);
            return;
        }

        var written = new MemoryStream();
        PdfBatesRange range;
        PdfSaveResult result;

        try
        {
            range = new PdfStamper(options => options.RemoveBrokenClaims()).Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("É-").PaddedTo(5).MirrorInPageLabels().Build(), (PdfBatesNumber)4);
            result = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfException)
        {
            run.ExitCode.Should().Be(exception is PdfConformanceException ? ToolExitCode.Refused : ToolExitCode.Unreadable, $"{file}: {exception.Message}");
            Directory.Exists(output).Should().BeFalse(file);
            return;
        }

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        File.ReadAllBytes(Path.Combine(output, Path.GetFileName(file))).AsSpan().SequenceEqual(written.ToArray()).Should().BeTrue($"{file}: the tool writes what the stamper and the save write");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(BatesSchema.Value, json, file);
        json.RootElement.GetProperty("next").GetInt64().Should().Be(range.Next.Value, file);
        using var expected = JsonDocument.Parse(result.Report.ToJson());
        ToolRun.Compact(json.RootElement.GetProperty("documents")[1].GetProperty("report")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("entries")), file);
    }

    [Theory]
    [InlineData("code128", "ABC-000123")]
    [InlineData("ean13", "4006381333931")]
    [InlineData("ean8", "96385074")]
    [InlineData("upca", "036000291452")]
    [InlineData("upce", "04252614")]
    [InlineData("pdf417", "Facture n° 42")]
    [InlineData("qr", "https://example.com/?a=1&b=2")]
    [InlineData("datamatrix", "ABC-000123")]
    public void Barcode_matches_the_api(string symbology, string data)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "code.pdf");
        using var written = new MemoryStream();
        using var document = new PdfGenerator().Begin(written);
        var specification = BarcodeSpecification.Parse($"{symbology}?data={Uri.EscapeDataString(data)}");
        document.AddPage(new PdfPageSize(specification.Width, specification.Height)).DrawBarcode(specification, 0, 0);
        var report = document.Finish();

        var run = ToolRun.Of("barcode", symbology, "--data", data, "-o", output, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        File.ReadAllBytes(output).AsSpan().SequenceEqual(written.ToArray()).Should().BeTrue("the tool writes what the generator writes");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(BarcodeSchema.Value, json, symbology);
        Reported(json, report);
    }

    [Fact]
    public void Qrbill_matches_the_api()
    {
        // The slip added to every invoice of the corpus to pay, in both save modes; compare-tool.sh holds the AOT binary to the dotnet tool.
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var path = ToolRun.WriteFile(directory, [.. ToolQrBillTests.Bill], "bill.json");
        var bill = QrBillFile.Read(path).Value.Should().BeOfType<SwissQrBill>().Which;

        foreach (var file in InvoicesToPay.Files)
        {
            foreach (var mode in Enum.GetValues<PdfSaveMode>())
            {
                string[] options = mode == PdfSaveMode.Incremental ? ["--incremental"] : [];
                var run = ToolRun.Of(["qrbill", path, "--language", "de", "--append-to", Corpus.PathOf(file), "-o", output, "--overwrite", "--json", .. options]);

                run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
                using var json = JsonDocument.Parse(run.Output);
                Evaluate(QrBillSchema.Value, json, file);
                var expected = ToolQrBillTests.Appended(file, bill, SwissQrLanguage.German, SwissQrBillLayout.Default, mode);
                File.ReadAllBytes(output).AsSpan().SequenceEqual(expected).Should().BeTrue(file);
            }
        }
    }

    [Fact]
    public void Images_matches_the_api()
    {
        // Every image file of the corpus the library makes a page of, whatever its format, in one document.
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "images.pdf");
        var paths = Corpus.Files.Where(file => file.Format is "jpeg" or "jp2" or "tiff" or "png").Select(file => Corpus.PathOf(file.File)).Where(IsReadable).ToList();
        paths.Count.Should().BeGreaterThan(100);

        var run = ToolRun.Of(["images", "-o", output, .. paths, "--json"]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        var report = Written([.. paths.Select(path => PdfAssemblyPart.FromImage(path))], new PdfAssemblyOptions(), output);
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(ImagesSchema.Value, json, "the images");
        Reported(json, report);
        json.RootElement.GetProperty("images").EnumerateArray().Select(image => image.GetProperty("file").GetString()).Should().Equal(paths);

        static bool IsReadable(string path)
        {
            try
            {
                _ = new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(path)], cancellationToken: TestContext.Current.CancellationToken);
                return true;
            }
            catch (PdfImageException)
            {
                return false;
            }
        }
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Outline_exports_what_the_api_gives_and_puts_it_back_in_every_document(string file)
    {
        using var directory = new TempDirectory();
        var path = Corpus.PathOf(file);
        var exported = Path.Combine(directory.Path, "outline.json");
        var output = Path.Combine(directory.Path, "imported.pdf");

        var export = ToolRun.Of("outline", path, "export", "-o", exported, "--json");
        var piped = ToolRun.Of("outline", path, "export");
        var import = ToolRun.Of("outline", path, "import", exported, "-o", output, "--allow-invalidating-signatures", "--json");

        using var document = new PdfReader().Open(path);
        export.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {export.Error}");
        using var written = JsonDocument.Parse(export.Output);
        Evaluate(OutlineSchema.Value, written, file);
        written.RootElement.GetProperty("items").GetInt32().Should().Be(document.Outline.Count, file);
        File.ReadAllText(exported).TrimEnd('\n').Should().Be(document.Outline.ToJson(document.Pages.Labels).ReplaceLineEndings("\n").TrimEnd('\n'), file);
        piped.Output.Should().Be(File.ReadAllText(exported), file);

        if (!Corpus.Get(file).Expect.CatalogRecoverable)
        {
            import.ExitCode.Should().Be(ToolExitCode.Unreadable, file);
            import.Error.Should().Contain("The document has no catalog, which holds its outline", file);
            File.Exists(output).Should().BeFalse(file);
            return;
        }

        import.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {import.Error}");
        using var saved = JsonDocument.Parse(import.Output);
        Evaluate(OutlineSchema.Value, saved, file);
        using var edited = new PdfReader().Open(output);
        edited.Outline.Count.Should().Be(document.Outline.Count, file);
        edited.Outline.Depth.Should().Be(document.Outline.Depth, file);
    }

    [Theory]
    [InlineData("vendor/us-federal/distiller6-cdc-west-nile-chinese-traditional.pdf", "count=3")]
    [InlineData("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", "labels")]
    [InlineData("vendor/us-federal/distiller6-cdc-west-nile-chinese-traditional.pdf", "ranges=1-2;z")]
    [InlineData("documents/signed/pyhanko-contract-fr-signed.pdf", "ranges=1-2;z")]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf", "outline")]
    [InlineData("vendor/us-federal/distiller6-cdc-west-nile-chinese-traditional.pdf", "size=100KB")]
    [InlineData("documents/scan/qpdf-scan-batch-blank-separators.pdf", "blank")]
    public void Split_matches_the_api(string file, string by)
    {
        using var directory = new TempDirectory();
        var path = Corpus.PathOf(file);
        var folder = Path.Combine(directory.Path, "parts");

        var run = ToolRun.Of("split", path, "--by", by, "-o", folder, "--json");
        var dry = ToolRun.Of("split", path, "--by", by, "--dry-run", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        var splitter = new PdfSplitter(options => _ = by switch
        {
            "count=3" => options.SplitByPageCount(3),
            "labels" => options.SplitByLabels(),
            "outline" => options.SplitByOutline(),
            "blank" => options.SplitBySeparator(),
            "size=100KB" => options.SplitBySize(100_000),
            _ => options.SplitByRanges("1-2", "z"),
        });
        using var document = new PdfReader().Open(path);
        var plan = splitter.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var written = new Dictionary<string, MemoryStream>();
        splitter.Write(plan, PdfSplitOutput.To(part => written[part.FileName] = new MemoryStream()), cancellationToken: TestContext.Current.CancellationToken);
        Directory.GetFiles(folder).Select(Path.GetFileName).Should().BeEquivalentTo(written.Keys);

        foreach (var (name, stream) in written)
        {
            File.ReadAllBytes(Path.Combine(folder, name)).AsSpan().SequenceEqual(stream.ToArray()).Should().BeTrue("the tool writes what the splitter writes");
        }

        using var json = JsonDocument.Parse(run.Output);
        Evaluate(SplitSchema.Value, json, by);
        json.RootElement.GetProperty("parts").EnumerateArray().Select(part => part.GetProperty("file").GetString()).Should().Equal(plan.Parts.Select(part => part.FileName));
        using var planned = JsonDocument.Parse(dry.Output);
        Evaluate(SplitSchema.Value, planned, "a dry run");
        planned.RootElement.GetProperty("dryRun").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData]
    [InlineData("--title-field", "Numero")]
    [InlineData("--make-image-pages")]
    [InlineData("--keep-cover-pages")]
    [InlineData("--no-limits")]
    public void Unpack_matches_the_api(params string[] arguments)
    {
        using var directory = new TempDirectory();
        var path = Corpus.PathOf("documents/contract/qpdf-portfolio-fr-folders.pdf");
        var output = Path.Combine(directory.Path, "volume.pdf");

        var run = ToolRun.Of(["unpack", path, "-o", output, .. arguments, "--json"]);
        var dry = ToolRun.Of(["unpack", path, "--dry-run", .. arguments, "--json"]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        var unpacker = new PdfUnpacker(options => _ = arguments switch
        {
            ["--title-field", var field] => options.TitleFrom(field),
            ["--make-image-pages"] => options.MakeImagePages(),
            ["--keep-cover-pages"] => options.KeepCoverPages(),
            _ => options,
        });
        using var document = new PdfReader().Open(path);
        using var plan = unpacker.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var written = new MemoryStream();
        var report = unpacker.Write(plan, written, cancellationToken: TestContext.Current.CancellationToken);
        File.ReadAllBytes(output).AsSpan().SequenceEqual(written.ToArray()).Should().BeTrue("the tool writes what the unpacker writes");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(UnpackSchema.Value, json, string.Join(' ', arguments));
        using var worded = JsonDocument.Parse(run.Output.Replace("--keep-cover-pages keeps them.", "PdfCoverPagePolicy.Keep keeps them.", StringComparison.Ordinal));
        Reported(worded, report);
        json.RootElement.GetProperty("members").EnumerateArray().Select(member => member.GetProperty("title").GetString()).Should().Equal(plan.Members.Select(member => member.Title));
        using var planned = JsonDocument.Parse(dry.Output);
        Evaluate(UnpackSchema.Value, planned, "a dry run");
        ToolRun.Compact(planned.RootElement.GetProperty("members")).Should().Be(ToolRun.Compact(json.RootElement.GetProperty("members")));
    }

    [Theory]
    [MemberData(nameof(CarryingDocuments))]
    public void Attachments_lists_extracts_and_removes_the_files_of_every_document_that_carries_some(string file)
    {
        using var directory = new TempDirectory();
        var path = Corpus.PathOf(file);
        var extracted = Path.Combine(directory.Path, "files");
        var output = Path.Combine(directory.Path, "removed.pdf");

        var list = ToolRun.Of("attachments", path, "list", "--json");
        var extract = ToolRun.Of("attachments", path, "extract", "-o", extracted, "--json");
        var remove = ToolRun.Of("attachments", path, "remove", "1", "-o", output, "--allow-invalidating-signatures", "--json");

        using var document = new PdfReader().Open(path);
        var attachments = document.Attachments.ToList();

        list.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {list.Error}");
        using var listed = JsonDocument.Parse(list.Output);
        Evaluate(AttachmentsSchema.Value, listed, file);
        listed.RootElement.GetProperty("attachments").GetArrayLength().Should().Be(attachments.Count, file);

        extract.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {extract.Error}");
        using var written = JsonDocument.Parse(extract.Output);
        Evaluate(AttachmentsSchema.Value, written, file);

        foreach (var entry in written.RootElement.GetProperty("files").EnumerateArray())
        {
            using var expected = new MemoryStream();

            using (var read = attachments[entry.GetProperty("number").GetInt32() - 1].OpenRead())
            {
                read.CopyTo(expected);
            }

            File.ReadAllBytes(Path.Combine(extracted, entry.GetProperty("writtenAs").GetString()!)).Should().Equal(expected.ToArray(), file);
        }

        // PDF/A-4f asks its name dictionary for embedded files (ISO 19005-4, 6.9): the last file it lists is refused, not
        // removed, so that the metadata never claims a conformance the document lost.
        if (attachments[0] is { Level: PdfAttachmentLevel.Document, Key: not null }
            && attachments.Count(attachment => attachment is { Level: PdfAttachmentLevel.Document, Key: not null }) == 1
            && ConformanceClaims.Read(document.Catalog!) is { PdfAPart: 4, PdfAConformance: "F" })
        {
            remove.ExitCode.Should().Be(ToolExitCode.Refused, $"{file}: {remove.Error}");
            remove.Error.Should().Contain("The document claims PDF/A-4f", file);
            File.Exists(output).Should().BeFalse(file);
            return;
        }

        remove.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {remove.Error}");
        using var removed = JsonDocument.Parse(remove.Output);
        Evaluate(AttachmentsSchema.Value, removed, file);

        using var edited = new PdfReader().Open(output);
        edited.Attachments.Count.Should().Be(attachments.Count - 1, file);
    }

    [Theory]
    [MemberData(nameof(WritableDocuments))]
    public void Fonts_lists_the_fonts_of_every_document_it_can_read(string file)
    {
        var run = ToolRun.Of("fonts", Corpus.PathOf(file), "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, $"{file}: {run.Error}");
        using var json = JsonDocument.Parse(run.Output);
        Evaluate(FontsSchema.Value, json, file);
        var fonts = json.RootElement.GetProperty("fonts").EnumerateArray().ToList();
        json.RootElement.GetProperty("notEmbedded").GetInt32().Should().Be(fonts.Count(font => !font.GetProperty("embedded").GetBoolean()), file);
    }

    [Theory]
    [InlineData("adpdf-annotations-1.json", AnnotationsCommand.SchemaUri)]
    [InlineData("adpdf-attachments-1.json", AttachmentsCommand.SchemaUri)]
    [InlineData("adpdf-barcode-1.json", BarcodeCommand.SchemaUri)]
    [InlineData("adpdf-collate-1.json", CollateCommand.SchemaUri)]
    [InlineData("adpdf-fonts-1.json", FontsCommand.SchemaUri)]
    [InlineData("adpdf-images-1.json", ImagesCommand.SchemaUri)]
    [InlineData("adpdf-impose-1.json", ImposeCommand.SchemaUri)]
    [InlineData("adpdf-flatten-1.json", FlattenCommand.SchemaUri)]
    [InlineData("adpdf-layers-1.json", LayersCommand.SchemaUri)]
    [InlineData("adpdf-normalize-1.json", NormalizeCommand.SchemaUri)]
    [InlineData("adpdf-stamp-1.json", StampCommand.SchemaUri)]
    [InlineData("adpdf-stamp-plan-1.json", StampPlan.SchemaUri)]
    [InlineData("adpdf-qrbill-1.json", QrBillCommand.SchemaUri)]
    [InlineData("adpdf-qrbill-bill-1.json", QrBillFile.SchemaUri)]
    [InlineData("adpdf-outline-1.json", OutlineCommand.SchemaUri)]
    [InlineData("adpdf-split-1.json", SplitCommand.SchemaUri)]
    [InlineData("adpdf-unpack-1.json", UnpackCommand.SchemaUri)]
    [InlineData("adpdf-info-1.json", InfoCommand.SchemaUri)]
    [InlineData("adpdf-repair-1.json", RepairCommand.SchemaUri)]
    [InlineData("adpdf-pages-1.json", PagesCommand.SchemaUri)]
    [InlineData("adpdf-merge-1.json", MergeCommand.SchemaUri)]
    [InlineData("adpdf-merge-plan-1.json", MergePlan.SchemaUri)]
    public void The_schemas_are_draft_2020_12_schemas_published_where_the_json_says(string name, string uri)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(SchemaPath(name)));

        MetaSchemas.Draft202012.Evaluate(schema.RootElement).IsValid.Should().BeTrue("the schema is a draft 2020-12 schema");
        schema.RootElement.GetProperty("$id").GetString().Should().Be(uri);
    }

    /// <summary>Writes <paramref name="parts"/> with the assembly service, and holds <paramref name="output"/> to its bytes.</summary>
    private static PdfOperationReport Written(IReadOnlyList<PdfAssemblyPart> parts, PdfAssemblyOptions options, string output)
    {
        var assembler = new PdfAssembler(options);
        var written = new MemoryStream();
        var report = assembler.Write(assembler.Analyze(parts, cancellationToken: TestContext.Current.CancellationToken), written);
        File.ReadAllBytes(output).AsSpan().SequenceEqual(written.ToArray()).Should().BeTrue("the tool writes what the assembly service writes");
        return report;
    }

    private static void Reported(JsonDocument json, PdfOperationReport report)
    {
        // The tool leaves out the library's policy that let a certification be voided: its user gave an option.
        using var expected = JsonDocument.Parse(report.ToJson().Replace(", as PdfCertifiedPartPolicy.Insist allowed", string.Empty, StringComparison.Ordinal));
        ToolRun.Compact(json.RootElement.GetProperty("report")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("entries")), "the JSON lists the service's report");
        ToolRun.Compact(json.RootElement.GetProperty("diagnostics")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("diagnostics")), "the JSON lists the service's diagnostics");
        json.RootElement.GetProperty("suppressedDiagnostics").GetInt32().Should().Be(report.SuppressedCount);
    }

    internal static void Evaluate(JsonSchema schema, JsonDocument json, string name)
    {
        var results = schema.Evaluate(json.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        results.IsValid.Should().BeTrue($"{name}: " + string.Join("; ", (results.Details ?? []).Where(detail => detail.Errors is not null).SelectMany(detail => detail.Errors!.Select(error => $"{detail.InstanceLocation}: {error.Value}"))));
    }

    private static JsonSchema LoadSchema(string name) => JsonSchema.FromText(File.ReadAllText(SchemaPath(name)));

    private static string SchemaPath(string name) => Path.Combine(Corpus.Root, "..", "..", "docs", "website", "static", "schemas", name);
}
