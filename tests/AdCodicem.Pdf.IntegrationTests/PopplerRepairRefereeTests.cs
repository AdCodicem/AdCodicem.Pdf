using System.Globalization;
using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every damaged document to poppler — <c>pdfinfo</c> and <c>pdftotext</c>, running in a container — once the library
/// has repaired it (M05, slice 6): poppler reads the repaired file without rebuilding its index and counts its pages, those
/// of the undamaged original the manifest derives it from, or, with none, those the library counts; and it extracts the
/// original's text.
/// </summary>
/// <remarks>
/// <para>
/// The text is compared exactly — the same bytes <c>pdftotext</c> extracts from the original — wherever the repair's report
/// records no lost content. Where it records some — a stream the file was cut inside, an object cut short, a font a
/// reference named and the damage took —, the page draws less than the original did, and the report says so: the repaired
/// text is then held to the original's with lines taken out, every line it extracts being one of the original's, in the
/// original's order. A repair never invents content (ADR 62); it cannot bring back what the damage took either. Nor does it
/// write a page blank quietly: page by page — <c>pdftotext</c> ends each with a form feed —, every page on which the
/// original drew text keeps some, unless the report names that page in a loss.
/// </para>
/// <para>
/// A conservative repair that leaves the page tree to a rebuild — its root lost with the damage — has no page poppler can
/// count, and says so; the rebuild's row is the one compared.
/// </para>
/// </remarks>
[Collection(RefereeCollection.Name)]
public class PopplerRepairRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private readonly PopplerReferee _poppler = new(referee);

    public static TheoryData<string, PdfRepairMode> DamagedDocuments => RepairedDocuments.Damaged();

    public static TheoryData<string, PdfRepairMode> DerivedDocuments => RepairedDocuments.Derived();

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public async Task Pdfinfo_counts_the_pages_of_the_original_or_the_library_s_count_in_a_repaired_document(string file, PdfRepairMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Pdfinfo_counts_the_pages_of_the_original_or_the_library_s_count_in_a_repaired_document)),
            $"{entry.Name}: {entry.Expect.Unsupported}");

        var (written, report) = RepairedDocuments.Repair(output, file, mode, "pdfinfo");

        if (LeftForARebuild(report, mode))
        {
            return;
        }

        var expected = await RepairedDocuments.ExpectedPagesAsync(referee, file, written);
        var pages = await _poppler.PageCountAsync(written);

        RefereeRepairs.PopplerReconstructed(pages.Repairs).Should().BeFalse($"poppler reads {file} repaired ({mode}) through its own index:\n{string.Join('\n', pages.Repairs)}");

        if (expected == "0")
        {
            // pdfinfo gives no count for a document with no page, which it refuses: "Invalid page count 0", or, where the
            // catalog names no page tree, the tree's wrong type.
            pages.Value.Should().BeNull($"{file} repaired ({mode}) has no page");
        }
        else
        {
            pages.Value.Should().NotBeNull($"poppler counts the pages of {file} repaired ({mode}):\n{string.Join('\n', pages.Repairs)}");
            pages.Value!.Value.ToString(CultureInfo.InvariantCulture).Should().Be(expected, $"{file} repaired ({mode}) has the pages of its original, or those the library counts in it");
        }

        RepairedDocuments.HoldsTheRecordedPages(file, mode, expected, report);
    }

    [Theory]
    [MemberData(nameof(DerivedDocuments))]
    public async Task Repaired_text_is_the_originals(string file, PdfRepairMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Repaired_text_is_the_originals)), $"{entry.Name}: {entry.Expect.Unsupported}");

        var (written, report) = RepairedDocuments.Repair(output, file, mode, "pdftotext");

        if (LeftForARebuild(report, mode))
        {
            return;
        }

        var original = Corpus.Get(file).DerivedFrom!.File;
        var expected = await _poppler.TextAsync(original);
        var text = await _poppler.TextAsync(written);

        expected.Value.Should().NotBeNull($"poppler extracts the text of {original}");
        text.Value.Should().NotBeNull($"poppler extracts the text of {file} repaired ({mode})");
        RefereeRepairs.PopplerReconstructed(text.Repairs).Should().BeFalse($"poppler reads {file} repaired ({mode}) through its own index:\n{string.Join('\n', text.Repairs)}");

        if (!RepairedDocuments.LostContent(report))
        {
            text.Value.Should().Be(expected.Value, $"{file} repaired ({mode}) holds the text of {original}");
            return;
        }

        var invented = LinesOutsideTheOriginal(text.Value!, expected.Value!);
        invented.Should().BeNull($"{file} repaired ({mode}) holds the text of {original}, but for what its report records as lost: {string.Join("; ", report.Losses)}");

        var pages = text.Value!.Split('\f');
        var originalPages = expected.Value!.Split('\f');

        for (var page = 0; page < originalPages.Length; page++)
        {
            if (HasText(originalPages[page]) && !(page < pages.Length && HasText(pages[page])))
            {
                report.Losses.Should().Contain(
                    loss => loss.PageIndex == page,
                    $"page {page + 1} of {file} repaired ({mode}) lost all the text {original} draws on it, and its report names the page: {string.Join("; ", report.Losses)}");
            }
        }
    }

    private static bool HasText(string page) => page.AsSpan().Trim().Length > 0;

    /// <summary>
    /// Whether the repair is a conservative one that left the page tree to a rebuild: poppler counts no page of it, and the
    /// report says why, which is what is checked.
    /// </summary>
    private static bool LeftForARebuild(PdfRepairReport report, PdfRepairMode mode)
    {
        if (mode != PdfRepairMode.Conservative || !RepairedDocuments.PageTreeLeftToRebuild(report))
        {
            return false;
        }

        report.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild);
        return true;
    }

    /// <summary>
    /// Gives the first non-blank line of <paramref name="text"/> that is not the next of <paramref name="original"/>'s lines
    /// still unmatched, in order — a line the repair would have invented or moved —, or null when every line is the
    /// original's.
    /// </summary>
    private static string? LinesOutsideTheOriginal(string text, string original)
    {
        var lines = original.Split('\n');
        var next = 0;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim('\f', '\r');

            if (line.Trim().Length == 0)
            {
                continue;
            }

            while (next < lines.Length && lines[next].Trim('\f', '\r') != line)
            {
                next++;
            }

            if (next == lines.Length)
            {
                return line;
            }

            next++;
        }

        return null;
    }
}
