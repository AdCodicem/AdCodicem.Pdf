using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The parts of a PDF/UA-2 document held to veraPDF's profile of it: a link from one page to the other opens the other's file
/// once split, by a destination made there. The profile asks nothing of that destination, which nothing in its file uses: that it
/// names an element (#1161) is <c>SplitPdfUA2Tests</c>'s to hold, and that it breaks no other rule this one's.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class SplitVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    [Fact]
    public async Task The_parts_of_a_PDF_UA_2_document_whose_pages_link_to_each_other_keep_its_claim()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var whole = output.PathOf("ua2-whole.pdf");
        var file = PdfUA2Document.Build();
        await File.WriteAllBytesAsync(whole, file, TestContext.Current.CancellationToken);
        var parts = new List<string>();

        using (var document = new PdfReader().Open(file, cancellationToken: TestContext.Current.CancellationToken))
        {
            var splitter = new PdfSplitter();
            var result = splitter.Write(
                splitter.Analyze(document, cancellationToken: TestContext.Current.CancellationToken),
                PdfSplitOutput.To(part =>
                {
                    parts.Add(output.PathOf($"ua2-part-{part.Index}.pdf"));
                    return File.Create(parts[^1]);
                }),
                cancellationToken: TestContext.Current.CancellationToken);
            result.Parts[0].Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkMadeRemote);
        }

        (await _veraPdf.FailedUaRulesAsync(whole, part: 2)).Should().BeEmpty("the document keeps its claim before it is split");

        foreach (var part in parts)
        {
            (await _veraPdf.FailedUaRulesAsync(part, part: 2)).Should().BeEmpty();
        }
    }
}
