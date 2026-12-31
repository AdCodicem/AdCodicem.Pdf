using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's open action (#1032) held to pdf.js: where the library reads a document opening — its destination's page, fit and
/// numbers — is where <c>getOpenAction</c> and <c>getPageIndex</c> open it, for the corpus's documents, for hand-made ones
/// that give every fit, and for volumes the assembler wrote, the base's open action following its page or the caller's set;
/// and a destination ISO 32000 does not define, which neither opens at.
/// </summary>
/// <remarks>pdf.js reads an explicit destination alone, as ISO 32000 writes one: a named one, which the library looks up, it leaves.</remarks>
[Collection(PdfJsRefereeCollection.Name)]
public class OpenActionPdfJsRefereeTests(PdfJsRefereeContainer referee, RefereeOutput output)
{
    private readonly PdfJsReferee _pdfjs = new(referee);

    /// <summary>The corpus's documents that open at a destination pdf.js reads, one per producer at least.</summary>
    private static readonly string[] Opening =
    [
        "documents/report/libreoffice-report-fr.pdf",
        "documents/archival/libreoffice-report-pdfa2b.pdf",
        "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf",
        "vendor/fr-licence-ouverte/livecycle-es9-cerfa-14880-xfa-form.pdf",
        "vendor/opf-format-corpus/pdfmaker5-distiller5-va-select-agents.pdf",
        "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf",
        "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf",
        "vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf",
    ];

    [Fact]
    public async Task Pdfjs_opens_each_document_where_the_library_reads_it_opening()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] destinations =
        [
            "[4 0 R /XYZ 10 700 1.5]", "[5 0 R /XYZ null 500 null]", "[4 0 R /Fit]", "[5 0 R /FitH 620]", "[5 0 R /FitBH 620]",
            "[4 0 R /FitV 15]", "[4 0 R /FitBV 15]", "[5 0 R /FitR 1 2 30 40]", "[4 0 R /FitB]", "[2 /Fit]",
            "<< /S /GoTo /D [5 0 R /FitH 300] >>",

            // Neither opens at these: a reference that lost its R, operands its fit does not take, a fit ISO 32000 lacks.
            "[4 0 /XYZ 1 2 3]", "[4 0 R /XYZ 1 2 3 4]", "[4 0 R /Fit 1]", "[4 0 R /FitR 1 null 3 4]", "[4 0 R /Zoomed]",
            "[4 0 R (XYZ) 1 2 3]", "[4 0 R /XYZ (1) 2 3]",

            // An action that opens at no destination, which both read.
            "<< /S /Named /N /Print >>",
        ];
        var paths = new List<string>(Opening);
        var expected = new List<PdfOpenAction?>();

        foreach (var file in Opening)
        {
            using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            expected.Add(document.OpenAction);
        }

        for (var index = 0; index < destinations.Length; index++)
        {
            var bytes = Opened(destinations[index]);
            var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"open-action-pdfjs-{index}.pdf"));
            await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
            paths.Add(path);
            using var document = new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken);
            expected.Add(document.OpenAction);
        }

        var answers = await _pdfjs.AnswerAsync("openaction", [.. paths]);

        for (var index = 0; index < paths.Count; index++)
        {
            Opens(answers[index], expected[index], paths[index]);
        }
    }

    [Fact]
    public async Task Pdfjs_opens_a_volume_at_the_base_s_page_or_where_the_caller_says()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Base = "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf";
        const string Other = "documents/report/libreoffice-report-fr.pdf";
        PdfOpenAction[] given =
        [
            new(new PdfDestination((PdfPageIndex)3) { Fit = PdfDestinationFit.FitH, Top = 612.5 }),
            new(new PdfDestination((PdfPageIndex)4) { Fit = PdfDestinationFit.XYZ, Left = 20, Zoom = (PdfMagnification)2 }),
            new(new PdfDestination((PdfPageIndex)2) { Fit = PdfDestinationFit.FitR, Left = 10, Bottom = 20, Right = 300, Top = 400 }),
        ];
        var paths = new List<string>();
        var expected = new List<PdfOpenAction?>();

        // The base takes its pages backwards: its open action at its first page follows that page to the volume's second.
        var options = new List<PdfAssemblyOptions> { PdfAssemblyOptions.Default };
        options.AddRange(given.Select(action => new PdfAssemblyOptions { OpenAction = action }));

        for (var index = 0; index < options.Count; index++)
        {
            var assembler = new PdfAssembler(options[index] with { ReaderOptions = CorpusOptions.For(Corpus.Get(Base)) });
            var plan = assembler.Analyze(
            [
                PdfAssemblyPart.FromFile(Corpus.PathOf(Base), new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1), PdfPageRange.Of((PdfPageIndex)0)] }),
                PdfAssemblyPart.FromFile(Corpus.PathOf(Other)),
            ],
            cancellationToken: TestContext.Current.CancellationToken);
            var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"open-action-pdfjs-volume-{index}.pdf"));

            await using (var stream = File.Create(path))
            {
                _ = assembler.Write(plan, stream, cancellationToken: TestContext.Current.CancellationToken);
            }

            using var volume = new PdfReader().Open(path, cancellationToken: TestContext.Current.CancellationToken);
            expected.Add(volume.OpenAction);
            paths.Add(path);
        }

        expected[0]!.Destination!.Page.Should().Be((PdfPageIndex)1, "the base's first page is the volume's second");

        for (var index = 0; index < given.Length; index++)
        {
            expected[index + 1].Should().BeEquivalentTo(given[index], "the volume reads back as the caller set it");
        }

        var answers = await _pdfjs.AnswerAsync("openaction", [.. paths]);

        for (var index = 0; index < paths.Count; index++)
        {
            Opens(answers[index], expected[index], paths[index]);
        }
    }

    /// <summary>
    /// Asserts that pdf.js opens <paramref name="path"/> at the page, with the fit and numbers, of <paramref name="expected"/>;
    /// or at none, running the named action the library reads, where the library reads no destination.
    /// </summary>
    private static void Opens(JsonElement answer, PdfOpenAction? expected, string path)
    {
        if (expected?.Destination is not { } destination)
        {
            answer.GetProperty("page").ValueKind.Should().Be(JsonValueKind.Null, $"{path} opens at no destination");
            var named = expected?.ActionType == PdfName.Get("Named") ? expected.Action!.GetName(PdfName.Get("N"))?.Value : null;
            (answer.GetProperty("action").ValueKind == JsonValueKind.Null ? null : answer.GetProperty("action").GetString()).Should().Be(named, path);
            return;
        }

        answer.GetProperty("page").GetInt32().Should().Be((int)destination.Page, path);
        answer.GetProperty("fit").GetString().Should().Be(destination.Fit.Value, path);

        var written = OpenActionReader.Written(destination, PdfInteger.Create(0));
        var operands = answer.GetProperty("operands").EnumerateArray().Select(value => value.ValueKind == JsonValueKind.Null ? (double?)null : value.GetDouble()).ToList();
        // The magnification of 0 a file writes to keep the viewer's is read as none.
        var isMagnified = (written[1].Resolve() as PdfName)?.Value == "XYZ" ? 2 : -1;
        operands.Select((value, at) => at == isMagnified && value == 0 ? null : value).Should().Equal([.. written.Skip(2).Select(value => value.AsNumber())], path);
    }

    /// <summary>A document of three pages whose catalog opens as <paramref name="openAction"/> says.</summary>
    private static byte[] Opened(string openAction) => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OpenAction {openAction} >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 612 792] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(5, "<< /Type /Page /Parent 2 0 R >>")
        .BuildClassic(rootNumber: 1);
}
