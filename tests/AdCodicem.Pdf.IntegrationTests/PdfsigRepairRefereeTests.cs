using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts each signature of the signed damaged committed documents to poppler's <c>pdfsig</c>, running in a container, after a
/// conservative repair (M05, slice 6): every signature valid before is valid after, over the same signed ranges.
/// </summary>
/// <remarks>
/// <c>pdfsig</c> checks each signature's digest against the bytes its ranges cover, without trusting anyone
/// (<see cref="PdfsigReferee"/>), and reads the damaged file itself: the baseline is its verdict there. A conservative
/// repair copies those bytes unchanged and appends its remedies after them (ADR 62); a signature that reached the end of
/// the file no longer does.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class PdfsigRepairRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private readonly PdfsigReferee _pdfsig = new(referee);

    public static TheoryData<string> SignedDamagedDocuments => RepairedDocuments.Signed();

    [Theory]
    [MemberData(nameof(SignedDamagedDocuments))]
    public async Task Each_signature_keeps_through_a_conservative_repair_the_verdict_and_ranges_it_had(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var before = await _pdfsig.VerifyAsync(file);
        var (written, _) = RepairedDocuments.Repair(output, file, PdfRepairMode.Conservative, "pdfsig");
        var after = await _pdfsig.VerifyAsync(written);

        before.Should().NotBeEmpty($"{file} is signed");
        before.Should().OnlyContain(signature => signature.IsValid, $"pdfsig calls every signature of {file} valid before the repair");
        after.Select(Describe).Should().Equal(
            before.Select(signature => Describe(signature with { CoversWholeDocument = signature.CoversWholeDocument == true ? false : signature.CoversWholeDocument })),
            $"each signature of {file} keeps its verdict and ranges through a conservative repair");
    }

    private static string Describe(PdfsigSignature signature) =>
        $"{signature.Field}: {signature.Validation} {string.Join(", ", signature.SignedRanges)} {signature.CoversWholeDocument}";
}
