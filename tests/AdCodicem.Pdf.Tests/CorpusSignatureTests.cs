using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Every signed corpus document (M04), against what pyHanko says of each signature in the manifest
/// (<c>expect.signatures</c>, written by <c>build_corpus.py</c>, never by our reader): each signature listed, with its
/// field, its kind, its byte range, the revision it closes and its coverage — usage rights, which pyHanko does not read,
/// against the file's own <c>%%EOF</c> positions. Remote documents join on the nightly job.
/// </summary>
public sealed class CorpusSignatureTests
{
    public static TheoryData<string> SignedDocuments => [.. Corpus.PathsWhere(document => document.Expect.Signatures is { Length: > 0 })];

    [Theory]
    [MemberData(nameof(SignedDocuments))]
    public void Each_signature_covers_the_revision_pyhanko_says_it_covers(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Each_signature_covers_the_revision_pyhanko_says_it_covers)),
            $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false });
        var expected = entry.Expect.Signatures!;

        var ours = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken).ToList();

        ours.Should().HaveCount(expected.Length, $"{entry.Name} holds the signatures pyHanko lists");

        foreach (var signature in expected)
        {
            // Matched by kind and field; an encrypted document's field names are ciphertext, withheld, so its signatures
            // are matched by kind, in order.
            var match = ours.FirstOrDefault(candidate => candidate.Kind == Kind(signature.Kind)
                && (document.IsEncrypted || candidate.FieldName == signature.Field));
            match.Should().NotBeNull($"{entry.Name} lists {signature.Kind} {signature.Field}");
            ours.Remove(match!);
            var because = $"{entry.Name}: {signature.Field ?? signature.PermsKey}";

            if (signature.ByteRange is { } range)
            {
                match!.ByteRange.Should().Equal(range, because);
            }

            // A signature with no range of integers — a placeholder, a range pyHanko cannot read — closes no revision of ours
            // to compare.
            if (signature.Disagreement is { ClosesNone: true })
            {
                // pyHanko names a coverage the library holds closes no revision: a placeholder, a malformed range, a part.
                match!.Coverage.Should().BeOneOf([PdfSignatureCoverage.Placeholder, PdfSignatureCoverage.Malformed, PdfSignatureCoverage.Partial], because);
                match.Revision.Should().BeNull(because);
            }
            else if (signature.Coverage is { } coverage)
            {
                match!.Coverage.Should().Be(Coverage(coverage), because);
                match.Revision.Should().Be(signature.ExpectedRevision, because);
            }
            else if (signature.ByteRange is null)
            {
                // Legacy usage rights may write no range at all, which the milestone calls not applicable.
                PdfSignatureCoverage[] allowed = signature.PermsKey == "UR"
                    ? [PdfSignatureCoverage.NotApplicable, PdfSignatureCoverage.Placeholder, PdfSignatureCoverage.Malformed]
                    : [PdfSignatureCoverage.Placeholder, PdfSignatureCoverage.Malformed];
                match!.Coverage.Should().BeOneOf(allowed, because);
            }

            // A range of integers pyHanko evaluates nothing of — a CMS it cannot parse — leaves no coverage to compare: the
            // range itself is held above.
        }
    }

    private static PdfSignatureKind Kind(string kind) => kind switch
    {
        "approval" => PdfSignatureKind.Approval,
        "certification" => PdfSignatureKind.Certification,
        "document-timestamp" => PdfSignatureKind.DocumentTimestamp,
        "usage-rights" => PdfSignatureKind.UsageRights,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "a kind the manifest's schema does not define"),
    };

    private static PdfSignatureCoverage Coverage(string coverage) => coverage switch
    {
        "ENTIRE_FILE" => PdfSignatureCoverage.WholeFile,
        "ENTIRE_REVISION" => PdfSignatureCoverage.WholeRevision,
        "CONTIGUOUS_BLOCK_FROM_START" => PdfSignatureCoverage.Partial,
        "UNCLEAR" => PdfSignatureCoverage.Malformed,
        _ => throw new ArgumentOutOfRangeException(nameof(coverage), coverage, "a coverage pyHanko does not give"),
    };
}
