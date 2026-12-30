using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M09's slice 10 on the corpus: pages fitted to A4 have its boxes, and every annotation and every destination on them stands where the
/// page's fit, worked out here from its boxes alone, puts it.
/// </summary>
public class CorpusNormalizeTests
{
    private static readonly PdfName Annots = PdfName.Annots;
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName QuadPoints = PdfName.Get("QuadPoints");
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

    /// <summary>The comparisons above compare something: the two guides have links to points, the second one an outline to points, and the third document a highlight.</summary>
    [Theory]
    [InlineData("vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf", "upper right")]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf", "link")]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf", "outline item")]
    [InlineData("vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf", "area")]
    public void The_documents_named_hold_what_moves(string file, string what)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));

        Read(document).Should().Contain(place => place.What == what);
    }

    /// <summary>PDFMaker and InDesign give the box of an artifact, a header or a rule, in the content itself.</summary>
    [Theory]
    [InlineData("vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf", 53)]
    [InlineData("vendor/us-federal/indesign-irs-pub1-arabic.pdf", 1)]
    [InlineData("vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf", 0)]
    public void The_pages_whose_content_gives_a_box_that_stays_are_reported(string file, int pages)
    {
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));
        document.Pages.FitTo(PdfPageSize.A5);
        using var output = new MemoryStream();

        var report = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }).Report;

        report.Entries.Where(entry => entry.Code == PdfOperationCode.AnnotationNotTransformed).Select(entry => entry.PageIndex).Distinct().Should().HaveCount(pages);
    }

    /// <summary>The documents with a page shown turned: MuPDF draws them the same once written upright (<c>MuPdfRenderRefereeTests</c>).</summary>
    public static TheoryData<string> Turned =>
    [
        .. Named.Select(row => row.Data).TakeLast(2),
        "documents/report/qpdf-turned-annotated-pages-fr.pdf",
        .. Corpus.PathsWhere(document => Path.GetFileName(document.File) is
            "distiller7-pscript5-census-housing-units-2005.pdf" or "distiller952-pscript5-kb-pdf-risk-inventory.pdf" or
            "dss-signed-widget-self-parent-startxref-past-eof.pdf" or
            "ricoh-docusign-itextsharp-state-contract-amendment.pdf"),
    ];

    [Theory]
    [MemberData(nameof(Turned))]
    public void Flattening_rotation_leaves_every_annotation_where_the_reader_sees_it(string file)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        var options = CorpusReadingTests.OptionsFor(Corpus.Get(file));
        var cancellation = TestContext.Current.CancellationToken;
        using var document = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: cancellation);
        var before = Shown(document);
        document.Pages.Should().Contain(page => page.Rotate != PdfPageRotation.None);

        document.Pages.FlattenRotation();

        ShownOnceSaved(document, options).Should().Equal(before, IsWhere);
    }

    /// <summary>The converter gives its links the NoRotate flag, which moves none: each stays on its text (#1383).</summary>
    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Flattening_rotation_leaves_the_links_that_ask_to_stay_upright_on_their_text(int degrees)
    {
        using var document = new PdfReader().Open(Corpus.PathOf("vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf"));

        foreach (var index in Enumerable.Range(0, document.Pages.Count))
        {
            document.Pages.Rotate(PdfPageIndex.Create(index), PdfPageRotation.Create(degrees));
        }

        var before = Shown(document);
        before.Should().HaveCount(55, "every link is looked at");

        document.Pages.FlattenRotation();

        ShownOnceSaved(document, PdfReaderOptions.Default).Should().Equal(before, IsWhere);
    }

    /// <summary>Gives where the annotations of <paramref name="document"/> are shown once it is saved, no page of it turned.</summary>
    private static List<(int Page, double Left, double Top, double Right, double Bottom)> ShownOnceSaved(PdfDocument document, PdfReaderOptions options)
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: cancellation);
        using var saved = new PdfReader(options).Open(output.ToArray(), cancellationToken: cancellation);
        saved.Pages.Should().OnlyContain(page => page.Rotate == PdfPageRotation.None);
        return Shown(saved);
    }

    private static bool IsWhere(
        (int Page, double Left, double Top, double Right, double Bottom) now, (int Page, double Left, double Top, double Right, double Bottom) was) =>
        now.Page == was.Page &&
        Math.Abs(now.Left - was.Left) < 0.01 && Math.Abs(now.Top - was.Top) < 0.01 && Math.Abs(now.Right - was.Right) < 0.01 && Math.Abs(now.Bottom - was.Bottom) < 0.01;

    /// <summary>The changes of geometry and the marks a document can be given, by turns, and in any order.</summary>
    private static readonly Action<PdfDocument, int>[] Changes =
    [
        (document, _) => document.Pages.FitTo(PdfPageSize.A4),
        (document, _) => document.Pages.FitTo(PdfPageSize.A5, fit => fit.FillPage()),
        (document, _) => document.Pages.Crop(PdfCropArea.Margins(12.3)),
        (document, _) => document.Pages.MoveOriginToZero(),
        (document, _) => document.Pages.FoldUserUnit(),
        (document, _) => document.Pages.FlattenRotation(),
        (document, rank) => new PdfStamper(options => options.RemoveBrokenClaims()).Stamp(document, PdfStamp.CreateBuilder().Line("COPY").KnownAs(NameOf(rank)).Build()),
        (document, rank) => new PdfStamper(options => options.RemoveBrokenClaims()).Stamp(document, PdfStamp.CreateBuilder().Line("UNDER").Under().KnownAs(NameOf(rank)).Build()),
    ];

    /// <summary>
    /// The same changes give the same bytes, whatever they are; and marks put before or between them give those of marks put last.
    /// </summary>
    [Fact]
    public void The_same_changes_give_the_same_bytes_whenever_the_marks_are_put() =>
        Prop.ForAll(
            Gen.Elements(
                "documents/report/qpdf-turned-annotated-pages-fr.pdf",
                "documents/report/chromium-activity-report-cover-fr.pdf",
                "vendor/pdf-association/handwritten-compacted-syntax.pdf",
                "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf").ToArbitrary(),
            Gen.Choose(0, Changes.Length - 1).ArrayOf(4).ToArbitrary(),
            (string file, int[] changes) =>
            {
                var first = Changed(file, changes);
                return first.AsSpan().SequenceEqual(Changed(file, changes)) &&
                    first.AsSpan().SequenceEqual(Changed(file, [.. changes.OrderBy(change => change >= Changes.Length - 2)]));
            }).QuickCheckThrowOnFailure();

    /// <summary>Names a mark by its rank among those put on the document: a page knows no two by one name.</summary>
    private static string NameOf(int rank) => string.Create(CultureInfo.InvariantCulture, $"mark-{rank}");

    private static byte[] Changed(string file, int[] changes)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));

        var marks = 0;

        foreach (var change in changes)
        {
            Changes[change](document, change >= Changes.Length - 2 ? marks++ : 0);
        }

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return output.ToArray();
    }

    /// <summary>
    /// Gives the rectangle of each annotation as its page is shown, from the upper-left corner of its visible box: but for what
    /// stays upright on a turned page, a note or an annotation that asks for it and is no link, whose rectangle is not where it is shown.
    /// </summary>
    private static List<(int Page, double Left, double Top, double Right, double Bottom)> Shown(PdfDocument document)
    {
        const long NoRotate = 16;
        var shown = new List<(int Page, double Left, double Top, double Right, double Bottom)>();

        foreach (var page in document.Pages)
        {
            var box = page.CropBox;

            foreach (var raw in page.Dictionary.GetArray(Annots) ?? [])
            {
                if (raw.AsDictionary() is { } annotation && PdfPage.Box(annotation.GetRaw(Rect)) is { } at &&
                    annotation.GetName(PdfName.Subtype)?.Value is var subtype && subtype != "Text" &&
                    (subtype == "Link" || ((annotation.GetInteger(PdfName.Get("F")) ?? 0) & NoRotate) == 0))
                {
                    var (left, top, right, bottom) = (at.Left - box.Left, box.Top - at.Top, box.Right - at.Right, at.Bottom - box.Bottom);
                    shown.Add(page.Rotate.Value switch
                    {
                        90 => (page.Index, bottom, left, bottom + at.Height, left + at.Width),
                        180 => (page.Index, right, bottom, right + at.Width, bottom + at.Height),
                        270 => (page.Index, top, right, top + at.Height, right + at.Width),
                        _ => (page.Index, left, top, left + at.Width, top + at.Height),
                    });
                }
            }
        }

        return shown;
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
        _ = document.Save(output, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: cancellation);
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
    /// Gives each corner of each annotation's rectangle and of the areas it covers, and each point a link or an outline item leads to, with the page it is on: a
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

                // The areas of a link or of a highlight, whose words the page's fit moves as well.
                foreach (var corner in (annotation.GetArray(QuadPoints) ?? []).Select(static item => item.AsNumber()).Chunk(2).Where(corner => corner.Length == 2))
                {
                    places.Add((page.Index, corner[0], corner[1], "area"));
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
