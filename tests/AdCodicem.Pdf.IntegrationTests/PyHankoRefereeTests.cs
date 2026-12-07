namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Pins pyHanko's coverage of each signature of the signed committed documents, the baseline an incremental
/// update is held to: each signature covering, after it, what it covered before (<see cref="SignedDocuments"/>).</summary>
[Collection(PythonRefereeCollection.Name)]
public class PyHankoRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PyHankoReferee _pyHanko = new(referee);

    public static TheoryData<string> SignedFiles => SignedDocuments.Files();

    [Theory]
    [MemberData(nameof(SignedFiles))]
    public async Task Each_signature_covers_what_the_original_signed(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var signatures = await _pyHanko.CoverageAsync(file);

        signatures.Select(signature => (signature.Field, string.Join(' ', signature.ByteRange), signature.Coverage)).Should().Equal(
            SignedDocuments.Expected[file].Select(signature => (signature.Field, string.Join(' ', signature.ByteRange), signature.Coverage)));
    }

    [Theory]
    [MemberData(nameof(SignedFiles))]
    public async Task Signatures_cover_their_revision_after_an_update(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = IncrementalOutput.Write(output, file);
        var signatures = await _pyHanko.CoverageAsync(written);

        // Each signature covers its revision whole, the update's revision following it; none covers the file any more.
        signatures.Select(signature => (signature.Field, string.Join(' ', signature.ByteRange), signature.Coverage)).Should().Equal(
            SignedDocuments.Expected[file].Select(signature => (signature.Field, string.Join(' ', signature.ByteRange), PyHankoCoverage.EntireRevision)));
    }

    [Fact]
    public async Task Usage_rights_are_no_embedded_signature()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        (await _pyHanko.CoverageAsync(SignedDocuments.UsageRights)).Should().BeEmpty();
    }

    [Fact]
    public async Task An_unsigned_placeholder_is_no_signature_pyhanko_can_read()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // Its /Contents are zeros, no CMS structure: pyHanko refuses it, where pdfsig reports it unverified.
        var reading = () => _pyHanko.CoverageAsync(SignedDocuments.Placeholder);

        (await reading.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*asn1crypto*");
    }
}
