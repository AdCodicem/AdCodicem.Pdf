using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Every committed document with a line stamped on every page, put to poppler and to qpdf (M09, slice 1): <c>pdftotext</c> finds
/// the words each page had and the stamp's, and <c>qpdf --check</c> has no complaint it did not have of the original.
/// </summary>
[Collection(RefereeCollection.Name)]
public class PopplerStampRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    /// <summary>What poppler cannot open as it came, and so has nothing to compare with (<see cref="PopplerRefereeTests"/>).</summary>
    private const string Unopenable = "poppler cannot open the original";

    private readonly PopplerReferee _poppler = new(referee);

    public static TheoryData<string> Documents => StampedOutput.Documents;

    public static TheoryData<string> DocumentsWithText => StampedOutput.DocumentsWithText;

    [Theory]
    [MemberData(nameof(DocumentsWithText))]
    public async Task A_stamped_page_says_its_words_and_the_stamp(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_stamped_page_says_its_words_and_the_stamp)), $"{file}: {entry.Expect.Unsupported}");
        var (path, unverified) = StampedOutput.Write(output, file, "stamp-poppler", PdfSaveMode.FullRewrite);

        var before = await WordsAsync(file);
        var after = await WordsAsync(path);
        after.Should().NotBeNull($"poppler opens {file} stamped");

        foreach (var text in (entry.Expect.TextContains ?? []).Select(text => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))))
        {
            // The manifest says what our own extraction finds; poppler may break or order the original's words otherwise.
            if (before is null || Said(before).Contains(text, StringComparison.Ordinal))
            {
                Said(after!).Should().Contain(text);
            }
        }

        Assert.SkipWhen(before is null, Unopenable);

        // Where the table of a file is lost, poppler may take an object as it was before an update: what it reads of our own rewrite is then
        // what the stamp was added to.
        if (before!.Zip(after!).Any(static page => page.First.Except(page.Second).Any()) && StampedOutput.RewriteRepaired(output, file) is { } rewritten)
        {
            before = await WordsAsync(rewritten);
        }

        StampedOutput.ShouldSayTheirWordsAndTheStamp(file, before!, after!, unverified);
    }

    [Theory]
    [InlineData("documents/contract/chromium-contract-fr.pdf")]
    [InlineData("vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf")]
    public async Task A_stamp_and_a_text_put_as_annotations_are_said_with_the_page(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf($"annotated-poppler-{file.Replace('/', '_')}");

        using (var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            var annotator = new PdfAnnotator();
            _ = annotator.Stamp(document, PdfStamp.CreateBuilder().Line("MARKED").OnPages(0).Build());
            _ = annotator.Add(document, default, PdfFreeText.In(new PdfRectangle(100, 100, 300, 300), "WRITTEN"));
            document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
        }

        var (before, after) = (await WordsAsync(file), await WordsAsync(path));
        after![0].Should().BeEquivalentTo([.. before![0], "MARKED", "WRITTEN"]);
        after.Skip(1).Should().BeEquivalentTo(before.Skip(1));
        (await CheckAsync(path)).Rank.Should().BeLessThanOrEqualTo((await CheckAsync(file)).Rank);
    }

    /// <summary>The first page as a viewer shows it, and as poppler prints it: to the pixel that of the original where a stamp put as an annotation is not to be seen.</summary>
    [Theory]
    [InlineData("documents/invoice/pdf24-invoice-fr.pdf")]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf")]
    public async Task A_stamp_seen_on_paper_or_on_the_screen_alone_is_there_alone(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var original = await DrawnAsync(file, "original");
        var printed = await DrawnAsync(SeenOnlyStamp.Write(output, file, PdfVisibility.OnlyWhenPrinted, isAnnotation: true), "printed");
        var shown = await DrawnAsync(SeenOnlyStamp.Write(output, file, PdfVisibility.OnlyOnScreen, isAnnotation: true), "shown");

        (printed.OnScreen.SequenceEqual(original.OnScreen), printed.Printed.SequenceEqual(original.Printed)).Should().Be((true, false), "the stamp is printed only");
        (shown.OnScreen.SequenceEqual(original.OnScreen), shown.Printed.SequenceEqual(original.Printed)).Should().Be((false, true), "the stamp is shown only");

        async Task<(byte[] OnScreen, byte[] Printed)> DrawnAsync(string path, string kind)
        {
            var name = $"seen-only-{kind}-{Path.GetFileNameWithoutExtension(file)}";
            var mounted = $"{RefereeOutput.MountPoint}/{name}";
            await Run("pdftoppm", "-r", "72", "-singlefile", "-f", "1", "-l", "1", referee.Map(path), $"{mounted}-screen");

            // Writing PDF is how poppler prints without a printer; what it wrote is drawn then.
            await Run("pdftocairo", "-pdf", "-f", "1", "-l", "1", referee.Map(path), $"{mounted}-printed.pdf");
            await Run("pdftoppm", "-r", "72", "-singlefile", $"{mounted}-printed.pdf", $"{mounted}-paper");
            return (await ReadAsync("screen"), await ReadAsync("paper"));

            Task<byte[]> ReadAsync(string drawn) => File.ReadAllBytesAsync(output.PathOf($"{name}-{drawn}.ppm"), TestContext.Current.CancellationToken);
        }

        async Task Run(params string[] command)
        {
            var (exitCode, _, stderr) = await referee.RunAsync(command);
            exitCode.Should().Be(0, stderr);
        }
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task Qpdf_finds_no_more_fault_with_a_stamped_document(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (rewritten, _) = StampedOutput.Write(output, file, "stamp-qpdf-full", PdfSaveMode.FullRewrite);
        var (updated, _) = StampedOutput.Write(output, file, "stamp-qpdf-update", PdfSaveMode.Incremental);
        var original = await CheckAsync(file);

        foreach (var path in new[] { rewritten, updated })
        {
            var (rank, said) = await CheckAsync(path);
            rank.Should().BeLessThanOrEqualTo(original.Rank, $"qpdf reads {file} stamped no worse than the original:\n{said}");
        }
    }

    public static TheoryData<string> DocumentsToUpdate => StampedOutput.DocumentsToUpdate;

    [Theory]
    [MemberData(nameof(DocumentsToUpdate))]
    public async Task A_stamp_put_again_is_said_once_with_its_new_words(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            var path = StampedOutput.WriteUpdated(output, file, "stamp-again", "CHANGED 43", mode);
            var pages = await WordsAsync(path);
            pages.Should().NotBeNull().And.AllSatisfy(words =>
            {
                words.Should().NotContain("MARKED");
                words.Where(word => word == "CHANGED").Should().ContainSingle();
            }, $"{file}, {mode}");
            (await CheckAsync(path)).Rank.Should().BeLessThanOrEqualTo((await CheckAsync(file)).Rank);
        }
    }

    [Theory]
    [MemberData(nameof(DocumentsToUpdate))]
    public async Task A_document_whose_marks_were_removed_says_and_shows_what_it_did(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var before = (await WordsAsync(file))!;
        var shown = await ShownAsync(file, $"original-{file.Replace('/', '_')}");

        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            var path = StampedOutput.WriteUpdated(output, file, "stamp-removed", other: null, mode);
            (await WordsAsync(path)).Should().BeEquivalentTo(before, options => options.WithStrictOrdering(), $"{file}, {mode}");
            (await ShownAsync(path, Path.GetFileNameWithoutExtension(path))).AsSpan().SequenceEqual(shown).Should().BeTrue($"poppler draws the first page of {file} as it did, {mode}");
            (await CheckAsync(path)).Rank.Should().BeLessThanOrEqualTo((await CheckAsync(file)).Rank);
        }

        async Task<byte[]> ShownAsync(string path, string name)
        {
            var (exitCode, _, stderr) = await referee.RunAsync("pdftoppm", "-r", "36", "-singlefile", "-f", "1", "-l", "1", referee.Map(path), $"{RefereeOutput.MountPoint}/{name}");
            exitCode.Should().Be(0, stderr);
            return await File.ReadAllBytesAsync(output.PathOf($"{name}.ppm"), TestContext.Current.CancellationToken);
        }
    }

    public static TheoryData<string> DamagedDocuments => StampedOutput.DamagedDocuments;

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public async Task Poppler_shows_a_mark_on_the_pages_whose_content_is_damaged(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (path, under) = StampedOutput.WriteSquared(output, file, "stamp-damaged-poppler");

        foreach (var page in under)
        {
            var name = $"{Path.GetFileNameWithoutExtension(path)}-{page}";
            var number = $"{page + 1}";
            var (exitCode, _, stderr) = await referee.RunAsync("pdftoppm", "-r", "72", "-cropbox", "-singlefile", "-f", number, "-l", number, referee.Map(path), $"{RefereeOutput.MountPoint}/{name}");
            exitCode.Should().Be(0, $"poppler draws page {page} of {file} stamped: {stderr}");
            PaintedOf(await File.ReadAllBytesAsync(output.PathOf($"{name}.ppm"), TestContext.Current.CancellationToken))
                .Should().BeGreaterThanOrEqualTo(StampedOutput.ShownAtLeast, $"poppler shows the mark on page {page} of {file}");
        }
    }

    public static TheoryData<string> LabeledDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect.PageLabels is not null && !document.Expect.Encrypted && document.Expect.CatalogRecoverable && !document.Expect.PagesLost)];

    /// <summary>The labels are the manifest's, which <see cref="PageLabelPdfJsRefereeTests"/> holds pdf.js to.</summary>
    [Theory]
    [MemberData(nameof(LabeledDocuments))]
    public async Task Pdftotext_finds_on_each_page_the_footer_pdf_js_labels_predict(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = StampedOutput.WriteFooter(output, file);
        var labels = Corpus.Get(file).Expect.PageLabels!;
        var pages = await WordsAsync(path);
        pages.Should().NotBeNull($"poppler opens {file} with a footer").And.HaveCount(labels.Length);

        for (var i = 0; i < labels.Length; i++)
        {
            string.Join(' ', pages![i]).Should().Contain($"{labels[i]} — {i + 1}/{labels.Length}".TrimStart(), $"page {i} of {file} says its label");
        }
    }

    /// <summary>The drawings that know their page, of the three marks, on upright pages and on turned ones: each page says its own and no other's.</summary>
    [Theory]
    [InlineData("documents/report/chromium-report-fr.pdf", 1)]
    [InlineData("documents/report/chromium-report-fr.pdf", 0.5)]
    [InlineData("vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf", 1)]
    public async Task Each_page_says_what_was_drawn_for_it(string file, double opacity)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var stamper = new PdfStamper();
        stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(90, 20, static (canvas, page) => Say(canvas, $"ZQP{page.Number}/{page.Count}")).AtTopLeft().Faded(opacity).Build());
        _ = stamper.Stamp(
            document,
            PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").OnEveryPage().Drawing(90, 20, static (canvas, page) => Say(canvas, $"ZQE{page.Piece.Number}-{page.PiecePage}")).Faded(opacity).Build(),
            [new PdfPiece(PdfExhibitNumber.Create("7"))]);
        _ = stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("ABC").Drawing(90, 20, static (canvas, page) => Say(canvas, $"ZQ{page.Bates}")).Faded(opacity).Build(), PdfBatesNumber.First);
        var path = output.PathOf($"drawings-{opacity.ToString(CultureInfo.InvariantCulture)}-{file.Replace('/', '_')}");
        _ = document.Save(path, cancellationToken: TestContext.Current.CancellationToken);

        var pages = await WordsAsync(path);

        pages.Should().NotBeNull().And.HaveCount(document.Pages.Count);
        pages!.Select(static words => string.Join(' ', words.Where(static word => word.StartsWith("ZQ", StringComparison.Ordinal)).Order(StringComparer.Ordinal)))
            .Should().Equal(Enumerable.Range(1, pages.Count).Select(page => $"ZQABC{page:D6} ZQE7-{page} ZQP{page}/{pages.Count}"));
        (await CheckAsync(path)).Rank.Should().BeLessThanOrEqualTo((await CheckAsync(file)).Rank);

        static void Say(IPdfCanvas canvas, string text) => canvas.DrawText(text, 0, 5, PdfTextStyle.Default);
    }

    /// <summary>Gives the share of the square of 40 points in the lower left corner of a page drawn at a pixel a point that is magenta, its blended edges left out.</summary>
    private static double PaintedOf(byte[] ppm)
    {
        // "P6", the width and the height, 255, each followed by one white space, then three bytes a pixel.
        var fields = Encoding.ASCII.GetString(ppm, 0, Math.Min(ppm.Length, 40)).Split((char[]?)null, 5);
        var (width, height) = (int.Parse(fields[1], CultureInfo.InvariantCulture), int.Parse(fields[2], CultureInfo.InvariantCulture));
        var start = ppm.Length - (width * height * 3);
        var painted = 0;

        for (var y = height - 39; y < height - 1; y++)
        {
            for (var x = 1; x < 39; x++)
            {
                var pixel = start + (((y * width) + x) * 3);
                painted += ppm[pixel] > 200 && ppm[pixel + 1] < 60 && ppm[pixel + 2] > 200 ? 1 : 0;
            }
        }

        return painted / (38.0 * 38);
    }

    private static string Said(IReadOnlyList<string[]> pages) => string.Join(' ', pages.SelectMany(words => words));

    /// <summary>Gives what <c>qpdf --check</c> concludes, from no fault to errors, and what it said.</summary>
    private async Task<(int Rank, string Said)> CheckAsync(string path)
    {
        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        return (RewriteRefereeTests.Rank(exitCode), stdout + stderr);
    }

    /// <summary>Gives the words of each page, in the order of its content, or null where poppler cannot open the document.</summary>
    private async Task<IReadOnlyList<string[]>?> WordsAsync(string path)
    {
        var (exitCode, text, _) = await referee.RunAsync("pdftotext", "-raw", "-enc", "UTF-8", referee.Map(path), "-");

        // Each page ends in a form feed.
        return exitCode == 0 ? [.. text.Split('\f')[..^1].Select(page => page.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))] : null;
    }
}
