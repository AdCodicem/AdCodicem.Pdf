using AdCodicem.Pdf.Html;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// HTML documents of the corpus rendered as PDF and drawn as the images of <c>tests/visual</c> approved for them, and nothing approved that no document is
/// held to.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class VisualReferenceTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>
    /// The sources of <c>tests/corpus/sources</c> held to references, all drawn in one run of the container: one is added here, without its extension. What
    /// Chromium and LibreOffice made of the same source is shown beside it.
    /// </summary>
    private static readonly (string Source, string? Chromium, string? LibreOffice)[] Sources =
    [
        ("invoice-fr", "documents/invoice/chromium-invoice-fr.pdf", "documents/invoice/libreoffice-invoice-fr.pdf"),
        ("contract-fr", "documents/contract/chromium-contract-fr.pdf", null),
        ("report-fr", "documents/report/chromium-report-fr.pdf", "documents/report/libreoffice-report-fr.pdf"),
    ];

    [Fact]
    public async Task Each_document_is_drawn_as_it_was_approved()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var token = TestContext.Current.CancellationToken;
        var documents = new List<VisualDocument>();

        foreach (var (source, chromium, libreOffice) in Sources)
        {
            using var file = new MemoryStream();
            _ = await new PdfRenderer().RenderAsync(HtmlSource.FromFile(Path.Combine(Corpus.Root, "sources", $"{source}.html")), file, cancellationToken: token);
            documents.Add(new VisualDocument(source, file.ToArray()) { Chromium = chromium, LibreOffice = libreOffice });
        }

        var faults = await VisualReferee.OfRepository(referee, output).CompareAsync(documents, token);

        faults.Should().BeEmpty(
            $"each page is drawn as tests/visual holds it: look at artifacts/visual, a CI artifact, and where the change is meant run this class with {VisualReferee.ApproveVariable} and say why in APPROVALS.md");
    }

    [Fact]
    public void Each_directory_of_references_is_a_document_s_whose_pages_follow_one_another_and_whose_approval_is_written()
    {
        var names = Sources.Select(document => document.Source).ToList();
        var sections = File.ReadAllText(Path.Combine(VisualReferee.Approved, "APPROVALS.md")).ReplaceLineEndings("\n").Split("\n## ")[1..]
            .Select(section => section.Split('\n', 2))
            .ToDictionary(section => section[0].Trim(), section => section[1].Trim());

        Directory.EnumerateDirectories(VisualReferee.Approved).Select(directory => Path.GetFileName(directory)!).Should().BeEquivalentTo(names);
        sections.Keys.Should().BeEquivalentTo(names);
        sections.Values.Should().NotContain(string.Empty);

        foreach (var name in names)
        {
            var directory = Path.Combine(VisualReferee.Approved, name);
            var pages = VisualReferee.Pages(directory);
            pages.Select(Path.GetFileName).Should().NotBeEmpty().And.Equal(Enumerable.Range(1, pages.Count).Select(page => $"page-{page:D3}.png"));
            Directory.EnumerateFileSystemEntries(directory).Should().HaveCount(pages.Count);
        }
    }
}
