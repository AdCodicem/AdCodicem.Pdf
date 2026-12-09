namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Pins pyHanko's coverage of each signature of the signed committed documents, the baseline an incremental
/// update is held to: each signature covering, after it, what it covered before (<see cref="SignedDocuments"/>).</summary>
[Collection(PythonRefereeCollection.Name)]
public class PyHankoRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PyHankoReferee _pyHanko = new(referee);

    public static TheoryData<string> SignedFiles => SignedDocuments.Files();

    /// <summary>Every committed document whose manifest entry records signatures pyHanko lists, encrypted ones included.</summary>
    public static TheoryData<string> RecordedFiles
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.PathsWhere(document => document.Origin != "remote" &&
                         document.Expect.Signatures is { } signatures && signatures.Any(signature => signature.Referee == "pyhanko")))
            {
                data.Add(path);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(RecordedFiles))]
    public async Task Each_signature_closes_the_revision_and_has_the_coverage_pyhanko_gives_it_now(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);

        // The manifest's revision and coverage, which CorpusSignatureTests holds the library to, are pyHanko's as it answers
        // in this run: its signed_revision and evaluate_signature_coverage(), each null where it cannot tell.
        var live = await _pyHanko.SignaturesAsync(Corpus.PathOf(file), entry.Expect.Password);
        var recorded = entry.Expect.Signatures!.Where(signature => signature.Referee == "pyhanko");

        live.OrderBy(signature => signature.Revision ?? int.MaxValue).Should().Equal(
            recorded.Select(signature => (signature.Field!, signature.Revision, signature.Coverage)),
            $"pyHanko lists the signatures of {file} as the manifest records them");
    }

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

    public static TheoryData<string> UpdatableFiles => SignedDocuments.Updatable();

    [Theory]
    [MemberData(nameof(UpdatableFiles))]
    public async Task Each_signature_covers_after_an_update_what_it_covered_before(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Each_signature_covers_after_an_update_what_it_covered_before)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var before = await CoverageOrNullAsync(file);
        // A remote document whose signatures the referee cannot read, or does not see — pyHanko ignores /adbe.pkcs7.sha1 and
        // /adbe.x509.rsa_sha1, pdfsig a field that is its own parent —, is one it cannot judge; a committed one it reads, as
        // its pinned answers say.
        Assert.SkipWhen(before is null or [] && entry.Origin == "remote", $"pyHanko cannot evaluate the signatures of {file}");
        before.Should().NotBeNull($"pyHanko reads the signatures of {file}");

        var written = IncrementalOutput.Write(output, file, "pyhanko-update", out _);
        var after = await _pyHanko.CoverageAsync(written);

        // The same signatures over the same ranges; one that covered the file covers its revision once the update follows it.
        before.Should().NotBeEmpty($"{file} is signed");
        after.Select(signature => (signature.Field, string.Join(' ', signature.ByteRange), signature.Coverage)).Should().Equal(
            before!.Select(signature => (signature.Field, string.Join(' ', signature.ByteRange), signature.Coverage == PyHankoCoverage.EntireFile ? PyHankoCoverage.EntireRevision : signature.Coverage)),
            $"each signature of {file} covers after the update what it covered before");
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

    /// <summary>pyHanko's coverage of the signatures of <paramref name="file"/>, or null where it cannot evaluate them.</summary>
    private async Task<IReadOnlyList<PyHankoSignature>?> CoverageOrNullAsync(string file)
    {
        try
        {
            return await _pyHanko.CoverageAsync(file);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
