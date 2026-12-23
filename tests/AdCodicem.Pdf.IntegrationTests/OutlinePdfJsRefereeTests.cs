using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M07's outline as a value held to pdf.js: each committed document of the corpus that gives an outline lists the bookmarks
/// pdf.js lists — <c>getOutline</c> —, in its order, at its levels, each opening the page pdf.js opens.
/// </summary>
/// <remarks>
/// The documents damaged on purpose are left out: pdf.js refuses some of them, which the library repairs. So are the two others
/// it refuses.
/// </remarks>
[Collection(PdfJsRefereeCollection.Name)]
public class OutlinePdfJsRefereeTests(PdfJsRefereeContainer container)
{
    /// <summary>What pdf.js does not open: a page written as a stream, and a table that disagrees with an object's generation.</summary>
    private static readonly string[] Refused = ["handwritten-dict-is-stream.pdf", "groff-distiller405-mac-usgs-gps-noise-spectra.pdf"];

    [Fact]
    public async Task The_outline_read_is_the_one_pdf_js_lists()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var paths = new List<string>();
        var outlines = new List<IReadOnlyList<NavigationBookmark>>();

        foreach (var file in Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Origin != "remote" && !document.File.Contains("/damaged/", StringComparison.Ordinal)
            && !Refused.Contains(Path.GetFileName(document.File))))
        {
            using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

            if (document.Catalog.GetDictionary(PdfName.Outlines) is not null)
            {
                paths.Add(Corpus.PathOf(file));
                outlines.Add(Listed(document.Outline));
            }
        }

        var views = await new PdfJsReferee(container).NavigationAsync([.. paths]);
        var faults = new List<string>();

        for (var at = 0; at < paths.Count; at++)
        {
            var (read, listed) = (outlines[at], views[at].Outline);

            for (var item = 0; item < Math.Max(read.Count, listed.Count); item++)
            {
                var (ours, theirs) = (item < read.Count ? read[item] : (NavigationBookmark?)null, item < listed.Count ? listed[item] : (NavigationBookmark?)null);

                // The page this item names is none the page tree lists, which pdf.js opens at the first page.
                if (ours != theirs && (Path.GetFileName(paths[at]), item) != ("handwritten-cyclic-toc.pdf", 2))
                {
                    faults.Add(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(paths[at])}, item {item}: read as {ours}, listed as {theirs}"));
                }
            }
        }

        faults.Should().BeEmpty();
        outlines.Count(outline => outline.Count > 0).Should().BeGreaterThan(5, "the corpus holds outlines of several producers");
    }

    /// <summary>Gives the items as a referee lists them, depth first.</summary>
    private static List<NavigationBookmark> Listed(PdfOutline outline)
    {
        var listed = new List<NavigationBookmark>(outline.Count);
        var pending = new Stack<(PdfOutlineItem Item, int Depth)>();
        Push(outline.Items, 0);

        while (pending.TryPop(out var next))
        {
            var page = next.Item.Target switch
            {
                PdfPageTarget target => target.Destination.Page.Value,
                PdfNamedDestinationTarget { Destination: { } destination } => destination.Page.Value,
                PdfNamedDestinationTarget or PdfRemoteTarget or PdfEmbeddedTarget or PdfUriTarget or PdfOtherTarget or null => (int?)null,
            };
            listed.Add(new(next.Item.Title, next.Depth, page));
            Push(next.Item.Children, next.Depth + 1);
        }

        return listed;

        void Push(IReadOnlyList<PdfOutlineItem> items, int depth)
        {
            for (var at = items.Count - 1; at >= 0; at--)
            {
                pending.Push((items[at], depth));
            }
        }
    }
}
