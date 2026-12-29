using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// What pyHanko, run in a container, says of signed documents marked after their signatures: each signature intact over the
/// revision it closes, and a certification that forbids the marks broken by them where the caller insisted (M09 slice 4).
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PyHankoStampRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PyHankoReferee _pyHanko = new(referee);

    public static TheoryData<string> SignedFiles => SignedDocuments.Files();

    [Theory]
    [MemberData(nameof(SignedFiles))]
    public async Task Each_signature_still_covers_its_revision_once_marks_are_written_after_it(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var expected = SignedDocuments.Expected[file];
        var before = await _pyHanko.CoverageAsync(Corpus.PathOf(file));

        var written = MarkedOutput.Write(output, file, "pyhanko-marked", out _);
        var after = await _pyHanko.CoverageAsync(written);

        after.Select(signature => signature.Field).Should().Equal(before.Select(signature => signature.Field));
        after.Select(signature => signature.Coverage).Should().Equal(
            expected.Select(signature => signature.Coverage == PyHankoCoverage.EntireFile ? PyHankoCoverage.EntireRevision : signature.Coverage),
            $"no signature of {file} covers the marks, and each covers what it signed");
        (await _pyHanko.IntegrityAsync(written)).Should().Equal(await _pyHanko.IntegrityAsync(Corpus.PathOf(file)), $"no byte {file}'s signatures cover changed");
    }

    [Fact]
    public async Task Marks_insisted_on_are_a_change_the_certification_does_not_permit()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Certified = "vendor/us-federal/itext-govinfo-us-code-certified.pdf";

        var written = MarkedOutput.Write(output, Certified, "pyhanko-insisted", out var result);

        result.Diagnostics.Should().ContainSingle(report => report.Code == Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated);
        (await _pyHanko.ModificationsAsync(Corpus.PathOf(Certified)))!.Should().Equal(("USGPOSignature", "NONE"));
        (await _pyHanko.ModificationsAsync(written))!.Should().ContainSingle().Which.Level.Should().BeOneOf("SUSPICIOUS", "OTHER");
    }
}
