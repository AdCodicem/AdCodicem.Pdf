using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The corpus's revision histories against the count pyHanko recorded in the manifest (M04 slice 2): each document has
/// the revisions an independent tool sees, the library's count where the manifest records why the two differ — a
/// linearized file's first-page section, which pyHanko counts as a revision of its own.
/// </summary>
public sealed class CorpusRevisionTests
{
    public static TheoryData<string> CountedDocuments
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.PathsWhere(document => document.Expect.ExpectedRevisions is not null))
            {
                data.Add(path);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(CountedDocuments))]
    public void Every_document_has_the_revisions_an_independent_tool_sees(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_document_has_the_revisions_an_independent_tool_sees)), $"{entry.Name}: {entry.Expect.Unsupported}");
        // Revisions need no key: an encrypted document is opened, not refused.
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false });

        var history = document.GetRevisions(cancellationToken: TestContext.Current.CancellationToken);

        history.Revisions.Should().HaveCount(
            entry.Expect.ExpectedRevisions!.Value,
            entry.Expect.RevisionsDisagreement is { } disagreement ? $"pyHanko counts {entry.Expect.Revisions}: {disagreement.Reason}" : "pyHanko counts as many");

        if (entry.Expect.RevisionsDisagreement is not null)
        {
            // Each disagreement is a linearized pair: one revision of ours holds pyHanko's two.
            history.Revisions.Sum(revision => revision.Sections.Count).Should().Be(entry.Expect.Revisions!.Value);
            history.Revisions.Should().OnlyContain(
                revision => revision.Sections.Count == 1 || (revision.Sections.Count == 2 && revision.Sections[1].Offset > revision.Sections[0].Offset),
                "only a linearized pair, its main section written past its first-page section, makes a revision of two sections");
        }
    }
}
