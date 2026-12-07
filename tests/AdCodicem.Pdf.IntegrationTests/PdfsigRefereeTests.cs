namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Pins <c>pdfsig</c>'s verdict and signed ranges for each signature of the signed committed documents, the
/// baseline an incremental update is held to: every signature valid before, valid after, over the same ranges
/// (<see cref="SignedDocuments"/>).</summary>
[Collection(RefereeCollection.Name)]
public class PdfsigRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private readonly PdfsigReferee _pdfsig = new(referee);

    public static TheoryData<string> SignedFiles => SignedDocuments.Files();

    [Theory]
    [MemberData(nameof(SignedFiles))]
    public async Task Each_signature_has_the_verdict_and_ranges_of_the_original(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var signatures = await _pdfsig.VerifyAsync(file);

        signatures.Select(Describe).Should().Equal(SignedDocuments.Expected[file].Select(signature =>
            $"{signature.Field}: {signature.Validation} {string.Join(", ", signature.SignedRanges)} {signature.CoversWholeDocument}"));
    }

    [Theory]
    [MemberData(nameof(SignedFiles))]
    public async Task Signatures_valid_before_an_update_are_valid_after(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = IncrementalOutput.Write(output, file);
        var signatures = await _pdfsig.VerifyAsync(written);

        // The same verdicts over the same ranges; no signature covers the whole file once a revision follows it.
        signatures.Select(Describe).Should().Equal(SignedDocuments.Expected[file].Select(signature =>
            $"{signature.Field}: {signature.Validation} {string.Join(", ", signature.SignedRanges)} False"));
    }

    [Fact]
    public async Task An_unsigned_placeholder_is_a_signature_pdfsig_cannot_verify()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var signature = (await _pdfsig.VerifyAsync(SignedDocuments.Placeholder)).Should().ContainSingle().Subject;

        signature.Field.Should().Be("Signature1");
        signature.IsValid.Should().BeFalse();
        signature.Validation.Should().Be(SignedDocuments.NotVerified);
        signature.SignedRanges.Should().BeEmpty("its /ByteRange holds placeholders, which pdfsig rejects");
    }

    [Fact]
    public async Task Usage_rights_are_not_signatures_pdfsig_sees()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        (await _pdfsig.VerifyAsync(SignedDocuments.UsageRights)).Should().BeEmpty();
    }

    private static string Describe(PdfsigSignature signature) =>
        $"{signature.Field}: {signature.Validation} {string.Join(", ", signature.SignedRanges)} {signature.CoversWholeDocument}";
}
