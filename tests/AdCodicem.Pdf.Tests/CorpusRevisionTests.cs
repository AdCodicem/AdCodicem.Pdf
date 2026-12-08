using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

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

    [Theory]
    [InlineData("vendor/uk-ogl/pdfmaker25-home-office-eia.pdf", "metadata")]
    [InlineData("vendor/us-federal/illustrator-irs-pub1-english.pdf", "content")]
    [InlineData("documents/invoice/word-invoice-fr.pdf", "nothing")]
    public void Consecutive_revisions_differ_by_what_an_independent_tool_sees(string file, string difference)
    {
        // PDFMaker's updates change the metadata alone; Illustrator's last update removes text, a page's content stream
        // redefined; Word's empty update changes nothing.
        var entry = Corpus.Get(file);
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusReadingTests.OptionsFor(entry));
        var history = document.GetRevisions(cancellationToken: TestContext.Current.CancellationToken);

        for (var index = 1; index < history.Revisions.Count; index++)
        {
            var diff = history.Compare(history.Revisions[index - 1], history.Revisions[index], cancellationToken: TestContext.Current.CancellationToken);
            using var newer = history.Revisions[index].Open();
            var differing = diff.Added.Concat(diff.Changed).Select(id => id.Number).ToHashSet();
            var metadata = new HashSet<int>();

            if (newer.Trailer.GetRaw(PdfName.Info) is PdfReference info)
            {
                metadata.Add(info.Id.Number);
            }

            if (newer.Catalog?.GetRaw(PdfName.Get("Metadata")) is PdfReference packet)
            {
                metadata.Add(packet.Id.Number);
            }

            diff.Freed.Should().BeEmpty();

            switch (difference)
            {
                case "metadata":
                    differing.Should().NotBeEmpty().And.BeSubsetOf(metadata, $"revision {index} of {file} changes its metadata alone");
                    break;
                case "content" when index == history.Revisions.Count - 1:
                    var contents = new HashSet<int>();

                    foreach (var number in differing)
                    {
                        if (newer.GetObject(number) is PdfDictionary { } page && page.IsOfType(PdfName.Get("Page")) && page.GetRaw(PdfName.Get("Contents")) is PdfReference content)
                        {
                            contents.Add(content.Id.Number);
                        }
                    }

                    contents.Should().NotBeEmpty($"revision {index} of {file} redefines a page");
                    differing.Should().Contain(contents, "the page's content stream is the one that lost its text");
                    break;
                case "nothing":
                    diff.IsEmpty.Should().BeTrue($"revision {index} of {file} is an empty update");
                    break;
            }
        }
    }
}
