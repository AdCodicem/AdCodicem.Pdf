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
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

        var history = document.GetRevisions(cancellationToken: TestContext.Current.CancellationToken);

        history.Revisions.Should().HaveCount(
            entry.Expect.ExpectedRevisions!.Value,
            entry.Expect.RevisionsDisagreement is { } disagreement ? $"pyHanko counts {entry.Expect.Revisions}: {disagreement.Reason}" : "pyHanko counts as many");
        document.Diagnostics.Should().NotContain(
            report => report.Code == Diagnostics.PdfDiagnosticCode.RevisionUnattributedBytes,
            "every byte between two of its revisions is one a section of its history indexes, white space or a comment (#760)");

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
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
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

    [Fact]
    public void A_section_the_chain_leaves_out_is_reported_as_trailing_bytes()
    {
        // The PDF Association's hand-made file appends a second table after the first's trailer, which no startxref reaches:
        // one revision, the table past its end counted as trailing bytes and reported once (M04's acceptance).
        const string File = "vendor/pdf-association/handwritten-dual-startxref.pdf";
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(File))).Open(Corpus.PathOf(File));

        var history = document.GetRevisions(cancellationToken: TestContext.Current.CancellationToken);

        history.Revisions.Should().ContainSingle();
        history.TrailingBytes.Should().BeGreaterThan(0);
        document.Diagnostics.Where(entry => entry.Code.Value == "revision.trailing-bytes").Should().ContainSingle();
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
        // M04's laziness condition, on EU DSS's sheet of 50 revisions, the 9,302-page United States Code signed in an
        // update, and the committed journal after an update of ours: enumerating reads a window past each revision's last
        // section, and opening revision 0 reads nothing past its end and nothing but its header, its tail, its own index and its
        // catalog.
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
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(source, ownsSource: false);
        var opened = source.BytesRead;
        source.Reset();

        var history = document.GetRevisions(cancellationToken: TestContext.Current.CancellationToken);

        var enumerated = source.BytesRead;
        history.IsReliable.Should().BeTrue();
        history.Revisions.Should().HaveCountGreaterThan(1);

        // Enumerating reads each revision's last section again for its trailer, in a window of 4 KB from the trailer keyword, and
        // the window past the trailer where its %%EOF lies: nothing farther than a window past a revision's end, about 5 KB a
        // revision on EU DSS's sheet.
        var sections = new List<(long Start, long End)>();

        foreach (var revision in history.Revisions)
        {
            var start = SectionsStart(revision);
            sections.Add((start, (revision.End ?? start) + TrailerWindow));
        }

        BytesOutside(source.Reads, sections).Should().Be(0, $"enumerating the revisions of {file} reads their sections and what follows each alone");
        enumerated.Should().BeLessThanOrEqualTo(
            history.Revisions.Count * EnumerationBytesPerRevision,
            $"enumerating the {history.Revisions.Count} revisions of {file} reads a few kilobytes for each");

        var first = history.Revisions[0];
        source.Reset();

        using (var view = first.Open())
        {
            view.Catalog.Should().NotBeNull();
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{file}: {history.Revisions.Count} revisions; opening the document read {opened} bytes, enumerating its history {enumerated} bytes, opening revision 0 {source.BytesRead} bytes up to {source.FurthestRead} of its {first.End} bytes.");

        // The view's source is cut at the revision's end; what this holds is that nothing reads around the cut.
        var end = first.End!.Value;
        source.FurthestRead.Should().BeLessThanOrEqualTo(end, $"opening revision 0 of {file} reads no byte past its end");

        // Besides the header's window, the tail's window and its own index — its sections, the first written to its end —,
        // the view reads its catalog, one object window of the reader's, which starts a byte before the object's offset: nothing
        // of the pages, nor of any later revision.
        List<(long Start, long End)> index = [(0, IO.PdfFileReader.TailSearchLength), (end - IO.PdfFileReader.TailSearchLength, end), (SectionsStart(first), end)];
        BytesOutside(source.Reads, index).Should().BeLessThanOrEqualTo(
            IO.PdfFileReader.InitialObjectWindow + 1, $"opening revision 0 of {file} reads its header, its index and its catalog alone");
    }

    /// <summary>
    /// What enumerating may read for a revision: its last section's trailer again, in a window of 4 KB, and the 1,031 bytes
    /// past it where its <c>%%EOF</c> lies.
    /// </summary>
    private const long EnumerationBytesPerRevision = 8_192;

    /// <summary>The window enumerating reads a trailer through, from its keyword: 4 KB, which may reach past the revision's end.</summary>
    private const long TrailerWindow = 4_096;

    /// <summary>Gives where the first-written of a revision's sections starts: a hybrid stream may precede its table.</summary>
    private static long SectionsStart(PdfRevision revision) =>
        revision.Sections.Min(section => Math.Min(section.Offset, section.StreamOffset ?? section.Offset));

    /// <summary>Counts the bytes <paramref name="reads"/> read outside every range of <paramref name="allowed"/>.</summary>
    private static long BytesOutside(IReadOnlyList<(long Start, long End)> reads, List<(long Start, long End)> allowed)
    {
        allowed.Sort();
        var merged = new List<(long Start, long End)>();

        foreach (var range in allowed)
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        var outside = 0L;

        foreach (var (start, end) in reads)
        {
            var inside = 0L;

            foreach (var range in merged)
            {
                inside += Math.Max(0, Math.Min(end, range.End) - Math.Max(start, range.Start));
            }

            outside += end - start - inside;
        }

        return outside;
    }

    private static byte[] Updated(string path)
    {
        using var document = new PdfReader().Open(path);
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), new PdfString("Updated"u8.ToArray()));
        document.SetInfo(info);
        using var output = new MemoryStream();
        document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        return output.ToArray();
    }
}
