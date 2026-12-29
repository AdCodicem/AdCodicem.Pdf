using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M09's twelfth slice held to qpdf and poppler: every committed document laid on sheets gives a file qpdf's <c>--check</c> finds no
/// more fault with than the original, and pdftotext reads each sheet of the acceptance's documents as its pages, in imposition order.
/// </summary>
/// <remarks>The sheets are written first, then judged in one run of the container, as <see cref="PageCopyRefereeTests"/> does.</remarks>
[Collection(RefereeCollection.Name)]
public class ImpositionRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private const string Check = """
        while IFS='|' read -r name original sheets; do
          qpdf --check "$original" > /dev/null 2>&1; oc=$?
          qpdf --check "$sheets" > /tmp/check.txt 2>&1; sc=$?
          echo "$name|$oc|$sc|$(grep -v '^checking' /tmp/check.txt | head -n 1)"
        done < "$1"
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("documents/report/chromium-report-fr.pdf", "two")]
    [InlineData("vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf", "four")]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", "booklet")]
    public async Task Pdftotext_reads_each_sheet_as_its_pages_in_imposition_order(string file, string layout)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var sheets = output.PathOf($"imposed-{layout}.pdf");
        var plan = Impose(file, sheets, options => _ = layout switch
        {
            "two" => options.AsGrid(2, 1),
            "four" => options.AsGrid(2, 2).OnSheets(PdfPageSize.A4),
            _ => options.AsBooklet(),
        });

        // In the order the content draws it: a sheet draws its cells in theirs.
        var pages = await TextAsync(RefereeContainer.PathInContainer(file));
        var read = await TextAsync(referee.Map(sheets));

        read.Should().HaveCount(plan.Sheets.Count);
        pages.Should().Contain(text => text.Length > 0);

        for (var i = 0; i < read.Length; i++)
        {
            read[i].Should().Be(string.Concat(plan.Sheets[i].Cells.OfType<PdfImposedPage>().Select(cell => pages[cell.Page.Value])), $"sheet {i} holds its pages in order");
        }
    }

    [Fact]
    public async Task Qpdf_finds_no_more_fault_with_the_sheets_of_a_document_than_with_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var list = new StringBuilder();
        var count = 0;

        foreach (var file in Corpus.PathsWhere(document =>
                     document.Origin != "remote" && document.Expect.Pages is > 0 && document.Expect.CatalogRecoverable && !document.Expect.Encrypted))
        {
            var sheets = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"imposed-{file.Replace('/', '_')}"));
            _ = Impose(file, sheets, options => options.AsBooklet().DrawBorders().SaveWith(save => save.AllowInvalidatingSignatures()));
            list.Append(file).Append('|').Append(RefereeContainer.PathInContainer(file)).Append('|').Append(referee.Map(sheets)).Append('\n');
            count++;
        }

        var listed = output.PathOf("imposed-list.txt");
        await File.WriteAllTextAsync(listed, list.ToString(), Token);
        var (exitCode, stdout, stderr) = await referee.RunAsync("sh", "-c", Check, "judge", referee.Map(listed));
        exitCode.Should().Be(0, stderr);

        var judged = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('|', 4)).ToArray();
        judged.Should().HaveCount(count, "every document is judged");
        judged.Where(line => Rank(line[2]) > Rank(line[1])).Select(line => $"{line[0]}: qpdf --check exits {line[2]} on the sheets, {line[1]} on the original: {line[3]}").Should().BeEmpty();
    }

    /// <summary>Lays <paramref name="file"/> on sheets written to <paramref name="path"/>.</summary>
    internal static IPdfImpositionPlan Impose(string file, string path, Action<PdfImpositionOptionsBuilder> configure)
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: Token);
        var imposer = new PdfImposer(configure);
        var plan = imposer.Analyze(document, cancellationToken: Token);
        using var stream = File.Create(path);
        _ = imposer.Write(plan, stream, cancellationToken: Token);
        return plan;
    }

    /// <summary>qpdf's exit codes, from the best: 0 for no fault, 3 for warnings, 2 for errors.</summary>
    private static int Rank(string exitCode) => exitCode switch
    {
        "0" => 0,
        "3" => 1,
        _ => 2,
    };

    /// <summary>Gives each page's text, in the order its content draws it, without the space between its words.</summary>
    private async Task<string[]> TextAsync(string path)
    {
        var (exitCode, stdout, stderr) = await referee.RunAsync("pdftotext", "-raw", "-enc", "UTF-8", path, "-");
        exitCode.Should().Be(0, stderr);
        return [.. stdout.Split('\f')[..^1].Select(page => string.Concat(page.Where(character => !char.IsWhiteSpace(character))))];
    }
}
