using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Each comparison of consecutive revisions held against what pikepdf finds different between their copies, run in a
/// container (M04 slice 4): the objects added or changed and the objects freed.
/// </summary>
/// <remarks>
/// Only revisions a referee can open on its own are compared (<see cref="RevisionCopies"/>), and only pairs whose copies
/// qpdf reads without repair. A pair whose older copy does not index objects written inside it — Word's revision whose
/// cross-reference stream only the next revision's <c>/XRefStm</c> names — is no faithful reading of that revision alone,
/// and is not judged.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class RevisionDiffRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    public static TheoryData<string> CommittedFiles => RevisionCopies.CommittedFiles;

    [Theory]
    [MemberData(nameof(CommittedFiles))]
    public async Task Consecutive_revisions_differ_by_the_objects_pikepdf_finds_different(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var copies = RevisionCopies.Write(output, file, "revision-diff");
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(Corpus.Get(file)), cancellationToken: TestContext.Current.CancellationToken);
        var history = document.GetRevisions(cancellationToken: TestContext.Current.CancellationToken);

        for (var at = 1; at < copies.Count; at++)
        {
            if (copies[at].Index != copies[at - 1].Index + 1)
            {
                continue;
            }

            var (differing, freed, hidden, warnings) = await _pikepdf.DifferencesAsync(copies[at - 1].Path, copies[at].Path);

            if (hidden > 0 || warnings.Count > 0)
            {
                continue;
            }

            var diff = history.Compare(
                history.Revisions[copies[at - 1].Index], history.Revisions[copies[at].Index], cancellationToken: TestContext.Current.CancellationToken);
            diff.Added.Concat(diff.Changed).Select(id => id.Number).Order().Should().Equal(
                differing, $"revisions {copies[at - 1].Index} and {copies[at].Index} of {file} differ by the objects pikepdf finds different");
            diff.Freed.Select(id => id.Number).Should().Equal(freed, $"revision {copies[at].Index} of {file} frees what pikepdf finds freed");
        }
    }
}
