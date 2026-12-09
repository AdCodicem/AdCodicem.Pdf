namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Each revision's copy handed to qpdf, run in a container (M04 slice 3): the copy of a revision of a document qpdf checks
/// clean has no error either, and has the page count our read-only view of the revision reports. A linearized original,
/// which a later update made the file no longer linearized, is checked as linearized again in its copy, its producer's hint
/// tables with it: qpdf warns of them (exit 3), which says nothing of the copy's bytes; such a copy qpdf rewrites, unlinearized,
/// without a warning, into a file that checks clean.
/// </summary>
[Collection(RefereeCollection.Name)]
public class RevisionCopyQpdfTests(RefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> CommittedFiles => RevisionCopies.CommittedFiles;

    [Theory]
    [MemberData(nameof(CommittedFiles))]
    public async Task Each_revision_checks_and_counts_its_pages_in_qpdf_as_our_view_does(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var sound = Corpus.Get(file).Expect.RefereeCheckSucceeds == true;

        foreach (var copy in RevisionCopies.Write(output, file, "revision-qpdf"))
        {
            var path = referee.Map(copy.Path);
            var (check, said, complained) = await referee.RunAsync("qpdf", "--check", path);

            if (sound && check != 0)
            {
                // A copy qpdf finds linearized is checked against its producer's hint tables, which the update had broken in
                // the file and the copy has again: qpdf's warnings of them say nothing of the copy's bytes. Such a copy is
                // sound when qpdf rewrites it, every object read through its index, without a warning, into a file that
                // checks clean.
                var linearized = said.Contains("File is linearized", StringComparison.Ordinal);
                var plain = path + ".plain.pdf";
                var (rewritten, rewriteSaid, rewriteComplained) = linearized ? await referee.RunAsync("qpdf", path, plain) : ((long?)-1, "", "");
                var (plainCheck, plainSaid, plainComplained) = rewritten == 0 ? await referee.RunAsync("qpdf", "--check", plain) : ((long?)-1, "", "");

                (check == 3 && rewritten == 0 && plainCheck == 0).Should().BeTrue(
                    $"qpdf checks revision {copy.Index} of {file} clean, as it checks the file, but for its linearization:\n{said}{complained}\n{rewriteSaid}{rewriteComplained}\n{plainSaid}{plainComplained}");
            }

            var (counted, pages, _) = await referee.RunAsync("qpdf", "--show-npages", path);

            if (counted is 0 && copy.Pages >= 0)
            {
                pages.Trim().Should().Be(copy.Pages.ToString(System.Globalization.CultureInfo.InvariantCulture), $"revision {copy.Index} of {file} has the pages our view counts");
            }
        }
    }
}
