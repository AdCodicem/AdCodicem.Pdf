using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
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

    /// <summary>The committed 1000-page journal after an incremental update the test writes (M03): its history has two revisions.</summary>
    private const string UpdatedJournal = "documents/stress/reportlab-journal-1000-pages.pdf";

    public static TheoryData<string> LargeHistories =>
    [
        "remote/eu-dss/excel365-nowina-25-signatures-dss-vri.pdf",
        "remote/govinfo/us-code-2023-title42.pdf",
        UpdatedJournal,
    ];

    [Theory]
    [MemberData(nameof(LargeHistories))]
    public void Opening_a_revision_reads_only_its_own_index(string file)
    {
        // M04's laziness condition, on the 48 updates of EU DSS's sheet, the 9,302-page United States Code signed in an
        // update, and the committed journal after an update of ours: enumerating reads a window past each revision's last
        // section, and opening revision 0 reads nothing past its end and nothing but its header, its own index and its catalog.
        PdfFileSource inner;

        if (file == UpdatedJournal)
        {
            inner = PdfFileSource.FromMemory(Updated(Corpus.PathOf(file)));
        }
        else
        {
            Assert.SkipUnless(Corpus.Paths.Contains(file), $"{file} is a remote document this machine did not fetch");
            inner = PdfFileSource.FromFile(Corpus.PathOf(file));
        }

        using var source = new RecordingSource(inner);
        using var document = PdfDocument.Open(source, CorpusReadingTests.OptionsFor(Corpus.Get(file)), ownsSource: false);
        var opened = source.BytesRead;
        source.Reset();

        var history = document.GetRevisions(cancellationToken: TestContext.Current.CancellationToken);

        var enumerated = source.BytesRead;
        history.IsReliable.Should().BeTrue();
        history.Revisions.Should().HaveCountGreaterThan(1);
        enumerated.Should().BeLessThanOrEqualTo(
            history.Revisions.Count * EnumerationBytesPerRevision,
            $"enumerating the {history.Revisions.Count} revisions of {file} reads a window past each one's last section");

        var first = history.Revisions[0];
        source.Reset();

        using (var view = first.Open())
        {
            view.Catalog.Should().NotBeNull();
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{file}: {history.Revisions.Count} revisions; opening the document read {opened} bytes, enumerating its history {enumerated} bytes, opening revision 0 {source.BytesRead} bytes up to {source.FurthestRead} of its {first.End} bytes.");
        source.FurthestRead.Should().BeLessThanOrEqualTo(first.End!.Value, $"opening revision 0 of {file} reads no byte past its end");

        // Besides the header's window and its own index — its sections, from the first to its end, the tail included —, the
        // view reads its catalog, one window of the reader's: nothing of the pages, nor of any later revision.
        var index = (Start: first.Sections.Min(section => section.Offset), End: first.End.Value);
        BytesOutside(source.Reads, (0, HeaderWindow), index).Should().BeLessThanOrEqualTo(
            CatalogWindow, $"opening revision 0 of {file} reads its header, its index and its catalog alone");
    }

    /// <summary>The window the reader looks for the header in, the file's first 4,096 bytes.</summary>
    private const long HeaderWindow = 4_096;

    /// <summary>What reading the catalog may read: the window of 8 KB the reader reads an object through, twice over.</summary>
    private const long CatalogWindow = 16_384;

    /// <summary>Counts the bytes <paramref name="reads"/> read outside both ranges.</summary>
    private static long BytesOutside(IReadOnlyList<(long Start, long End)> reads, (long Start, long End) first, (long Start, long End) second)
    {
        var outside = 0L;

        foreach (var (start, end) in reads)
        {
            var inFirst = Math.Max(0, Math.Min(end, first.End) - Math.Max(start, first.Start));
            var inSecond = Math.Max(0, Math.Min(end, second.End) - Math.Max(start, second.Start));
            var inBoth = Math.Max(0, Math.Min(Math.Min(end, first.End), second.End) - Math.Max(Math.Max(start, first.Start), second.Start));
            outside += end - start - inFirst - inSecond + inBoth;
        }

        return outside;
    }

    /// <summary>
    /// What enumerating may read for a revision: the window past its last section where its <c>%%EOF</c> lies, 1,031 bytes,
    /// read through the reader's windows of a few kilobytes.
    /// </summary>
    private const long EnumerationBytesPerRevision = 16_384;

    private static byte[] Updated(string path)
    {
        using var document = PdfDocument.Open(path);
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), new PdfString("Updated"u8.ToArray()));
        document.SetInfo(info);
        using var output = new MemoryStream();
        document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        return output.ToArray();
    }
}
