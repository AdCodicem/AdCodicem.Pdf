using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Each revision's copy handed to qpdf, run in a container (M04 slice 3): the copy of a revision of a document qpdf checks
/// clean has no error either, and has the page count our read-only view of the revision reports. A linearized original,
/// which a later update made the file no longer linearized, is checked as linearized again in its copy, its producer's hint
/// tables with it: qpdf warns of them (exit 3), which says nothing of the copy's bytes; such a copy qpdf rewrites, unlinearized,
/// without a warning, into a file that checks clean.
/// </summary>
/// <remarks>
/// Every committed document is judged in one test, an encrypted one with the password its manifest entry records, so that
/// how many copies were judged is asserted: a copy whose pages qpdf cannot count is left out, said with its reason, and the
/// copies judged may not fall under <see cref="JudgedAtLeast"/>.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class RevisionCopyQpdfTests(RefereeContainer referee, RefereeOutput output)
{
    /// <summary>How many copies qpdf counts the pages of at the least: the copies the committed corpus gives it.</summary>
    private const int JudgedAtLeast = 249;

    [Fact]
    public async Task Each_revision_checks_and_counts_its_pages_in_qpdf_as_our_view_does()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var leftOut = new List<string>();
        var judged = 0;

        using (new AssertionScope())
        {
            foreach (var file in RevisionCopies.CommittedFiles)
            {
                var entry = Corpus.Get(file);
                var sound = entry.Expect.RefereeCheckSucceeds == true;
                string[] password = entry.Expect.Password is { } recorded ? [$"--password={recorded}"] : [];

                foreach (var copy in RevisionCopies.Write(output, file, "revision-qpdf", leftOut))
                {
                    var path = referee.Map(copy.Path);
                    var (check, said, complained) = await referee.RunAsync(["qpdf", "--check", .. password, path]);

                    if (sound && check != 0)
                    {
                        // A copy qpdf finds linearized is checked against its producer's hint tables, which the update had broken in
                        // the file and the copy has again: qpdf's warnings of them say nothing of the copy's bytes. Such a copy is
                        // sound when qpdf rewrites it, every object read through its index, without a warning, into a file that
                        // checks clean.
                        var linearized = said.Contains("File is linearized", StringComparison.Ordinal);
                        var plain = path + ".plain.pdf";
                        var (rewritten, rewriteSaid, rewriteComplained) = linearized ? await referee.RunAsync(["qpdf", .. password, path, plain]) : ((long?)-1, "", "");
                        var (plainCheck, plainSaid, plainComplained) = rewritten == 0 ? await referee.RunAsync(["qpdf", "--check", .. password, plain]) : ((long?)-1, "", "");

                        (check == 3 && rewritten == 0 && plainCheck == 0).Should().BeTrue(
                            $"qpdf checks revision {copy.Index} of {file} clean, as it checks the file, but for its linearization:\n{said}{complained}\n{rewriteSaid}{rewriteComplained}\n{plainSaid}{plainComplained}");
                    }

                    var (counted, pages, failed) = await referee.RunAsync(["qpdf", "--show-npages", .. password, path]);

                    // qpdf counts the pages of a copy it had to repair (exit 3), reading it otherwise than its own chain says.
                    if (counted is not 0)
                    {
                        leftOut.Add(counted == 3
                            ? $"{file}: qpdf repairs revision {copy.Index} to count its pages: {failed.Trim()}"
                            : $"{file}: qpdf cannot read revision {copy.Index} (exit {counted}): {failed.Trim()}");
                        continue;
                    }

                    if (copy.Pages >= 0)
                    {
                        pages.Trim().Should().Be(copy.Pages.ToString(System.Globalization.CultureInfo.InvariantCulture), $"revision {copy.Index} of {file} has the pages our view counts");
                    }

                    judged++;
                }
            }
        }

        RevisionCopies.Report($"{judged} copies judged", leftOut);
        judged.Should().BeGreaterThanOrEqualTo(JudgedAtLeast, "every committed document's revisions are judged, but those said left out");
    }
}
