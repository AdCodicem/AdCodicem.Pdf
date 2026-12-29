using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The update that stamps every page of a committed document, compared by pikepdf with the document it came from (M09, slice 1): it
/// frees nothing, and of the objects the document had it changes the pages alone.
/// </summary>
/// <remarks>A document qpdf repairs to read, or whose index it reads otherwise, is no faithful reading, and is not judged.</remarks>
[Collection(PythonRefereeCollection.Name)]
public class PikepdfStampRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>How many documents pikepdf judges at the least: those the committed corpus gives it.</summary>
    private const int JudgedAtLeast = 100;

    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task An_update_that_stamps_changes_the_pages_and_nothing_else()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var judged = 0;

        using (new AssertionScope())
        {
            foreach (var row in StampedOutput.Documents)
            {
                var file = row.Data;
                using var original = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

                if (original.WasRepaired || original.Pages.Any(page => page.Id is null))
                {
                    continue;
                }

                var (path, _) = StampedOutput.Write(output, file, "stamp-pikepdf", PdfSaveMode.Incremental);
                var (differing, freed, hidden, warnings) = await _pikepdf.DifferencesAsync(file, path);

                if (hidden > 0 || warnings.Count > 0)
                {
                    TestContext.Current.SendDiagnosticMessage($"{file}: not judged, {hidden} objects hidden, {string.Join("; ", warnings)}");
                    continue;
                }

                judged++;
                freed.Should().BeEmpty($"the update of {file} frees nothing");

                // The catalog as well where the file needs a version it did not declare.
                var catalog = ((PdfReference)original.Trailer[PdfName.Root]!).Id.Number;
                differing.Where(number => number != catalog && original.Reader.Index.TryGet(number, out _)).Order()
                    .Should().Equal(original.Pages.Select(page => page.Id!.Value.Number).Distinct().Order(), $"the update of {file} changes its pages alone");
            }
        }

        judged.Should().BeGreaterThanOrEqualTo(JudgedAtLeast);
    }
}
