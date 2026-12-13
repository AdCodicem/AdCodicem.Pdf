using AdCodicem.Pdf.Documents;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Each comparison of consecutive revisions held against what pikepdf finds different between their copies, run in a
/// container (M04 slice 4): the objects added or changed and the objects freed.
/// </summary>
/// <remarks>
/// Only revisions a referee can open on its own are compared (<see cref="RevisionCopies"/>), encrypted ones with the
/// password their manifest entry records, and only pairs whose copies qpdf reads without repair. A pair whose older copy does
/// not index objects written inside it — Word's revision whose cross-reference stream only the next revision's
/// <c>/XRefStm</c> names — is no faithful reading of that revision alone, and is not judged. Every committed document is
/// judged in one test: each pair left out is said with its reason, and the pairs judged may not fall under
/// <see cref="JudgedAtLeast"/>.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class RevisionDiffRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>How many pairs of consecutive revisions pikepdf judges at the least: those the committed corpus gives it.</summary>
    private const int JudgedAtLeast = 60;

    private readonly PikepdfReferee _pikepdf = new(referee);

    /// <summary>
    /// The pairs judged in each document of the acceptance conditions' unusual histories: every consecutive pair of its
    /// revisions, but Word's empty update, whose older copy does not index what it writes (CorpusRevisionTests holds it),
    /// the two pairs of the Russian publication around the revision that ends with no <c>startxref</c> of its own, and the
    /// section the chain leaves out of the dual-<c>startxref</c> file, which is no revision.
    /// </summary>
    private static readonly Dictionary<string, int> OfUnusualHistory = new(StringComparer.Ordinal)
    {
        ["vendor/opf-format-corpus/pdfmaker5-distiller5-va-select-agents.pdf"] = 1,
        ["vendor/uk-ogl/pdfmaker25-home-office-eia.pdf"] = 2,
        ["vendor/us-federal/illustrator-irs-pub1-english.pdf"] = 2,
        ["vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf"] = 3,
        ["vendor/us-federal/indesign-irs-pub1-russian.pdf"] = 4,
        ["vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf"] = 3,
        ["documents/invoice/word-invoice-fr.pdf"] = 0,
        ["vendor/uk-ogl/pdfmaker10-word-dh-care-bill-factsheet.pdf"] = 1,
        ["vendor/pdf-association/handwritten-dual-startxref.pdf"] = 0,
    };

    [Fact]
    public async Task Consecutive_revisions_differ_by_the_objects_pikepdf_finds_different()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var leftOut = new List<string>();
        var judged = 0;
        var judgedIn = new Dictionary<string, int>(StringComparer.Ordinal);

        using (new AssertionScope())
        {
            foreach (var file in RevisionCopies.CommittedFiles)
            {
                var entry = Corpus.Get(file);
                var copies = RevisionCopies.Write(output, file, "revision-diff", leftOut);
                using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: token);
                var history = document.GetRevisions(cancellationToken: token);

                for (var at = 1; at < copies.Count; at++)
                {
                    var (older, newer) = (copies[at - 1].Index, copies[at].Index);

                    if (newer != older + 1)
                    {
                        leftOut.Add($"{file}: revisions {older} and {newer} are not consecutive, the one between them has no copy");
                        continue;
                    }

                    var (differing, freed, hidden, warnings) = await _pikepdf.DifferencesAsync(copies[at - 1].Path, copies[at].Path, entry.Expect.Password);

                    if (hidden > 0 || warnings.Count > 0)
                    {
                        leftOut.Add(hidden > 0
                            ? $"{file}: revision {older}'s copy does not index {hidden} objects written inside it"
                            : $"{file}: qpdf repairs revision {older} or {newer} to read it: {warnings[0]}");
                        continue;
                    }

                    var diff = history.Compare(history.Revisions[older], history.Revisions[newer], cancellationToken: token);
                    diff.Added.Concat(diff.Changed).Select(id => id.Number).Order().Should().Equal(
                        differing, $"revisions {older} and {newer} of {file} differ by the objects pikepdf finds different");
                    diff.Freed.Select(id => id.Number).Should().Equal(freed, $"revision {newer} of {file} frees what pikepdf finds freed");
                    judged++;
                    judgedIn[file] = judgedIn.GetValueOrDefault(file) + 1;
                }
            }
        }

        RevisionCopies.Report($"{judged} pairs judged", leftOut);
        OfUnusualHistory.Keys.ToDictionary(file => file, file => judgedIn.GetValueOrDefault(file), StringComparer.Ordinal)
            .Should().Equal(OfUnusualHistory, "each document of unusual history has every pair judged that a referee can read");
        judged.Should().BeGreaterThanOrEqualTo(JudgedAtLeast, "every committed document's consecutive revisions are compared, but those said left out");
    }
}
