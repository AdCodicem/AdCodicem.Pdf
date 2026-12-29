using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M09's slice 10 on the corpus: pages fitted to A4 have its boxes, and every annotation and every destination on them stands where the
/// page's fit, worked out here from its boxes alone, puts it.
/// </summary>
public class CorpusNormalizeTests
{
    private static readonly PdfName Annots = PdfName.Annots;
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName Rect = PdfName.Get("Rect");

    /// <summary>The documents the milestone names: Letter with links, landscape, a card, two sizes, a user unit, an origin below 0, markup.</summary>
    public static TheoryData<string> Named =>
    [
        "vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf",
        "vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum.pdf",
        "vendor/us-federal/distiller3-mac-msha-crusher-dust-card-1997.pdf",
        "vendor/us-federal/acrobat3-import-irs-1040-1988-scan.pdf",
        "vendor/pdf-association/handwritten-compacted-syntax.pdf",
        "vendor/us-federal/xerox-workcentre-5755-ocr-hud-fonsi-mrc.pdf",
        "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf",
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf",
    ];

    /// <summary>Every other document whose pages the manifest counts and that can be read whole.</summary>
    public static TheoryData<string> Others => [.. Corpus.PathsWhere(document =>
        document.Expect.Pages is not null && document.Expect.CatalogRecoverable && !document.Expect.Encrypted).Except(Named.Select(row => row.Data))];

    [Theory]
    [MemberData(nameof(Named))]
    public void Fitting_to_a4_moves_text_and_links_together(string file)
    {
        Fit(file, PdfSaveMode.FullRewrite).Should().BeEmpty(file);
        Fit(file, PdfSaveMode.Incremental).Should().BeEmpty(file);
    }

    [Theory]
    [MemberData(nameof(Others))]
    public void Every_document_is_fitted_to_a4_with_what_lies_on_its_pages(string file) => Fit(file, PdfSaveMode.FullRewrite).Should().BeEmpty(file);

    /// <summary>The comparisons above compare something: the two guides have links to points, and the second one an outline to points.</summary>
    [Theory]
    [InlineData("vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf", "upper right")]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf", "link")]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf", "outline item")]
    public void The_documents_named_hold_what_moves(string file, string what)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));

        Read(document).Should().Contain(place => place.What == what);
    }

    /// <summary>Fits every page of <paramref name="file"/> to A4, and gives what is not where it should be once saved and opened again.</summary>
    private static List<string> Fit(string file, PdfSaveMode mode)
    {
        var entry = Corpus.Get(file);
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(CorpusPageTests.Every_page_resolves_what_it_inherits)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var cancellation = TestContext.Current.CancellationToken;
        var options = CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false };
        using var document = new PdfReader(options).Open(Corpus.PathOf(file));

        if (document.Pages.Any(page => page.Id is not { } id || document.GetObject(id) is not PdfDictionary))
        {
            // A page written in its node's array, or that is a stream, which no valid file writes, is refused, and nothing changes.
            ((Action)(() => document.Pages.FitTo(PdfPageSize.A4))).Should().Throw<InvalidOperationException>();
            document.Changes.Should().BeNull();
            return [];
        }


        var before = Read(document);
        var placements = document.Pages.Select(Placement).ToArray();
        document.Pages.FitTo(PdfPageSize.A4);
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode, AllowInvalidatingSignatures = true }, cancellationToken: cancellation);
        using var saved = new PdfReader(options).Open(output.ToArray(), cancellationToken: cancellation);
        var after = Read(saved);
        var differences = new List<string>();

        foreach (var page in saved.Pages)
        {
            var (width, height) = (page.MediaBox.Width, page.MediaBox.Height);

            if (page.MediaBox != page.CropBox || page.MediaBox is not { Left: 0, Bottom: 0 } || page.UserUnit != 1 ||
                (Math.Min(width, height), Math.Max(width, height)) != (595.276, 841.89))
            {
                differences.Add(string.Create(CultureInfo.InvariantCulture, $"page {page.Index}: {page.MediaBox}, crop {page.CropBox}"));
            }
        }

        if (before.Count != after.Count)
        {
            differences.Add(string.Create(CultureInfo.InvariantCulture, $"{before.Count} places, then {after.Count}"));
        }

        foreach (var ((page, x, y, what), moved) in before.Zip(after))
        {
            var (expectedX, expectedY) = placements[page](x ?? 0, y ?? 0);

            if (moved.What != what || moved.Page != page || Far(x, expectedX, moved.X) || Far(y, expectedY, moved.Y))
            {
                differences.Add(string.Create(CultureInfo.InvariantCulture, $"{what} on page {page}: ({x}, {y}) to ({moved.X}, {moved.Y}), expected ({expectedX}, {expectedY})"));
            }
        }

        return differences;

        static bool Far(double? from, double expected, double? to) => from is null != to is null || (to is { } value && Math.Abs(value - expected) > 0.01);
    }

    /// <summary>Gives where the fit puts a point of a page, from the page's visible box, its user unit and A4 turned to its orientation.</summary>
    private static Func<double, double, (double X, double Y)> Placement(PdfPage page)
    {
        var box = page.CropBox;

        // The two axes trade places on a page turned by a quarter, and so do the size's sides: its own coordinates see an upright page.
        var landscape = box.Width > box.Height;
        var quarter = page.Rotate.Value is 90 or 270;
        var square = box.Width == box.Height;
        var (width, height) = (square ? quarter : landscape) ? (841.89, 595.276) : (595.276, 841.89);
        var scale = Math.Min(width / box.Width, height / box.Height);
        var (left, bottom) = ((width - (scale * box.Width)) / 2, (height - (scale * box.Height)) / 2);
        return (x, y) => (left + (scale * (x - box.Left)), bottom + (scale * (y - box.Bottom)));
    }

    /// <summary>
    /// Gives each corner of each annotation's rectangle, and each point a link or an outline item leads to, with the page it is on: a
    /// coordinate a destination leaves out is null.
    /// </summary>
    private static List<(int Page, double? X, double? Y, string What)> Read(PdfDocument document)
    {
        var places = new List<(int Page, double? X, double? Y, string What)>();
        var reader = new DestinationReader(document);
        var listed = new HashSet<PdfObjectId>();

        foreach (var page in document.Pages)
        {
            foreach (var raw in page.Dictionary.GetArray(Annots) ?? [])
            {
                if ((raw is PdfReference reference && !listed.Add(reference.Id)) || raw.AsDictionary() is not { } annotation)
                {
                    continue;
                }

                if (PdfPage.Box(annotation.GetRaw(Rect)) is { } rectangle)
                {
                    places.Add((page.Index, rectangle.Left, rectangle.Bottom, "lower left"));
                    places.Add((page.Index, rectangle.Right, rectangle.Top, "upper right"));
                }

                if (annotation.GetRaw(Dest) is { } direct)
                {
                    Add(reader.Read(direct), "link");
                }
                else if (annotation.GetDictionary(PdfName.Get("A")) is { } action && action.GetName(PdfName.Get("S")) is { Value: "GoTo" } &&
                    action.GetRaw(PdfName.Get("D")) is { } target)
                {
                    Add(reader.Read(target), "link");
                }
            }
        }

        var items = new Stack<PdfOutlineItem>(document.Outline.Items);

        while (items.TryPop(out var item))
        {
            Add((item.Target as PdfPageTarget)?.Destination, "outline item");

            foreach (var child in item.Children)
            {
                items.Push(child);
            }
        }

        return places;

        void Add(PdfDestination? destination, string what)
        {
            if (destination is not null && (destination.Left ?? destination.Top) is not null)
            {
                places.Add((destination.Page, destination.Left, destination.Top, what));
            }
        }
    }
}
