using AdCodicem.Pdf.Content;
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

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            (await _veraPdf.VerdictAsync(Mark(file, $"marks-{mode}", mode, source: true))).Should().Be(expected, $"veraPDF upholds the claim of {file} marked, saved as {mode}");
        }
    }

    [Theory]
    [MemberData(nameof(Rejected))]
    public async Task Default_marks_add_no_failure(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var claim = Corpus.Get(file).Expect.ClaimsConformance!["PDF/A-".Length..];

        var before = await _veraPdf.FailedRulesAsync(Corpus.PathOf(file), claim);
        var after = await _veraPdf.FailedRulesAsync(Mark(file, "marks-rejected", PdfSaveMode.FullRewrite, source: false), claim);

        after.Keys.Should().BeSubsetOf(before.Keys);
    }

    [Theory]
    [MemberData(nameof(Tagged))]
    public async Task Tagged_documents_stay_as_accessible_as_they_were(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var before = (await _veraPdf.FailedUaRulesAsync(Corpus.PathOf(file))).Keys.ToHashSet();

        using (var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            if (document.Catalog!.Get(PdfName.Get("Lang")) is null)
            {
                _ = before.Add(Language);
            }
        }

        var after = await _veraPdf.FailedUaRulesAsync(Mark(file, "marks-tagged", PdfSaveMode.Incremental, source: false));

        after.Keys.Should().BeSubsetOf(before);
    }

    /// <summary>
    /// Marks every page of <paramref name="file"/> as a case file has it: a framed exhibit stamp, a header and a footer, a gray watermark under the page,
    /// what the caller draws and, where <paramref name="source"/> says so, the document's own first page, tagged where it is, as a letterhead.
    /// </summary>
    private string Mark(string file, string prefix, PdfSaveMode mode, bool source)
    {
        var options = CorpusOptions.For(Corpus.Get(file));
        var path = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        using var document = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        using var letterhead = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var stamper = new PdfStamper();
        stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Exhibit 12").Framed(PdfLineFrame.Default).AtTopRight().KnownAs("exhibit").Build());
        stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Header(header => header.Left("Case 24/118")).Footer(footer => footer.Center("Page {page} of {pages}")).Build());
        stamper.Stamp(document, PdfStamp.Watermark("COPY").ToBuilder().Under().Faded(1).KnownAs("watermark").Build());
        stamper.Draw(document, (PdfPageIndex)0, static canvas => canvas.DrawText("Received", 40, 40, PdfTextStyle.Default));

        if (source)
        {
            stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Under().KnownAs("letterhead").Build());
        }

        _ = document.Save(path, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
        return path;
    }
}
