using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every damaged committed document the library repairs to qpdf, running in a container (M05, slice 6): the repaired
/// file passes <c>qpdf --check</c>, read through its own cross-reference index, and has the pages of the undamaged original
/// it was derived from.
/// </summary>
/// <remarks>
/// <para>
/// A repair mends the structure and leaves the content as it is (ADR 62): a content stream qpdf finds fault with, a page
/// without a <c>/MediaBox</c> a repair would have to invent, still draw a warning, exit code 3. So <c>qpdf --check</c>
/// passes when it finds no error and does not rebuild the index, and its warnings are held to a baseline: the undamaged
/// original's where the repair applied every remedy its plan holds, otherwise the damaged file's where qpdf read it through
/// its index, otherwise none.
/// </para>
/// <para>
/// A conservative repair keeps the file's bytes: a remedy only a rebuild applies is left alone, and a stream the file was
/// cut inside stays where it was, read short by qpdf as by the library. Those repairs are held to the damaged file, not to
/// the original.
/// </para>
/// </remarks>
[Collection(RefereeCollection.Name)]
public class QpdfRepairRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string, PdfRepairMode> DamagedDocuments => RepairedDocuments.Damaged();

    public static TheoryData<string, PdfRepairMode> DerivedDocuments => RepairedDocuments.Derived();

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public async Task Every_repaired_document_passes_qpdf_check(string file, PdfRepairMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (written, report) = RepairedDocuments.Repair(output, file, mode, "qpdf-check");
        var path = referee.Map(written);
        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", path);
        var said = Said(stdout + stderr, path);

        RewriteRefereeTests.Rank(check).Should().BeLessThan(2, $"qpdf finds no error in {file} repaired ({mode}):\n{said}");
        RefereeRepairs.QpdfReconstructed(said).Should().BeFalse($"qpdf reads {file} repaired ({mode}) through its own index:\n{said}");
        RewriteRefereeTests.StructuralComplaint().IsMatch(said).Should().BeFalse($"qpdf reads the index and trailer of {file} repaired ({mode}) as written:\n{said}");

        var entry = Corpus.Get(file);
        var heldToTheOriginal = entry.DerivedFrom is not null
            && (mode == PdfRepairMode.Rebuild || (!RepairedDocuments.LeftToRebuild(report) && !RepairedDocuments.LostStreamData(report)));
        var baseline = heldToTheOriginal ? entry.DerivedFrom!.File : file;
        var (_, baselineOut, baselineErr) = await referee.RunAsync("qpdf", "--check", RefereeContainer.PathInContainer(baseline));
        var saidOfBaseline = Said(baselineOut + baselineErr, RefereeContainer.PathInContainer(baseline));

        // What qpdf says of a file it rebuilt the index of is its own recovery's, from a scan: no baseline to hold a repair to.
        if (!RefereeRepairs.QpdfReconstructed(saidOfBaseline))
        {
            RewriteRefereeTests.Warnings(said).Should().BeLessThanOrEqualTo(
                RewriteRefereeTests.Warnings(saidOfBaseline),
                $"qpdf finds no more fault with {file} repaired ({mode}) than with {baseline}:\n{said}");
        }
    }

    [Theory]
    [MemberData(nameof(DerivedDocuments))]
    public async Task A_repaired_document_has_the_pages_of_its_original(string file, PdfRepairMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (written, report) = RepairedDocuments.Repair(output, file, mode, "qpdf-pages");

        if (mode == PdfRepairMode.Conservative && RepairedDocuments.PageTreeLeftToRebuild(report))
        {
            // The page tree's root is lost with the damage: only a rebuild gathers its pages, which the rebuild's row of this
            // theory counts. The conservative repair says so rather than hand back a document with no page as sound.
            report.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild);
            return;
        }

        var original = Corpus.Get(file).DerivedFrom!.File;
        var (originalCount, originalPages, originalErr) = await referee.RunAsync("qpdf", "--show-npages", RefereeContainer.PathInContainer(original));
        originalCount.Should().Be(0, $"qpdf counts the pages of {original}: {originalErr}");

        // Exit code 3 is a count delivered with warnings, about content a repair leaves as it is: still a count.
        var (count, pages, stderr) = await referee.RunAsync("qpdf", "--show-npages", referee.Map(written));
        count.Should().BeOneOf([0L, 3L], $"qpdf counts the pages of {file} repaired ({mode}): {stderr}");
        pages.Trim().Should().Be(originalPages.Trim(), $"{file} repaired ({mode}) has the pages of {original}");
    }

    /// <summary>What qpdf said, its file names — which a corpus name may make look like a complaint — and its progress lines left out.</summary>
    private static string Said(string text, string path) =>
        string.Join('\n', text.Split('\n').Where(line => !line.StartsWith("checking ", StringComparison.Ordinal))).Replace(path, "the file", StringComparison.Ordinal);
}
