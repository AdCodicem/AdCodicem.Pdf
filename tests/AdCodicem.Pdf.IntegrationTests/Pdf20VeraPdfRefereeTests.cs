using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts the PDF/A-4 fixture rewritten from 2.0 to 2.0 to veraPDF, running in a container: the claim it upheld before, it
/// upholds after — as written, and with an <c>/Info</c> the caller set, whose title the save carries into the packet, in a
/// full rewrite and in an incremental update (M03, slice 8, #647; ADR 40).
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class Pdf20VeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private const string Fixture = "vendor/verapdf/pdfa4-metadata-pass.pdf";

    private readonly VeraPdfReferee _veraPdf = new(referee);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task VeraPdf_upholds_the_pdf_a_4_fixture_rewritten_from_2_0_to_2_0(bool infoSet, bool incremental)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = output.PathOf($"pdf20-pdfa4-{(infoSet ? "info-set" : "as-read")}{(incremental ? "-update" : string.Empty)}.pdf");

        using (var document = new PdfReader(CorpusOptions.For(Corpus.Get(Fixture))).Open(Corpus.PathOf(Fixture), cancellationToken: TestContext.Current.CancellationToken))
        {
            if (infoSet)
            {
                var info = new PdfDictionary();
                info.Set(PdfName.Get("Title"), PdfString.FromText("Rewritten in 2.0"));
                document.SetInfo(info);
            }

            var options = new PdfSaveOptions { Version = PdfOutputVersion.Pdf20, Mode = incremental ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite };
            var result = document.Save(written, options, cancellationToken: TestContext.Current.CancellationToken);
            result.Version.Should().Be(PdfVersion.Pdf20);
            result.Diagnostics.Contains(PdfDiagnosticCodes.WriteMetadataMovedToXmp).Should().Be(infoSet);
        }

        var before = await _veraPdf.VerdictAsync(Fixture);
        var after = await _veraPdf.VerdictAsync(written);

        before.Should().Be(new VeraPdfVerdict("PDF/A-4", true));
        after.Should().Be(before, "veraPDF upholds after the rewrite the claim it upheld before");
    }
}
