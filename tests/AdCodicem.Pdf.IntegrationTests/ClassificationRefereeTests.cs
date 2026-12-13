using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds the classification of the changes after each signature against pyHanko's difference analysis under its default
/// policy, run in a container, on every signed committed document it can read (M04 slice 7).
/// </summary>
/// <remarks>
/// pyHanko's level is the one <c>build_corpus.py</c> recorded in the manifest, which this test checks first; where a
/// disagreement there names a limit of the referee, the library's level is the one it records, and the reason stands beside
/// it. An encrypted document is left to <c>CorpusSignatureTests</c>: its classification waits for decryption.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class ClassificationRefereeTests(PythonRefereeContainer referee)
{
    private readonly PyHankoReferee _pyHanko = new(referee);

    public static TheoryData<string> SignedFiles
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.PathsWhere(document => document.Origin != "remote" && !document.Expect.Encrypted &&
                         document.Expect.Signatures is { Length: > 0 } signatures && signatures.Any(signature => signature.Referee == "pyhanko")))
            {
                data.Add(path);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(SignedFiles))]
    public async Task Changes_after_each_signature_are_classified_as_pyhanko_judges_them(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var levels = await _pyHanko.ModificationsAsync(Corpus.PathOf(file));
        var expected = Corpus.Get(file).Expect.Signatures!;

        // A file whose CMS pyHanko cannot parse — node-signpdf's placeholder of zeros — it gives no level, as the manifest says.
        Assert.SkipWhen(levels is null && expected.All(signature => signature.ModificationLevel is null), $"pyHanko cannot read the signatures of {file}");
        levels.Should().NotBeNull($"pyHanko reads {file}");

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file), cancellationToken: token);
        var last = document.GetRevisions(cancellationToken: token).Revisions.Count - 1;
        var signatures = document.GetSignatures(cancellationToken: token);

        foreach (var (field, level) in levels!)
        {
            var recorded = expected.Single(signature => signature.Field == field);
            recorded.ModificationLevel.Should().Be(level, $"{file}: the manifest records pyHanko's level after {field}");

            if (recorded.ExpectedModificationLevel is not { } ours)
            {
                continue;
            }

            var signature = signatures.Single(candidate => candidate.FieldName == field);
            var changes = document.ClassifyChanges(signature, cancellationToken: token);

            ModificationLevels.Agree(changes, signature.Revision == last, ours).Should().BeTrue(
                $"{file}: after {field} pyHanko gives {level}, the library {ModificationLevels.Of(changes, signature.Revision == last)}: {ModificationLevels.Describe(changes)}");
        }
    }
}
