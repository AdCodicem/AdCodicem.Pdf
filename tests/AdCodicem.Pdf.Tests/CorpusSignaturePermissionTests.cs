using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Every signed corpus document (M04), against the DocMDP permission and the FieldMDP lock pyHanko reads for each
/// signature in the manifest (<c>expect.signatures</c>, written by <c>build_corpus.py</c>, never by our reader). Remote
/// documents join on the nightly job.
/// </summary>
public sealed class CorpusSignaturePermissionTests
{
    public static TheoryData<string> SignedDocuments => [.. Corpus.PathsWhere(document => document.Expect.Signatures is { Length: > 0 })];

    [Theory]
    [MemberData(nameof(SignedDocuments))]
    public void Each_signature_declares_the_permissions_pyhanko_reads(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Each_signature_declares_the_permissions_pyhanko_reads)),
            $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

        var ours = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken).ToList();

        // pyHanko reads no permission of a usage-rights signature, which it does not enumerate: the rights it grants are
        // only required to be there.
        foreach (var rights in ours.Where(candidate => candidate.Kind == PdfSignatureKind.UsageRights).ToList())
        {
            rights.Permissions.UsageRights.Should().NotBeNull($"{entry.Name}: usage rights declare what they grant");
            ours.Remove(rights);
        }

        foreach (var signature in entry.Expect.Signatures!.Where(signature => signature.Kind != "usage-rights"))
        {
            var match = ours.FirstOrDefault(candidate => document.IsEncrypted || candidate.FieldName == signature.Field);
            match.Should().NotBeNull($"{entry.Name} lists {signature.Field}");
            ours.Remove(match!);
            var because = $"{entry.Name}: {signature.Field}";
            var permissions = match!.Permissions;

            // pyHanko's DocMDP permission is the certification's, else the one a lock grants (PDF 2.0, /P).
            (permissions.DocMdp ?? permissions.FieldLock?.Permission).Should().Be(signature.DocMdp, because);

            if (signature.FieldMdp is { Action: "INCLUDE" } && document.IsEncrypted)
            {
                // An encrypted document's names are ciphertext until M16 (#724): the fields its inclusion names are unknown.
                permissions.FieldLock!.Action.Should().Be(PdfFieldLockAction.All, because);
            }
            else if (signature.FieldMdp is { } expected)
            {
                permissions.FieldLock.Should().NotBeNull(because);
                permissions.FieldLock!.Action.ToString().Should().BeEquivalentTo(expected.Action, because);
                permissions.FieldLock.Fields.Should().Equal(expected.Fields ?? [], because);
            }
            else
            {
                permissions.FieldLock.Should().BeNull(because);
            }
        }
    }
}
