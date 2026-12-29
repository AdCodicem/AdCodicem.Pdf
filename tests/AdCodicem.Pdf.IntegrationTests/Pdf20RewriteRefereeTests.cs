using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every committed document rewritten in PDF 2.0, its metadata carried into XMP, to <c>qpdf --check</c> and to poppler,
/// running in a container: qpdf reads the file written no worse than the original and finds no fault in its structure
/// (M03, slice 8), and poppler counts the same pages and extracts the same text with no more repair (#669). pikepdf's
/// isomorphism over the same output is <see cref="PikepdfRoundTripTests"/>'s.
/// </summary>
[Collection(RefereeCollection.Name)]
public class Pdf20RewriteRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> RewritableDocuments => RewriteRefereeTests.RewritableDocuments;

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public async Task Qpdf_and_poppler_read_a_document_rewritten_in_pdf_2_0_as_they_read_the_original(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Qpdf_and_poppler_read_a_document_rewritten_in_pdf_2_0_as_they_read_the_original)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = output.PathOf($"pdf20-check-{file.Replace('/', '_')}");

        PdfSaveResult result;

        using (var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            result = document.Save(written, new PdfSaveOptions { Version = PdfOutputVersion.Pdf20, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
        }

        if (entry.Expect.PagesLost)
        {
            await RewriteRefereeTests.PagesLostAsync(referee, file, written, result, "rewritten in 2.0");
            return;
        }

        var path = referee.Map(written);
        var (originalCheck, originalOut, originalErr) = await referee.RunAsync("qpdf", "--check", RefereeContainer.PathInContainer(file));
        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", path);
        var said = string.Join('\n', (stdout + stderr).Split('\n').Where(line => !line.StartsWith("checking ", StringComparison.Ordinal))).Replace(path, "the file", StringComparison.Ordinal);

        RewriteRefereeTests.Rank(check).Should().BeLessThanOrEqualTo(RewriteRefereeTests.Rank(originalCheck), $"qpdf reads {file} rewritten in 2.0 no worse than the original:\n{said}");
        RewriteRefereeTests.Warnings(said).Should().BeLessThanOrEqualTo(RewriteRefereeTests.Warnings(originalOut + originalErr), $"qpdf finds no more fault with {file} rewritten in 2.0:\n{said}");
        RewriteRefereeTests.StructuralComplaint().IsMatch(said).Should().BeFalse($"qpdf reads the table and trailer of {file} rewritten in 2.0 as written:\n{said}");
        said.Should().Contain("PDF Version: 2.0");

        await RewriteRefereeTests.PopplerReadsAsItReadsTheOriginalAsync(referee, file, written, "rewritten in 2.0");
    }
}
