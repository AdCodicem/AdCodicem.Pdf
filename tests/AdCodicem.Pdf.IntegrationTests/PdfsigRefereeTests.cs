using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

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

    [Theory]
    [MemberData(nameof(SignedFiles))]
    public async Task Signatures_valid_before_marks_are_written_after_them_are_valid_after(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var signatures = await _pdfsig.VerifyAsync(MarkedOutput.Write(output, file, "pdfsig-marked", out _));

        signatures.Select(Describe).Should().Equal(SignedDocuments.Expected[file].Select(signature =>
            $"{signature.Field}: {signature.Validation} {string.Join(", ", signature.SignedRanges)} False"));
    }

    public static TheoryData<string> UpdatableFiles => SignedDocuments.Updatable();

    [Theory]
    [MemberData(nameof(UpdatableFiles))]
    public async Task Each_signature_keeps_through_an_update_the_verdict_and_ranges_it_had(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Each_signature_keeps_through_an_update_the_verdict_and_ranges_it_had)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var before = await VerifyOrNullAsync(file);
        // A remote document whose signatures the referee cannot read, or does not see — pyHanko ignores /adbe.pkcs7.sha1 and
        // /adbe.x509.rsa_sha1, pdfsig a field that is its own parent —, is one it cannot judge; a committed one it reads, as
        // its pinned answers say.
        Assert.SkipWhen(before is null or [] && entry.Origin == "remote", $"pdfsig cannot read the signatures of {file}");
        before.Should().NotBeNull($"pdfsig reads the signatures of {file}");

        var written = IncrementalOutput.Write(output, file, "pdfsig-update", out _);
        var after = await _pdfsig.VerifyAsync(written);

        // Every verdict and every range as before; none covers the whole file once a revision follows it.
        before.Should().NotBeEmpty($"{file} is signed");
        after.Select(Describe).Should().Equal(
            before!.Select(signature => Describe(signature with { CoversWholeDocument = signature.CoversWholeDocument == true ? false : signature.CoversWholeDocument })),
            $"each signature of {file} keeps its verdict and ranges through the update");
    }

    public static TheoryData<string> CommittedSignedFiles => SignedDocuments.Committed();

    [Theory]
    [MemberData(nameof(CommittedSignedFiles))]
    public async Task Signed_ranges_are_the_ones_pdfsig_reads(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var signatures = await _pdfsig.VerifyAsync(file);
        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

        // pdfsig reads the fields' signatures, not /Perms's usage rights; each range as its first byte and the byte past it.
        var ours = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken).Where(signature => signature.Kind != PdfSignatureKind.UsageRights).ToList();
        ours.Select(signature => signature.FieldName).Should().Equal(signatures.Select(signature => signature.Field));
        ours.Select(Ranges).Should().Equal(signatures.Select(signature => string.Join(", ", signature.SignedRanges)), $"the ranges of {file} are pdfsig's");

        // pdfsig's "the whole document is signed" — the ranges reach the file's end — is a whole-file coverage of ours, and
        // no other coverage is.
        signatures.Zip(ours).Where(pair => pair.First.CoversWholeDocument is not null)
            .Should().OnlyContain(pair => pair.First.CoversWholeDocument == (pair.Second.Coverage == PdfSignatureCoverage.WholeFile), $"{file}'s whole-document verdicts are pdfsig's");
    }

    /// <summary>A signature's byte range as pdfsig prints it: each pair as its first byte and the byte past its last.</summary>
    private static string Ranges(PdfSignatureInfo signature)
    {
        var pairs = new List<(long Start, long End)>();

        for (var i = 0; i + 1 < signature.ByteRange.Count; i += 2)
        {
            pairs.Add((signature.ByteRange[i], signature.ByteRange[i] + signature.ByteRange[i + 1]));
        }

        return string.Join(", ", pairs);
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

    /// <summary>pdfsig's report on the signatures of <paramref name="file"/>, or null where it cannot read them.</summary>
    private async Task<IReadOnlyList<PdfsigSignature>?> VerifyOrNullAsync(string file)
    {
        try
        {
            return await _pdfsig.VerifyAsync(file);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string Describe(PdfsigSignature signature) =>
        $"{signature.Field}: {signature.Validation} {string.Join(", ", signature.SignedRanges)} {signature.CoversWholeDocument}";
}
