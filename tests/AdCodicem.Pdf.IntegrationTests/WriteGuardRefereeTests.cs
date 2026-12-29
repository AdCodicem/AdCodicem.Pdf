using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds the write guard (M04 slice 9) to pyHanko, run in a container: an update of the GPO's certified United States Code
/// that the guard refuses, written because the caller insisted, is one pyHanko's difference analysis calls suspicious; one
/// it lets through is one pyHanko allows under the certification.
/// </summary>
/// <remarks>
/// An <c>/Info</c> edit alone, which the guard refuses under DocMDP 1 as the ISO text counts it a change, pyHanko allows
/// (<c>LTA_UPDATES</c>, its <c>DocInfoRule</c> and <c>MetadataUpdateRule</c>): the disagreement M04's classification records
/// for the <c>Metadata</c> class. A page changed is what both call forbidden.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class WriteGuardRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private const string Certified = "vendor/us-federal/itext-govinfo-us-code-certified.pdf";
    private const string Field = "USGPOSignature";

    private readonly PyHankoReferee _pyHanko = new(referee);

    [Fact]
    public async Task A_page_changed_under_the_certification_is_refused_and_suspicious_to_pyhanko_when_written()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var written = output.PathOf("write-guard-page-changed.pdf");

        using (var document = new PdfReader().Open(Corpus.PathOf(Certified), cancellationToken: token))
        {
            var kid = (PdfReference)document.Catalog!.GetDictionary(PdfName.Pages)!.GetArray(PdfName.Kids)![0];
            var page = ((PdfDictionary)document.GetObject(kid.Id)).Clone();
            page.Set(PdfName.Get("Rotate"), PdfInteger.Create(90));
            document.SetObject(kid.Id, page);
            var update = new PdfSaveOptions { Mode = PdfSaveMode.Incremental };

            FluentActions.Invoking(() => document.Save(new MemoryStream(), update, cancellationToken: token))
                .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
            document.Save(written, update with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token).Diagnostics
                .Should().Contain(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
        }

        var levels = await _pyHanko.ModificationsAsync(written);

        levels.Should().NotBeNull().And.ContainSingle().Which.Should().Be((Field, "SUSPICIOUS"));
    }

    [Fact]
    public async Task An_info_edit_alone_the_guard_refuses_is_one_pyhanko_allows_when_written()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var written = output.PathOf("write-guard-info-edited.pdf");

        using (var document = new PdfReader().Open(Corpus.PathOf(Certified), cancellationToken: token))
        {
            var info = document.Info!.Clone();
            info.Set(PdfName.Get("Producer"), new PdfString("Edited"u8.ToArray()));
            document.SetInfo(info);
            var update = new PdfSaveOptions { Mode = PdfSaveMode.Incremental };

            FluentActions.Invoking(() => document.Save(new MemoryStream(), update, cancellationToken: token))
                .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
            document.Save(written, update with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token).Diagnostics
                .Should().Contain(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
        }

        var levels = await _pyHanko.ModificationsAsync(written);

        // The recorded disagreement: ISO 32000's DocMDP 1 counts the edit a change; pyHanko's DocInfoRule allows it.
        levels.Should().NotBeNull().And.ContainSingle().Which.Should().Be((Field, "LTA_UPDATES"));
    }

    [Fact]
    public async Task A_security_store_the_guard_lets_through_is_one_pyhanko_allows_under_the_certification()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var written = output.PathOf("write-guard-security-store.pdf");

        using (var document = new PdfReader().Open(Corpus.PathOf(Certified), cancellationToken: token))
        {
            var catalogId = ((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id;
            var catalog = document.Catalog!.Clone();
            var store = new PdfDictionary();
            store.Set(PdfName.Get("Certs"), new PdfArray());
            catalog.Set(PdfName.Get("DSS"), document.AddObject(store));
            document.SetObject(catalogId, catalog);
            _ = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: token);
        }

        var levels = await _pyHanko.ModificationsAsync(written);

        levels.Should().NotBeNull().And.ContainSingle().Which.Should().Be((Field, "LTA_UPDATES"));
    }
}
