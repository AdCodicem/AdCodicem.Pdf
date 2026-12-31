using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// What veraPDF says of the documents marked with the default options (M09, slice 3): a claim it upheld it upholds still, and where it
/// found faults, or runs PDF/UA's rules on a tagged document, it finds no fault of another kind.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class VeraPdfStampRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    /// <summary>The rule on the language of a text, an artifact's too, which every text breaks where the catalog states none.</summary>
    private const string Language = "7.2-34";

    /// <summary>The rule that asks for a metadata packet, and the one that asks the packet to name PDF/UA, which says nothing where there is none.</summary>
    private const string Metadata = "7.1-8", Identification = "5-1";

    private readonly VeraPdfReferee _veraPdf = new(referee);

    public static TheoryData<string> Upheld => VeraPdfRoundTripTests.Upheld;

    /// <summary>
    /// The documents whose claim veraPDF rejects, but the two without the output intent any color of the device's asks for: marks break
    /// the claim there, which is refused, or reported (<c>CorpusStampTests.A_mark_never_breaks_a_claim_in_silence</c>).
    /// </summary>
    public static TheoryData<string> Rejected => [.. Corpus.PathsWhere(static document =>
        document.Origin != "remote" && document.Expect.ConformanceValid == false && document.Expect.ClaimsConformance is not null && !document.Expect.Encrypted).Where(static file =>
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        return document.Claims.Read().IntentComponents > 0;
    })];

    public static TheoryData<string> Tagged => [.. StampedOutput.Documents.Select(row => row.Data).Where(static file =>
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        return !document.WasRepaired && document.Catalog.GetDictionary(PdfName.StructTreeRoot) is not null && document.Pages.All(static page => page.Id is not null);
    })];

    [Theory]
    [MemberData(nameof(Upheld))]
    public async Task Default_marks_keep_every_pdfa_claim(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var expected = new VeraPdfVerdict(Corpus.Get(file).Expect.ClaimsConformance!, true);
        var modes = Enum.GetValues<PdfSaveMode>();

        var verdicts = await _veraPdf.VerdictsAsync([.. modes.Select(mode => Mark(file, $"marks-{mode}", mode, source: true))]);

        verdicts.Should().Equal(modes.Select(_ => expected), $"veraPDF upholds the claim of {file} marked, saved as {string.Join(" and as ", modes)}");
    }

    [Theory]
    [MemberData(nameof(Rejected))]
    public async Task Default_marks_add_no_failure(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var claim = Corpus.Get(file).Expect.ClaimsConformance!["PDF/A-".Length..];

        var failed = await _veraPdf.FailedRulesAsync(claim, [Corpus.PathOf(file), Mark(file, "marks-rejected", PdfSaveMode.FullRewrite, source: false)]);

        failed[1].Keys.Should().BeSubsetOf(failed[0].Keys);
    }

    [Theory]
    [MemberData(nameof(Tagged))]
    public async Task Tagged_documents_stay_as_accessible_as_they_were(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // PDF/A is not what is asked here: a claim of it the marks break is taken out. One of PDF/UA taken out would fail the rule on its identification.
        var path = Mark(file, "marks-tagged", PdfSaveMode.Incremental, source: false, new PdfStamper(static options => options.RemoveBrokenClaims()));
        var failed = await _veraPdf.FailedRulesAsync("ua1", [Corpus.PathOf(file), path], ofInput: true);
        var allowed = failed[0].Keys.ToHashSet();

        if (allowed.Contains(Metadata))
        {
            // A save in PDF 2.0 writes what /Info says in a packet.
            _ = allowed.Add(Identification);
        }

        using (var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            if (document.Catalog!.Get(PdfName.Get("Lang")) is null)
            {
                _ = allowed.Add(Language);
            }
        }

        failed[1].Keys.Should().BeSubsetOf(allowed);
    }

    /// <summary>
    /// A mark in a layer added for it keeps the claim of a part that has layers, and of PDF/UA-1, which ask a name of the configuration and every layer in its order; one printed
    /// only keeps that of part 4, which alone lets the configuration follow the usages.
    /// </summary>
    [Fact]
    public async Task A_mark_in_a_layer_keeps_the_claims_that_allow_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        (string File, PdfVisibility Visibility)[] marked =
        [
            ("vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", PdfVisibility.EverywhereAlike),
            ("vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf", PdfVisibility.EverywhereAlike),
            ("vendor/verapdf/pdfa4-metadata-pass.pdf", PdfVisibility.EverywhereAlike),
            ("vendor/verapdf/pdfa4-metadata-pass.pdf", PdfVisibility.OnlyWhenPrinted),
            ("vendor/verapdf/pdfa4-metadata-pass.pdf", PdfVisibility.OnlyOnScreen),
        ];

        var verdicts = await _veraPdf.VerdictsAsync([.. marked.Select(mark => InLayer(mark.File, mark.Visibility))]);
        var chapter = await _veraPdf.FailedUaRulesAsync(InLayer("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", PdfVisibility.EverywhereAlike));

        verdicts.Should().Equal(marked.Select(static mark => new VeraPdfVerdict(Corpus.Get(mark.File).Expect.ClaimsConformance!, true)));
        chapter.Should().BeEmpty();
    }

    /// <summary>A layer added to a document that has another configuration, whose order is an object, is in the order of both, as PDF/A asks.</summary>
    [Fact]
    public async Task A_layer_added_beside_configurations_keeps_the_claim()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] files = ["vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", "vendor/verapdf/pdfa4-metadata-pass.pdf"];

        var verdicts = await _veraPdf.VerdictsAsync([.. files.Select(BesideConfiguration)]);

        verdicts.Should().Equal(files.Select(static file => new VeraPdfVerdict(Corpus.Get(file).Expect.ClaimsConformance!, true)));
    }

    /// <summary>
    /// A stamp printed only breaks a claim of PDF/A before part 4, in a clause for each form: it is refused, unless the claim may go, and veraPDF, which runs the profile of the
    /// claim all the same, then finds the clauses the report names, and no other but those of what a document that claims nothing is written without: the claim, and in part 1 what lists the glyphs of a font.
    /// </summary>
    [Fact]
    public async Task A_print_only_stamp_on_pdfa_is_refused_unless_the_claim_may_go()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        (string File, bool IsAnnotation, string Flavour, string Clauses, string[] Unclaimed)[] claiming =
        [
            ("vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", false, "2a", "6.9", ["6.6.4"]),
            ("vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf", false, "3u", "6.9", ["6.6.4"]),
            ("vendor/verapdf/pdfa3b-embedded-pass.pdf", true, "3b", "6.3.2", ["6.6.4"]),
            ("vendor/verapdf/pdfa1b-annotations-pass.pdf", true, "1b", "6.5.2 and 6.5.3", ["6.7.11", "6.3.5"]),
        ];

        foreach (var (file, isAnnotation, flavour, clauses, unclaimed) in claiming)
        {
            var stamp = PdfStamp.CreateBuilder().Line("COPIE").OnlyWhenPrinted().Build();
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            document.Invoking(refusing => new PdfStamper().Stamp(refusing, stamp)).Should().Throw<PdfConformanceException>();
            new PdfStamper(static options => options.RemoveBrokenClaims()).Stamp(document, stamp);
            document.PendingReport.Entries.Should().ContainSingle(file).Which.Message.Should().Contain($", {clauses})");

            var path = SeenOnlyStamp.Write(output, file, PdfVisibility.OnlyWhenPrinted, isAnnotation, new PdfStamper(static options => options.RemoveBrokenClaims()));
            var failed = await _veraPdf.FailedRulesAsync(path, flavour);

            failed.Keys.Select(static rule => rule[..rule.LastIndexOf('-')]).Distinct().Should().BeEquivalentTo([.. clauses.Split(" and "), .. unclaimed], file);
        }
    }

    /// <summary>A stamp printed only of a document that claims PDF/UA-1 has its place in the structure, and breaks no rule.</summary>
    [Fact]
    public async Task A_print_only_stamp_keeps_the_claim_of_pdfua()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Chapter = "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf";

        var printed = await _veraPdf.FailedUaRulesAsync(SeenOnlyStamp.Write(output, Chapter, PdfVisibility.OnlyWhenPrinted, isAnnotation: true));
        var shown = await _veraPdf.FailedUaRulesAsync(SeenOnlyStamp.Write(output, Chapter, PdfVisibility.OnlyOnScreen, isAnnotation: true));

        printed.Should().BeEmpty();
        shown.Should().BeEmpty();
    }

    private string InLayer(string file, PdfVisibility visibility)
    {
        var path = output.PathOf($"in-layer-{visibility}-{Path.GetFileName(file)}");
        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var mark = PdfStamp.CreateBuilder().Drawing(80, 20, static canvas => canvas.Content.Rectangle(0, 0, 80, 4).Fill()).InLayer("Mentions").Build() with { Visibility = visibility };
        new PdfStamper().Stamp(document, mark);
        document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
        return path;
    }

    private string BesideConfiguration(string file)
    {
        var path = output.PathOf($"beside-configuration-{Path.GetFileName(file)}");
        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var first = document.Layers.Add("Notes");
        var order = new PdfArray(1);
        order.Add(document.ReferenceTo(first.Id));
        var other = new PdfDictionary(2);
        other.Set(PdfName.Get("Name"), PdfString.FromText("Reading"));
        other.Set(PdfName.Get("Order"), document.AddObject(order));
        var configurations = new PdfArray(1);
        configurations.Add(document.AddObject(other));
        var catalog = document.Catalog!.Clone();
        var properties = catalog.GetDictionary(PdfName.Get("OCProperties"))!.Clone();
        properties.Set(PdfName.Get("Configs"), configurations);
        catalog.Set(PdfName.Get("OCProperties"), properties);
        document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id, catalog);

        _ = document.Layers.Add("Mentions");

        document.Layers.Configurations.Should().ContainSingle().Which.Panel.Should().HaveCount(2);
        document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
        return path;
    }

    /// <summary>
    /// Marks every page of <paramref name="file"/> as a case file has it: a framed exhibit stamp, a separator page before it, a header and a footer, a Bates number that its label mirrors, a gray watermark under the page,
    /// what the caller draws, on one page and on each, and, where <paramref name="source"/> says so, the document's own first page, tagged where it is, as a letterhead.
    /// </summary>
    private string Mark(string file, string prefix, PdfSaveMode mode, bool source, PdfStamper? putBy = null)
    {
        var stamper = putBy ?? new PdfStamper();
        var options = CorpusOptions.For(Corpus.Get(file));
        var path = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        using var document = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        using var letterhead = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        _ = stamper.Stamp(document, PdfExhibitStamp.French("Martin").ToBuilder().InsertSeparators().Build(), [new PdfPiece(PdfExhibitNumber.Create("12")) { Title = "Lease" }]);
        stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Header(header => header.Left("Case 24/118")).Footer(footer => footer.Center("Page {page} of {pages}")).Build());
        stamper.Stamp(document, PdfStamp.Watermark("COPY").ToBuilder().Under().Faded(1).KnownAs("watermark").Build());
        _ = stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("ABC").MirrorInPageLabels().Build(), PdfBatesNumber.First);
        stamper.Draw(document, (PdfPageIndex)0, static canvas => canvas.DrawText("Received", 40, 40, PdfTextStyle.Default));

        stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(80, 20, static (canvas, page) =>
        {
            _ = canvas.Content.Rectangle(0, 0, 80.0 * page.Number / page.Count, 4).Fill();
            canvas.DrawText($"{page.Number}", 0, 6, PdfTextStyle.Default);
        }).AtMiddleRight().KnownAs("drawing").Build());

        if (source)
        {
            stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Under().KnownAs("letterhead").Build());
        }

        _ = document.Save(path, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
        return path;
    }
}
