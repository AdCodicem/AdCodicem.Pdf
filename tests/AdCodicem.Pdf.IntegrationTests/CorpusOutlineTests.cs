using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M07's outline put back (#1115), held to pdf.js (<c>getOutline</c>): the outline of every committed document, through JSON
/// and onto a copy without one, and an outline a caller made, in a document and in an assembly.
/// </summary>
/// <remarks>
/// <c>handwritten-cyclic-toc.pdf</c> loops through its pages' links, not through its outline: an outline that loops is
/// hand-made, in <c>OutlineTests</c>.
/// </remarks>
[Collection(PdfJsRefereeCollection.Name)]
public class CorpusOutlineTests(PdfJsRefereeContainer referee, RefereeOutput output)
{
    /// <summary>What pdf.js does not open: a page written as a stream, and a table that disagrees with an object's generation.</summary>
    private static readonly string[] Refused = ["handwritten-dict-is-stream.pdf", "groff-distiller405-mac-usgs-gps-noise-spectra.pdf"];

    private readonly PdfJsReferee _pdfjs = new(referee);

    [Fact]
    public async Task Outlines_round_trip_through_json()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var paths = new List<string>();

        foreach (var file in Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Origin != "remote" && !document.File.Contains("/damaged/", StringComparison.Ordinal)
            && !Refused.Contains(Path.GetFileName(document.File))))
        {
            using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            var outline = document.Outline;

            if (outline.Count == 0)
            {
                continue;
            }

            var json = Encoding.UTF8.GetBytes(outline.ToJson(document.Pages.Labels));
            document.SetOutline(PdfOutline.Empty);
            var number = paths.Count / 3;
            var stripped = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"outline-{number}-stripped.pdf"));
            await document.SaveAsync(stripped, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
            paths.Add(Corpus.PathOf(file));

            foreach (var mode in (PdfSaveMode[])[PdfSaveMode.FullRewrite, PdfSaveMode.Incremental])
            {
                using var copy = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(stripped, cancellationToken: TestContext.Current.CancellationToken);
                copy.Outline.Should().Be(PdfOutline.Empty);
                copy.SetOutline(PdfOutline.FromJson(json, out _));
                paths.Add(output.PathOf(string.Create(CultureInfo.InvariantCulture, $"outline-{number}-{mode}.pdf")));
                await copy.SaveAsync(paths[^1], new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
            }
        }

        var answers = await _pdfjs.AnswerAsync("outline", [.. paths]);
        var faults = new List<string>();

        for (var at = 0; at < paths.Count; at++)
        {
            var (original, read) = (Listed(answers[at - (at % 3)]), Listed(answers[at]));

            for (var item = 0; item < Math.Max(original.Count, read.Count); item++)
            {
                var (theirs, ours) = (original.ElementAtOrDefault(item), read.ElementAtOrDefault(item));

                // The page this item names is none the page tree lists, which pdf.js opens at the first page.
                if (theirs != ours && (Path.GetFileName(paths[at - (at % 3)]), item) != ("handwritten-cyclic-toc.pdf", 2))
                {
                    faults.Add(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(paths[at - (at % 3)])}, {Path.GetFileName(paths[at])}, item {item}: {theirs} became {ours}"));
                }
            }
        }

        faults.Should().BeEmpty();
        paths.Count.Should().BeGreaterThan(15, "the corpus holds outlines of several producers");
        paths.Select(Path.GetFileName).Should().Contain(["handwritten-utf16le-strings.pdf", "handwritten-cyclic-toc.pdf"]);
    }

    [Fact]
    public async Task An_outline_a_caller_made_is_shown_as_it_says()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var outline = new PdfOutline(
        [
            new PdfOutlineItem("Open é") { IsOpen = true, Children = [new PdfOutlineItem("Смета", PdfOutlineTarget.ToPage((PdfPageIndex)1)) { IsBold = true }] },
            new PdfOutlineItem("Closed") { Children = [new PdfOutlineItem("Rectangle", PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.FitR, Left = 1, Bottom = 2.5, Right = 3, Top = 4 })) { IsItalic = true }] },
            new PdfOutlineItem("Color", PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.XYZ, Top = 700 })) { Color = new PdfRgbColor(1, 0.2, 0) },
            new PdfOutlineItem("Site", PdfOutlineTarget.ToUri("https://example.org/a%20b")),
            new PdfOutlineItem("File", PdfOutlineTarget.ToRemote("b.pdf", new PdfDestination((PdfPageIndex)2))),
        ]);
        string[] expected =
        [
            "0 Open é: page , [], color 0 0 0, open, uri ",
            "1 Смета: page 1, Fit[], color 0 0 0, bold, uri ",
            "0 Closed: page , [], color 0 0 0, uri ",
            "1 Rectangle: page 0, FitR[1,2.5,3,4], color 0 0 0, italic, uri ",
            "0 Color: page 1, XYZ[null,700,null], color 255 51 0, uri ",
            "0 Site: page , [], color 0 0 0, uri https://example.org/a%20b",
            "0 File: page , [], color 0 0 0, uri b.pdf#[2,{\"name\":\"Fit\"}]",
        ];
        var source = Corpus.PathOf("documents/contract/chromium-contract-fr.pdf");
        using var document = new PdfReader().Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { Outline = outline });
        string[] paths = [output.PathOf("outline-made-full.pdf"), output.PathOf("outline-made-incremental.pdf"), output.PathOf("outline-made-assembly.pdf")];

        await using (var assembly = File.Create(paths[2]))
        {
            var plan = assembler.Analyze([PdfAssemblyPart.FromDocument(document), PdfAssemblyPart.FromDocument(document)], cancellationToken: TestContext.Current.CancellationToken);
            _ = await assembler.WriteAsync(plan, assembly, cancellationToken: TestContext.Current.CancellationToken);
        }

        document.SetOutline(outline);
        await document.SaveAsync(paths[0], new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite }, cancellationToken: TestContext.Current.CancellationToken);
        await document.SaveAsync(paths[1], new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);

        foreach (var answer in await _pdfjs.AnswerAsync("outline", paths))
        {
            Listed(answer).Should().Equal(expected);
        }
    }

    /// <summary>
    /// Gives the operands of an item's place. A zoom of 0 keeps the viewer's as null does (ISO 32000-1, 12.3.2.2, Table 151): a
    /// file says it either way, and we write null.
    /// </summary>
    private static string Operands(JsonElement item)
    {
        var operands = item.GetProperty("operands");

        return item.GetProperty("fit").GetString() == "XYZ" && operands.GetArrayLength() == 3 && operands[2].ValueKind == JsonValueKind.Number && operands[2].GetDouble() == 0
            ? $"[{operands[0].GetRawText()},{operands[1].GetRawText()},null]"
            : operands.GetRawText();
    }

    /// <summary>Gives each item pdf.js lists as a line that says all it shows of it.</summary>
    private static List<string> Listed(JsonElement answer)
    {
        var listed = new List<string>();

        foreach (var item in answer.GetProperty("outline").EnumerateArray())
        {
            var shown = new StringBuilder();
            _ = shown.Append(CultureInfo.InvariantCulture, $"{item.GetProperty("depth")} {item.GetProperty("title").GetString()}: page {item.GetProperty("page")}, {item.GetProperty("fit").GetString()}{Operands(item)}");
            _ = shown.Append(CultureInfo.InvariantCulture, $", color {string.Join(' ', item.GetProperty("color").EnumerateArray())}");

            foreach (var look in (string[])["bold", "italic", "open"])
            {
                _ = item.GetProperty(look).ValueKind == JsonValueKind.True ? shown.Append(", ").Append(look) : shown;
            }

            listed.Add(shown.Append(", uri ").Append(item.GetProperty("uri").GetString()).ToString());
        }

        return listed;
    }
}
