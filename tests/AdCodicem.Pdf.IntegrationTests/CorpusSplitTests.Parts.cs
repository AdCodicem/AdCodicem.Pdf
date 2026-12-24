using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Documents split by page count and by label, each part read by qpdf and its text by pdftotext.</summary>
public partial class CorpusSplitTests
{
    [Theory]
    [InlineData("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 0)]
    [InlineData("vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf", 1)]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", 4)]
    [InlineData("documents/stress/reportlab-journal-1000-pages.pdf", 300)]
    public async Task Each_part_is_a_sound_document_of_its_pages_text(string file, int pagesPerPart)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var strategy = pagesPerPart == 0 ? (PdfSplitStrategy)PdfSplitStrategy.ByLabels() : PdfSplitStrategy.ByPageCount(pagesPerPart);
        var parts = Split(file, strategy, "sound");
        var source = await referee.RunAsync("qpdf", "--check", RefereeContainer.PathInContainer(file));
        var known = PageDamage.Where(damage => (source.Stdout + source.Stderr).Contains(damage, StringComparison.Ordinal)).ToList();
        var poppler = new PopplerReferee(referee);

        foreach (var (part, path) in parts)
        {
            var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", $"{RefereeOutput.MountPoint}/{Path.GetFileName(path)}");
            (stdout + stderr).Split('\n').Where(line => Complains(line) && !known.Any(damage => line.Contains(damage, StringComparison.Ordinal)))
                .Should().BeEmpty("a part has no damage that its source has not");
            exitCode!.Value.Should().BeOneOf(new[] { 0L, 3L, source.ExitCode!.Value }, "a page whose content qpdf cannot parse, a warning or an error, is the source's");
            (await poppler.PageCountAsync(path)).Value.Should().Be(part.Pages.Count);

            var first = ((int)part.Pages[0] + 1).ToString(CultureInfo.InvariantCulture);
            var last = ((int)part.Pages[^1] + 1).ToString(CultureInfo.InvariantCulture);
            var (_, expected, _) = await referee.RunAsync("pdftotext", "-f", first, "-l", last, RefereeContainer.PathInContainer(file), "-");
            var (_, text, _) = await referee.RunAsync("pdftotext", $"{RefereeOutput.MountPoint}/{Path.GetFileName(path)}", "-");
            text.Should().Be(expected, $"{part.Title} reads as the pages it was made of");
        }

        parts.Sum(part => part.Part.Pages.Count).Should().Be(Corpus.Get(file).Expect.Pages);
    }

    /// <summary>
    /// The operation the first of the "Every split above" rows asks for, on each document the rows split and by the strategy
    /// they split it: two readings, two plans, the same names and the same bytes.
    /// </summary>
    public static TheoryData<string, PdfSplitStrategy> EverySplit => new()
    {
        { "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", PdfSplitStrategy.ByLabels() },
        { "vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf", PdfSplitStrategy.ByPageCount(1) },
        { "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", PdfSplitStrategy.ByPageCount(4) },
        { "documents/stress/reportlab-journal-1000-pages.pdf", PdfSplitStrategy.ByPageCount(300) },
        { "documents/stress/reportlab-journal-1000-pages.pdf", PdfSplitStrategy.BySize(128 * 1024) },
        { "documents/stress/reportlab-journal-1000-pages.pdf", PdfSplitStrategy.BySize(256 * 1024) },
        { "documents/scan/qpdf-scan-batch-blank-separators.pdf", PdfSplitStrategy.BySeparator() },
        { Word9, PdfSplitStrategy.ByOutline() },
        { InDesign, PdfSplitStrategy.ByOutline() },
        { "vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf", PdfSplitStrategy.ByOutline() },
        { "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf", PdfSplitStrategy.ByOutline() },
        { "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", PdfSplitStrategy.ByOutline() },
        { "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf", PdfSplitStrategy.ByOutline() },
    };

    [Theory]
    [MemberData(nameof(EverySplit), DisableDiscoveryEnumeration = true)]
    public void Splitting_is_deterministic(string file, PdfSplitStrategy strategy)
    {
        var first = Split(file, strategy, "first");
        var second = Split(file, strategy, "second");

        second.Select(part => part.Part.FileName).Should().Equal(first.Select(part => part.Part.FileName));

        foreach (var (one, other) in first.Zip(second))
        {
            File.ReadAllBytes(other.Path).AsSpan().SequenceEqual(File.ReadAllBytes(one.Path)).Should().BeTrue(one.Part.FileName);
        }
    }

    [Theory]
    [InlineData(128 * 1024)]
    [InlineData(256 * 1024)]
    public async Task Splitting_by_size_respects_the_cap(int most)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string file = "documents/stress/reportlab-journal-1000-pages.pdf";
        var parts = Split(file, PdfSplitStrategy.BySize(most), $"size-{most}");
        var poppler = new PopplerReferee(referee);
        var first = 1;

        foreach (var (part, path) in parts)
        {
            new FileInfo(path).Length.Should().BeLessThanOrEqualTo(most);
            var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", $"{RefereeOutput.MountPoint}/{Path.GetFileName(path)}");
            exitCode.Should().Be(0, stdout + stderr);
            (await poppler.PageCountAsync(path)).Value.Should().Be(part.Pages.Count);

            var last = first + part.Pages.Count - 1;
            var (_, expected, _) = await referee.RunAsync(
                "pdftotext", "-f", first.ToString(CultureInfo.InvariantCulture), "-l", last.ToString(CultureInfo.InvariantCulture), RefereeContainer.PathInContainer(file), "-");
            var (_, text, _) = await referee.RunAsync("pdftotext", $"{RefereeOutput.MountPoint}/{Path.GetFileName(path)}", "-");
            text.Should().Be(expected, $"part {part.Index} holds pages {first} to {last}");
            first = last + 1;
        }

        first.Should().Be(1001, "every page is in a part");
        Split(file, PdfSplitStrategy.BySize(most), $"again-{most}").Select(part => part.Part.Pages.Count).Should().Equal(parts.Select(part => part.Part.Pages.Count));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Splitting_at_separators_drops_them(bool kept)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string file = "documents/scan/qpdf-scan-batch-blank-separators.pdf";
        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var splitter = new PdfSplitter(options => _ = kept ? options.SplitBySeparator().KeepSeparators() : options.SplitBySeparator());
        var plan = splitter.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var paths = plan.Parts.Select(part => output.PathOf($"split-separator-{(kept ? "kept" : "dropped")}-{part.Index + 1}.pdf")).ToList();
        _ = splitter.Write(plan, PdfSplitOutput.To(part => File.Create(paths[part.Index])), cancellationToken: TestContext.Current.CancellationToken);

        plan.Parts.Select(part => string.Join(',', part.Pages.Select(page => (int)page + 1)))
            .Should().Equal(kept ? ["1,2,3,4", "5,6", "7,8"] : ["1,2,3,4", "6", "8"]);

        foreach (var (part, path) in plan.Parts.Zip(paths))
        {
            var written = $"{RefereeOutput.MountPoint}/{Path.GetFileName(path)}";
            var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", written);
            exitCode.Should().Be(0, stdout + stderr);
            var (_, text, _) = await referee.RunAsync("pdftotext", written, "-");
            var expected = string.Empty;

            foreach (var page in part.Pages)
            {
                var number = ((int)page + 1).ToString(CultureInfo.InvariantCulture);
                expected += (await referee.RunAsync("pdftotext", "-f", number, "-l", number, RefereeContainer.PathInContainer(file), "-")).Stdout;
            }

            text.Should().Be(expected, $"part {part.Index} holds the pages the plan says");
        }
    }

    /// <summary>What qpdf says of a page's own content, which a copy carries as it is.</summary>
    private static readonly string[] PageDamage = ["(content, ", "error decoding stream data", "errors while decoding content stream"];

    private static bool Complains(string line) => line.StartsWith("WARNING", StringComparison.Ordinal) || line.StartsWith("ERROR", StringComparison.Ordinal);

    private List<(PdfSplitPart Part, string Path)> Split(string file, PdfSplitStrategy strategy, string prefix) => Split(output, file, strategy, prefix);

    /// <summary>Splits <paramref name="file"/> into files a referee reads, each named by <paramref name="prefix"/> and its part's number.</summary>
    internal static List<(PdfSplitPart Part, string Path)> Split(RefereeOutput output, string file, PdfSplitStrategy strategy, string prefix)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        var splitter = new PdfSplitter(new PdfSplitOptions { Strategy = strategy });
        var plan = splitter.Analyze(document);
        var paths = plan.Parts.Select(part => output.PathOf($"split-{prefix}-{Path.GetFileNameWithoutExtension(file)}-{part.Index + 1}.pdf")).ToList();
        _ = splitter.Write(plan, PdfSplitOutput.To(part => File.Create(paths[part.Index])));
        return [.. plan.Parts.Zip(paths)];
    }
}
