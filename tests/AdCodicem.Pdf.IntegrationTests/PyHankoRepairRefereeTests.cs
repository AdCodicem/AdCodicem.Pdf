using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts each signature of the signed damaged committed documents to pyHanko, running in a container, after a conservative
/// repair (M05, slice 6): the same signatures over the same byte ranges, each covering the revision it covered before, the
/// repair's revision following it.
/// </summary>
/// <remarks>
/// <para>
/// The baseline is pyHanko's reading of the undamaged original the manifest derives the document from — the signed twin —,
/// since pyHanko cannot read every damaged file: a <c>startxref</c> that names an object rather than its table stops it. A
/// signature that covered the whole original covers its revision whole once a repair follows it.
/// </para>
/// <para>
/// Where the repair writes the index again, its section names the signed revision by <c>/Prev</c> and lists only what differs
/// from that revision's index: pyHanko places a signature in the newest revision whose section lists its dictionary, and a
/// row that restated where the signed revision put it moved the signature into the repair's revision, a block from the
/// file's start whose changes went unanalyzed, suspicious (#801).
/// </para>
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class PyHankoRepairRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>The level pyHanko's difference policy gives changes it cannot account for, or a revision it does not analyze.</summary>
    private const string Suspicious = "SUSPICIOUS";

    private readonly PyHankoReferee _pyHanko = new(referee);

    public static TheoryData<string> SignedDamagedDocuments => RepairedDocuments.Signed();

    [Theory]
    [MemberData(nameof(SignedDamagedDocuments))]
    public async Task Each_signature_keeps_its_byte_range_through_a_conservative_repair(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var before = await _pyHanko.CoverageAsync(Baseline(file));
        var (written, _) = RepairedDocuments.Repair(output, file, PdfRepairMode.Conservative, "pyhanko-ranges");
        var after = await _pyHanko.CoverageAsync(written);

        before.Should().NotBeEmpty($"{file} is signed");
        after.Select(signature => (signature.Field, string.Join(' ', signature.ByteRange))).Should().Equal(
            before.Select(signature => (signature.Field, string.Join(' ', signature.ByteRange))),
            $"each signature of {file} signs, after a conservative repair, the bytes it signed before");
    }

    [Theory]
    [MemberData(nameof(SignedDamagedDocuments))]
    public async Task Each_signature_covers_after_a_conservative_repair_the_revision_it_covered_before(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var before = await _pyHanko.CoverageAsync(Baseline(file));
        var (written, _) = RepairedDocuments.Repair(output, file, PdfRepairMode.Conservative, "pyhanko-coverage");
        var after = await _pyHanko.CoverageAsync(written);

        before.Should().NotBeEmpty($"{file} is signed");
        after.Select(signature => (signature.Field, signature.Coverage)).Should().Equal(
            before.Select(signature => (signature.Field, signature.Coverage == PyHankoCoverage.EntireFile ? PyHankoCoverage.EntireRevision : signature.Coverage)),
            $"each signature of {file} covers after a conservative repair the revision it covered before");
    }

    [Theory]
    [MemberData(nameof(SignedDamagedDocuments))]
    public async Task A_conservative_repair_after_a_signature_is_no_suspicious_change_to_pyhanko(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var before = await _pyHanko.ModificationsAsync(Baseline(file));
        var (written, _) = RepairedDocuments.Repair(output, file, PdfRepairMode.Conservative, "pyhanko-modifications");
        var after = await _pyHanko.ModificationsAsync(written);

        before.Should().NotBeNull($"pyHanko reads the signatures of {file}'s baseline");
        after.Should().NotBeNull($"pyHanko reads the signatures of {file} after a conservative repair");
        after!.Select(signature => (signature.Field, Suspicious: signature.Level == Suspicious)).Should().Equal(
            before!.Select(signature => (signature.Field, Suspicious: signature.Level == Suspicious)),
            $"pyHanko's difference analysis finds a signature of {file} followed by suspicious changes after a conservative repair only where it did before");
    }

    /// <summary>The document pyHanko's reading is held to: the undamaged original, where the manifest derives one.</summary>
    private static string Baseline(string file) => Corpus.Get(file).DerivedFrom?.File ?? file;
}
