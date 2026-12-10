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
/// Where the repair writes the index again, pyHanko no longer finds the signed revision followed by the repair's, and calls
/// the signature a block from the file's start (#801), whether or not the appended section names the signed one by
/// <c>/Prev</c>: the damaged update between them belongs to no revision it reads. Those documents are named,
/// with pyHanko's present answer pinned, so that the fix shows as a test to update.
/// </para>
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class PyHankoRepairRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>The documents whose signed revision pyHanko no longer tells apart after the repair, and why.</summary>
    private static readonly Dictionary<string, string> SingleRevisionHistory = new(StringComparer.Ordinal)
    {
        ["documents/damaged/pyhanko-contract-signed-update-startxref-wrong.pdf"] =
            "#801: the repair writes the index again, and pyHanko no longer finds the signed revision followed by the repair's",
        ["documents/damaged/pyhanko-contract-signed-update-size-wrong.pdf"] =
            "#801: the repair writes the index again, and pyHanko no longer finds the signed revision followed by the repair's",
    };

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

        if (SingleRevisionHistory.TryGetValue(file, out var reason))
        {
            after.Select(signature => signature.Coverage).Should().OnlyContain(coverage => coverage == PyHankoCoverage.ContiguousBlockFromStart, reason);
            return;
        }

        before.Should().NotBeEmpty($"{file} is signed");
        after.Select(signature => (signature.Field, signature.Coverage)).Should().Equal(
            before.Select(signature => (signature.Field, signature.Coverage == PyHankoCoverage.EntireFile ? PyHankoCoverage.EntireRevision : signature.Coverage)),
            $"each signature of {file} covers after a conservative repair the revision it covered before");
    }

    /// <summary>The document pyHanko's reading is held to: the undamaged original, where the manifest derives one.</summary>
    private static string Baseline(string file) => Corpus.Get(file).DerivedFrom?.File ?? file;
}
