using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every damaged document the library repairs to qpdf, running in a container (M05, slice 6): the repaired file passes
/// <c>qpdf --check</c>, read through its own cross-reference index, and has the pages of the undamaged original it was
/// derived from, or, with none, the pages the library counts in it.
/// </summary>
/// <remarks>
/// <para>
/// A repair mends the structure and leaves the content as it is (ADR 62): a content stream qpdf finds fault with, a page
/// without a <c>/MediaBox</c> a repair would have to invent, still draw a warning, exit code 3. So <c>qpdf --check</c>
/// passes when it finds no error and does not rebuild the index, and its warnings are held to a baseline: the undamaged
/// original's where the repair applied every remedy its plan holds, otherwise the damaged file's. Where qpdf reads the
/// damaged file only by rebuilding its index, what it says of the structure it rebuilt is left out of the baseline: what
/// remains is what it found in the objects, which the repair keeps or mends. Where, besides, the report records content
/// lost, what the damage took is written null or kept cut short, and qpdf may complain of it again where it is used, or
/// read on past it into the bytes a conservative repair appended: its complaints are then counted once each, the offsets
/// left out, and held to the baseline's about the objects with one more for each loss the report records.
/// </para>
/// <para>
/// An error qpdf reports is allowed in one case: a page's content stream that does not decode, where the report records
/// the stream data of that page as lost. The damage took that data, and a repair does not rewrite content. An exit code
/// that says qpdf found an error, with no error line to tell which, fails.
/// </para>
/// <para>
/// A conservative repair keeps the file's bytes: a remedy only a rebuild applies is left alone, and a stream the file was
/// cut inside stays where it was, read short by qpdf as by the library. Those repairs are held to the damaged file, not to
/// the original.
/// </para>
/// </remarks>
[Collection(RefereeCollection.Name)]
public partial class QpdfRepairRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string, PdfRepairMode> DamagedDocuments => RepairedDocuments.Damaged();

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public async Task Every_repaired_document_passes_qpdf_check(string file, PdfRepairMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_repaired_document_passes_qpdf_check)), $"{entry.Name}: {entry.Expect.Unsupported}");

        var (written, report) = RepairedDocuments.Repair(output, file, mode, "qpdf-check");
        var path = referee.Map(written);
        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", path);
        var said = Said(stdout + stderr, path);

        if (RewriteRefereeTests.Rank(check) >= 2)
        {
            var errors = Errors(said);
            errors.Should().NotBeEmpty($"qpdf says which error it finds in {file} repaired ({mode}) (exit code {check}):\n{said}");
            errors.Where(error => !InLostContent(error, report)).Should().BeEmpty(
                $"qpdf finds no error in {file} repaired ({mode}) but in content its report records as lost:\n{said}");
        }

        RefereeRepairs.QpdfReconstructed(said).Should().BeFalse($"qpdf reads {file} repaired ({mode}) through its own index:\n{said}");
        RewriteRefereeTests.StructuralComplaint().IsMatch(said).Should().BeFalse($"qpdf reads the index and trailer of {file} repaired ({mode}) as written:\n{said}");

        var heldToTheOriginal = entry.DerivedFrom is not null
            && (mode == PdfRepairMode.Rebuild || (!RepairedDocuments.LeftToRebuild(report) && !RepairedDocuments.LostStreamData(report)));
        var baseline = heldToTheOriginal ? entry.DerivedFrom!.File : file;
        var (_, baselineOut, baselineErr) = await referee.RunAsync("qpdf", "--check", RefereeContainer.PathInContainer(baseline));
        var saidOfBaseline = Said(baselineOut + baselineErr, RefereeContainer.PathInContainer(baseline));

        if (!RefereeRepairs.QpdfReconstructed(saidOfBaseline))
        {
            RewriteRefereeTests.Warnings(said).Should().BeLessThanOrEqualTo(
                RewriteRefereeTests.Warnings(saidOfBaseline), $"qpdf finds no more fault with {file} repaired ({mode}) than with {baseline}:\n{said}");
        }
        else if (!RepairedDocuments.LostContent(report))
        {
            // What qpdf says of the index it rebuilt is its recovery's, which the repair answers; what it says of the objects
            // is what the repair keeps or mends.
            RewriteRefereeTests.Warnings(said).Should().BeLessThanOrEqualTo(
                ObjectComplaints(saidOfBaseline).Count(), $"qpdf finds no more fault with {file} repaired ({mode}) than with the objects of {baseline}:\n{said}");
        }
        else
        {
            // What the damage took is written null or kept cut short: qpdf may complain of it again where it is used, or read
            // on past it into the bytes a conservative repair appended, so each complaint counts once, its offset left out,
            // and each loss the report records allows one more.
            Distinct(Complaints(said)).Should().BeLessThanOrEqualTo(
                Distinct(ObjectComplaints(saidOfBaseline)) + report.Losses.Count,
                $"qpdf finds no more fault with {file} repaired ({mode}) than with the objects of {baseline}, but for the {report.Losses.Count} losses its report records:\n{said}");
        }
    }

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public async Task A_repaired_document_has_the_pages_of_its_original_or_its_own(string file, PdfRepairMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_repaired_document_has_the_pages_of_its_original_or_its_own)), $"{entry.Name}: {entry.Expect.Unsupported}");

        var (written, report) = RepairedDocuments.Repair(output, file, mode, "qpdf-pages");

        if (mode == PdfRepairMode.Conservative && RepairedDocuments.PageTreeLeftToRebuild(report))
        {
            // The page tree's root is lost with the damage: only a rebuild gathers its pages, which the rebuild's row of this
            // theory counts. The conservative repair says so rather than hand back a document with no page as sound.
            report.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild);
            return;
        }

        var expected = await RepairedDocuments.ExpectedPagesAsync(referee, file, written);

        // Exit code 3 is a count delivered with warnings, about content a repair leaves as it is: still a count.
        var (count, pages, stderr) = await referee.RunAsync("qpdf", "--show-npages", referee.Map(written));
        count.Should().BeOneOf([0L, 3L], $"qpdf counts the pages of {file} repaired ({mode}): {stderr}");
        pages.Trim().Should().Be(expected, $"{file} repaired ({mode}) has the pages of its original, or those the library counts in it");
        RepairedDocuments.HoldsTheRecordedPages(file, mode, pages.Trim(), report);
    }

    /// <summary>The error lines of what qpdf said.</summary>
    private static List<string> Errors(string said) => [.. said.Split('\n').Where(line => line.StartsWith("ERROR:", StringComparison.Ordinal))];

    /// <summary>
    /// Whether <paramref name="error"/> is about a page's content stream whose data the report records as lost: a page
    /// numbered from 1 in what qpdf says, from 0 in the loss.
    /// </summary>
    private static bool InLostContent(string error, PdfRepairReport report)
    {
        var match = ContentStreamUndecodable().Match(error);
        return match.Success && report.Losses.Any(loss => loss.Kind == PdfRepairLossKind.StreamData && loss.PageIndex == int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) - 1);
    }

    /// <summary>The lines in which qpdf reports a fault, a warning or an error.</summary>
    private static IEnumerable<string> Complaints(string said) => said.Split('\n').Where(line => RewriteRefereeTests.Warnings(line) > 0);

    /// <summary>The faults qpdf reports that are not about the cross-reference index or the trailer it rebuilt.</summary>
    private static IEnumerable<string> ObjectComplaints(string said) => Complaints(said).Where(line => !RewriteRefereeTests.StructuralComplaint().IsMatch(line));

    /// <summary>How many different complaints <paramref name="complaints"/> holds, each without the offset it names.</summary>
    private static int Distinct(IEnumerable<string> complaints) => complaints.Select(line => Offset().Replace(line, string.Empty)).Distinct(StringComparer.Ordinal).Count();

    [GeneratedRegex(",? offset [0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Offset();

    [GeneratedRegex("^ERROR: page ([0-9]+): content stream .*: errors while decoding content stream$", RegexOptions.CultureInvariant)]
    private static partial Regex ContentStreamUndecodable();

    /// <summary>What qpdf said, its file names — which a corpus name may make look like a complaint — and its progress lines left out.</summary>
    private static string Said(string text, string path) =>
        string.Join('\n', text.Split('\n').Where(line => !line.StartsWith("checking ", StringComparison.Ordinal))).Replace(path, "the file", StringComparison.Ordinal);
}
