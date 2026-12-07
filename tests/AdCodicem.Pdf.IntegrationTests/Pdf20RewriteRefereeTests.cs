using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every committed document rewritten in PDF 2.0, its metadata carried into XMP, to <c>qpdf --check</c>, running in a
/// container: it reads the file written no worse than the original and finds no fault in its structure (M03, slice 8).
/// </summary>
[Collection(RefereeCollection.Name)]
public class Pdf20RewriteRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> RewritableDocuments => RewriteRefereeTests.RewritableDocuments;

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public async Task Qpdf_checks_a_document_rewritten_in_pdf_2_0_as_it_checks_the_original(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = output.PathOf($"pdf20-check-{file.Replace('/', '_')}");

        using (var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(Corpus.Get(file)), cancellationToken: TestContext.Current.CancellationToken))
        {
            _ = document.Save(written, new PdfSaveOptions { Version = PdfOutputVersion.Pdf20, AllowInvalidatingSignatures = true }, cancellationToken: TestContext.Current.CancellationToken);
        }

        var path = referee.Map(written);
        var (originalCheck, originalOut, originalErr) = await referee.RunAsync("qpdf", "--check", RefereeContainer.PathInContainer(file));
        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", path);
        var said = string.Join('\n', (stdout + stderr).Split('\n').Where(line => !line.StartsWith("checking ", StringComparison.Ordinal))).Replace(path, "the file", StringComparison.Ordinal);

        RewriteRefereeTests.Rank(check).Should().BeLessThanOrEqualTo(RewriteRefereeTests.Rank(originalCheck), $"qpdf reads {file} rewritten in 2.0 no worse than the original:\n{said}");
        RewriteRefereeTests.Warnings(said).Should().BeLessThanOrEqualTo(RewriteRefereeTests.Warnings(originalOut + originalErr), $"qpdf finds no more fault with {file} rewritten in 2.0:\n{said}");
        RewriteRefereeTests.StructuralComplaint().IsMatch(said).Should().BeFalse($"qpdf reads the table and trailer of {file} rewritten in 2.0 as written:\n{said}");
        said.Should().Contain("PDF Version: 2.0");
    }
}
