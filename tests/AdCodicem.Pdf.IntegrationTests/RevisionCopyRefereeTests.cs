namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Each revision's copy opened on its own by pikepdf, qpdf's reading through its Python binding, run in a container
/// (M04 slice 3): the page count and the object numbers our read-only view of the revision reports.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class RevisionCopyRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    public static TheoryData<string> CommittedFiles => RevisionCopies.CommittedFiles;

    [Theory]
    [MemberData(nameof(CommittedFiles))]
    public async Task Each_revision_opens_on_its_own_as_we_describe_it(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        foreach (var copy in RevisionCopies.Write(output, file, "revision-pikepdf"))
        {
            var (pages, objects, warnings) = await _pikepdf.RevisionAsync(copy.Path);

            // A copy qpdf must repair to read is one it reads otherwise than its own chain says: it cannot judge our view.
            if (warnings.Count > 0)
            {
                continue;
            }

            if (copy.Pages >= 0)
            {
                pages.Should().Be(copy.Pages, $"revision {copy.Index} of {file} has the pages our view counts");
            }

            objects.Should().Equal(copy.Objects, $"revision {copy.Index} of {file} indexes the objects our view indexes");
        }
    }
}
