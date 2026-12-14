using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fourth slice on the corpus: merged into one volume, every part's bookmarks and links open the page their source
/// named, shifted by the part's offset, and named destinations that collide are renamed with the links that name them.
/// </summary>
/// <remarks>
/// What independent tools say of the same volumes (<see cref="AssemblyVolumes"/>) — qpdf's check, and pikepdf and pdf.js
/// resolving every link and bookmark — is the integration suite's <c>DestinationRefereeTests</c>.
/// </remarks>
public partial class CorpusAssemblyTests
{
    [Fact]
    public void Merged_contract_keeps_every_link_and_bookmark_on_its_page()
    {
        using var volume = DestinationVolume.Merge(AssemblyVolumes.Contract);
        var chapter = new AssemblyNavigation(volume.Sources[2]);

        CountLinks(chapter, link => link.Page is not null).Should().Be(26, "the book chapter links within itself");
        chapter.Bookmarks().Count(item => item.Depth == 0).Should().Be(7);
        chapter.NamedDestinations.Should().BePositive();
        volume.Faults().Should().BeEmpty();
    }

    [Fact]
    public void Colliding_named_destinations_are_renamed_and_links_follow()
    {
        using var volume = DestinationVolume.Merge(AssemblyVolumes.Colliding);
        var renamed = volume.Report.Entries.Where(entry => entry.Code == PdfOperationCode.DestinationRenamed).ToList();

        renamed.Should().HaveCount(16, "the second and third copies' eight names each collide with the first's");
        renamed.Select(entry => entry.Part).Should().OnlyContain(part => part == 1 || part == 2);
        new AssemblyNavigation(volume.Merged).NamedDestinations.Should().Be(24, "each copy keeps its eight, under one name each");

        foreach (var source in volume.Sources)
        {
            CountLinks(new AssemblyNavigation(source), link => link.Page is not null).Should().Be(8);
        }

        volume.Faults().Should().BeEmpty("each copy's links open its own pages");
    }

    [Fact]
    public void Outlines_and_links_resolve_after_merge()
    {
        using var volume = DestinationVolume.Merge(AssemblyVolumes.Outlined);
        var (methods, guide, course, regulation) = (
            new AssemblyNavigation(volume.Sources[0]),
            new AssemblyNavigation(volume.Sources[1]),
            new AssemblyNavigation(volume.Sources[2]),
            new AssemblyNavigation(volume.Sources[4]));

        methods.PageCount.Should().Be(86);
        methods.Bookmarks().Count(item => item.Depth == 0).Should().Be(14);
        CountLinks(guide, link => link.Page is not null).Should().Be(80);
        guide.Bookmarks().Count(item => item.Depth == 0).Should().Be(5);
        course.Bookmarks().Should().HaveCount(52);
        course.View().Rotations.Should().OnlyContain(rotation => rotation == 90, "every page of the course is turned");
        new AssemblyNavigation(volume.Sources[3]).NamedDestinations.Should().BePositive("the legal history names its destinations in a tree");
        regulation.NamedDestinations.Should().BePositive();
        CountLinks(regulation, link => link.Uri is not null).Should().Be(55);
        volume.Faults().Should().BeEmpty("URI links are untouched and internal ones follow their pages");
    }

    private static int CountLinks(AssemblyNavigation navigation, Func<NavigationLink, bool> predicate)
    {
        var count = 0;

        for (var page = 0; page < navigation.PageCount; page++)
        {
            count += navigation.Links(page).Count(predicate);
        }

        return count;
    }

    /// <summary>Corpus documents merged whole, in order, and the volume written, read back.</summary>
    private sealed class DestinationVolume : IDisposable
    {
        private DestinationVolume(List<PdfDocument> sources, PdfDocument merged, PdfOperationReport report)
        {
            Sources = sources;
            Merged = merged;
            Report = report;
        }

        public List<PdfDocument> Sources { get; }

        public PdfDocument Merged { get; }

        public PdfOperationReport Report { get; }

        public static DestinationVolume Merge(IReadOnlyList<string> files)
        {
            var sources = new List<PdfDocument>();

            foreach (var file in files)
            {
                sources.Add(new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file)));
            }

            var parts = new PageAssemblyWriter.Part[sources.Count];

            for (var part = 0; part < parts.Length; part++)
            {
                parts[part] = new(sources[part], [.. Enumerable.Range(0, sources[part].Pages.Count)]);
            }

            var output = new MemoryStream();
            var result = PageAssemblyWriter.Write(parts, output, null, default);
            return new(sources, new PdfReader().Open(output.ToArray()), result.Report);
        }

        /// <summary>What keeps the volume from holding every part's navigation, as the library reads both.</summary>
        public List<string> Faults() =>
            NavigationView.Faults(new AssemblyNavigation(Merged).View(), [.. Sources.Select(source => new AssemblyNavigation(source).View())]);

        public void Dispose()
        {
            Merged.Dispose();

            foreach (var source in Sources)
            {
                source.Dispose();
            }
        }
    }
}
