using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Each revision's copy opened on its own by pikepdf, qpdf's reading through its Python binding, run in a container
/// (M04 slice 3): the page count and the object numbers our read-only view of the revision reports.
/// </summary>
/// <remarks>
/// Every committed document is judged in one test, so that how many copies were judged is asserted, not assumed: a copy
/// qpdf must repair to read is left out, said with its reason, and the copies judged may not fall under
/// <see cref="JudgedAtLeast"/>.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class RevisionCopyRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>How many copies pikepdf judges at the least: the copies the committed corpus gives it, read without repair.</summary>
    private const int JudgedAtLeast = 248;

    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task Each_revision_opens_on_its_own_as_we_describe_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var leftOut = new List<string>();
        var judged = 0;

        using (new AssertionScope())
        {
            foreach (var file in RevisionCopies.CommittedFiles)
            {
                var password = Corpus.Get(file).Expect.Password;

                // pikepdf opens no file whose page tree it cannot find, and the manifest then records no page count for it.
                if (Corpus.Get(file).Expect.Pages is null)
                {
                    leftOut.Add($"{file}: pikepdf finds no page tree in it");
                    continue;
                }

                foreach (var copy in RevisionCopies.Write(output, file, "revision-pikepdf", leftOut))
                {
                    var (pages, objects, warnings) = await _pikepdf.RevisionAsync(copy.Path, password);

                    // A copy qpdf must repair to read is one it reads otherwise than its own chain says: it cannot judge our view.
                    if (warnings.Count > 0)
                    {
                        leftOut.Add($"{file}: qpdf repairs revision {copy.Index} to read it: {warnings[0]}");
                        continue;
                    }

                    if (copy.Pages >= 0)
                    {
                        pages.Should().Be(copy.Pages, $"revision {copy.Index} of {file} has the pages our view counts");
                    }

                    objects.Should().Equal(copy.Objects, $"revision {copy.Index} of {file} indexes the objects our view indexes");
                    judged++;
                }
            }
        }

        RevisionCopies.Report($"{judged} copies judged", leftOut);
        judged.Should().BeGreaterThanOrEqualTo(JudgedAtLeast, "every committed document's revisions are judged, but those said left out");
    }
}
