using System.Globalization;
using System.Security.Cryptography;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using static System.FormattableString;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a source whose reads give fewer bytes than asked (#52), or whose data ends before the length it gives (#331), makes
/// of what the reader reads.
/// </summary>
public class ShortReadTests
{
    /// <summary>How many reads an opening and a read of every object may make of a file of 64 KB at most.</summary>
    private const int ReadBudget = 100_000;

    public static TheoryData<string> CorpusDocuments => new(Corpus.Paths);

    [Theory]
    [MemberData(nameof(CorpusDocuments))]
    public void A_source_whose_reads_give_fewer_bytes_than_asked_reads_as_one_that_gives_them_all(string file)
    {
        // A read that gives part of what it was asked for is asked again for the rest: a source capped at 4,093 bytes a read,
        // and one that gives a third of each read, serve every document of the corpus as the whole file does, its objects,
        // its streams' data and its reports alike.
        var entry = Corpus.Get(file);
        var bytes = Corpus.Read(file);
        var options = CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false, DiagnosticCapacity = int.MaxValue };
        var whole = Everything(PdfFileSource.FromMemory(bytes), options);

        Everything(new CappedReadSource(bytes, 4093, servesRest: true), options).Should().Equal(whole, $"{entry.Name} reads as a whole file does");
        Everything(new ShortCountSource(bytes, (_, held) => Math.Max(1, held / 3), servesRest: true), options)
            .Should().Equal(whole, $"{entry.Name} reads as a whole file does");
    }

    [Theory]
    [MemberData(nameof(MemoShapes))]
    public void A_scan_memo_made_through_a_capped_source_holds_and_blames_what_one_made_from_whole_reads_does(string shape, bool bounded)
    {
        // The shapes in which a read the source gave short misled the memo (#367): the search for an attached form's first
        // endstream took a short window for no endstream to the end of the file, and held its places as taken between
        // objects; and the memo's bound was blamed for a header a short read kept it from answering, or the reverse. Read
        // again for the rest, a capped source serves each of them as the whole file does: the object near its row,
        // the memo's extent, the validator's findings and the reports, its bound at ten places or at the default.
        var (file, options, cap, asked) = MemoShape(shape, bounded);

        Memo(new CappedReadSource(file, cap, servesRest: true), options, asked)
            .Should().Equal(Memo(PdfFileSource.FromMemory(file), options, asked));
    }

    public static TheoryData<string, bool> MemoShapes => new()
    {
        { "an attached form whose length the scan awaits", false },
        { "a header in the block the memo's bound is reached in", true },
        { "a header in the block the memo's bound is reached in", false },
        { "a header past a stream the scan jumps past the block it is in", true },
        { "a header past a stream the scan jumps past the block it is in", false },
        { "a header a block after the one the memo's bound is reached in", true },
        { "a header a block after the one the memo's bound is reached in", false },
    };

    [Fact]
    public void A_source_whose_read_returns_a_count_outside_what_it_was_asked_for_is_refused_by_the_read_that_meets_it()
    {
        var file = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog >>").BuildClassic(rootNumber: 1);

        var negative = () => PdfDocument.Open(new MiscountingSource(file, -1), options: null, ownsSource: true);
        negative.Should().Throw<InvalidOperationException>().WithMessage("MiscountingSource.Read returned -1 for a read of * bytes at *");
        var over = () => PdfDocument.Open(new MiscountingSource(file, 1), options: null, ownsSource: true);
        over.Should().Throw<InvalidOperationException>().WithMessage("MiscountingSource.Read returned * for a read of * bytes at *");
    }

    [Theory]
    [MemberData(nameof(StoppedTables))]
    public void A_source_whose_data_ends_before_its_length_ends_every_search(string shape)
    {
        // The search for a classic table's trailer past the rows a guard left unread, given a window shorter than asked,
        // looked at the same window again forever (#331). Whatever read the data is cut on, and wherever it is cut, opening
        // the file and reading every object end, within a bound of reads, refused as no PDF at most: where the guard cuts the
        // trailer keyword, the search starts at the keyword's line, and the byte before it, which tells whether a token
        // starts there, may be cut after the keyword was read.
        var (linked, section) = StoppedSectionFiles.Stopped("/Prev {older} /XRefStm {older}");
        var keyword = linked.AsSpan((int)section).IndexOf("trailer"u8);
        var (file, options) = shape switch
        {
            "a table linking an older table twice, its rows past the guard" => (linked, StoppedSectionFiles.Guard("table rows")),
            "a table linking an older table twice, its index past the guard" => (linked, StoppedSectionFiles.Guard("table index")),
            "a table linking an older table twice, its trailer keyword cut by the guard" =>
                (linked, new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionLength = keyword + 3 } }),
            _ => (StoppedSectionFiles.CutBeforeItsRows("{self}", updated: true).File, new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionLength = 150 } }),
        };

        EndsEverySearch(file, options, [-50, -1, 0, 1, 2, 31, 32, 33, 40, 64, 100]);
    }

    [Theory]
    [MemberData(nameof(SmallCorpusDocuments))]
    public void A_corpus_document_whose_source_s_data_ends_before_its_length_ends_every_search(string file)
    {
        // Every search the reader makes over a document of the corpus of 64 KB at most, its rebuild's among them, ends with
        // the data cut on any read it makes, at the read, a byte either side, or about the edge of a classic table's search
        // (#331).
        var entry = Corpus.Get(file);
        EndsEverySearch(Corpus.Read(file), CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }, [-1, 0, 1, 32, 33]);
    }

    public static TheoryData<string> SmallCorpusDocuments =>
        new(Corpus.PathsWhere(document => new FileInfo(Corpus.PathOf(document.File)).Length <= 64 * 1024));

    public static TheoryData<string> StoppedTables => new(
        "a table linking an older table twice, its rows past the guard",
        "a table linking an older table twice, its index past the guard",
        "a table linking an older table twice, its trailer keyword cut by the guard",
        "a table cut before its rows, under an update, its rows past a section's bound of 150 bytes");

    /// <summary>
    /// The file of one of <see cref="MemoShapes"/>, the options it is read under — the memo's bound at ten places where
    /// <paramref name="bounded"/>, at the default otherwise —, the most bytes a read of the capped source gives, and
    /// the object whose row lies 3 bytes off its header.
    /// </summary>
    private static (byte[] File, PdfReaderOptions? Options, int Cap, int Asked) MemoShape(string shape, bool bounded)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        if (shape == "an attached form whose length the scan awaits")
        {
            // Object 99 is a decoy before stream 14, whose data — an attached form, its length in object 11 after it —
            // holds an object 99 of its own, its row 3 bytes before its header, and runs over 12 KB of text to a line that a comment
            // starts, the endstream keyword in it ending the data.
            file.Object(99, "(decoy)");
            rows[14] = file.Position;
            file.Raw("14 0 obj\n<< /Type /EmbeddedFile /Length 11 0 R >>\nstream\n");
            var dataStart = file.Position;
            file.Raw("%FDF-1.2\n11 0 obj 40 endobj\n");
            rows[99] = file.Position - 3;
            file.Raw("99 0 obj << /FDF << /F (a.pdf) /Fields [] >> >> endobj\n");

            for (var line = 0; line < 200; line++)
            {
                file.Raw(Invariant($"Line {line:D3} of the plain text the attached form carries along.\n"));
            }

            file.Raw("%");
            var dataEnd = file.Position;
            file.Raw("endstream endobj\n");
            rows[13] = file.Object(13, "(real)");
            rows[11] = file.Object(11, Invariant($"{dataEnd - dataStart}"));
            file.Table(100, rows, "/Size 100 /Root 1 0 R");
            return (file.Bytes, null, 4096, 99);
        }

        // Fourteen definitions of object 6 fill a memo bound to ten places, and object 7's row lies 3 bytes past it.
        for (var definition = 0; definition < 14; definition++)
        {
            rows[6] = file.Object(6, Invariant($"({definition})"));
        }

        var cap = 4096;

        if (shape == "a header in the block the memo's bound is reached in")
        {
            // Strings up to 3,990 bytes, then object 7, whose string runs past the first block of 4,096 bytes.
            for (var number = 20; file.Position < 3990; number++)
            {
                rows[number] = file.Object(number, "(" + new string('s', 40) + ")");
            }

            rows[7] = file.Object(7, "(" + new string('x', 300) + ")") + 3;
        }
        else if (shape == "a header past a stream the scan jumps past the block it is in")
        {
            // Stream 4's direct length is right, and its data runs past the first block; object 7 follows it.
            rows[4] = file.Object(4, "<< /Length 6000 >>\nstream\n" + new string('d', 6000) + "\nendstream");
            rows[7] = file.Object(7, "(seven)") + 3;
        }
        else
        {
            // A megabyte and more of comment lines, object 8's string of 1.2 MB, then object 7: a block of a megabyte.
            while (file.Position < 1_100_000)
            {
                file.Raw("% a comment line that pads the file out past the first block of a megabyte\n");
            }

            rows[8] = file.Object(8, "(" + new string('y', 1_200_000) + ")");
            rows[7] = file.Object(7, "(seven)") + 3;
            cap = 1 << 20;
        }

        file.Table(21 + rows.Count, rows, Invariant($"/Size {21 + rows.Count} /Root 1 0 R"));
        return (file.Bytes, bounded ? new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 10 } } : null, cap, 7);
    }

    /// <summary>
    /// What a document read through <paramref name="source"/> says of object <paramref name="asked"/>: the object it serves,
    /// the extent of its scan memo, the validator's findings and the reports.
    /// </summary>
    private static List<string> Memo(PdfFileSource source, PdfReaderOptions? options, int asked)
    {
        using var document = PdfDocument.Open(source, options, ownsSource: true);
        var said = new List<string> { Invariant($"{asked}: {document.GetObject(new PdfObjectId(asked))}") };
        var memo = document.Reader.GetScanMemo();
        said.Add(Invariant($"memo whole: {memo.IsWhole}, until {memo.WholeUntil}"));
        said.AddRange(new PdfValidator().Validate(document).Findings.Select(finding => Invariant($"{finding.RuleId} {finding.Severity} {finding.Location.Object}: {finding.Message}")));
        said.AddRange(document.Diagnostics.Select(diagnostic => diagnostic.ToString()));
        return said;
    }

    /// <summary>
    /// Asserts that a document of <paramref name="file"/> opens and has every object read, within a bound of reads and
    /// refused as no PDF at most, through a source whose data is cut, on each read a whole reading makes, to where that
    /// read starts shifted by each of <paramref name="past"/>.
    /// </summary>
    private static void EndsEverySearch(byte[] file, PdfReaderOptions options, int[] past)
    {
        var reads = new List<long>();

        using (var recorded = PdfDocument.Open(new EndingSource(file, reads), options, ownsSource: true))
        {
            Everything(recorded);
        }

        foreach (var at in reads.Distinct().ToList())
        {
            foreach (var cut in past.Select(offset => (int)Math.Clamp(at + offset, 0, file.Length - 1)).Distinct())
            {
                var source = new EndingSource(file, reads: null) { CutWhenReadAt = at, CutTo = cut };
                var open = () =>
                {
                    try
                    {
                        using var document = PdfDocument.Open(source, options, ownsSource: true);
                        Everything(document);
                    }
                    catch (PdfFormatException)
                    {
                        // Data cut before any object holds nothing to open, which the opening says.
                    }
                };

                open.Should().NotThrow($"the data cut to {cut} bytes on the read at {at} ends every search");
            }
        }
    }

    /// <summary>
    /// Everything a document read through <paramref name="source"/> serves: each object's text, each stream's data, and
    /// the reports the reading earned.
    /// </summary>
    private static List<string> Everything(PdfFileSource source, PdfReaderOptions options)
    {
        using var document = PdfDocument.Open(source, options, ownsSource: true);
        var served = Everything(document);
        served.AddRange(document.Diagnostics.Select(diagnostic => diagnostic.ToString()));
        return served;
    }

    private static List<string> Everything(PdfDocument document)
    {
        var served = new List<string>();

        foreach (var number in document.ObjectNumbers.ToList())
        {
            var value = document.GetObject(number);
            served.Add(string.Create(CultureInfo.InvariantCulture, $"{number}: {value}"));

            if (value is PdfStream stream && !stream.HasImageFilter())
            {
                served.Add(Convert.ToHexString(SHA256.HashData(stream.Decode(document.Diagnostics).Span)));
            }
        }

        return served;
    }

    /// <summary>
    /// A source over a file that may be cut short when a read starts at <see cref="CutWhenReadAt"/>, as a file shrinking while
    /// it is open is, the length it gives unchanged; it records where each read starts, and refuses a read past
    /// <see cref="ReadBudget"/>, so that a search that never ends fails the test rather than hang it.
    /// </summary>
    private sealed class EndingSource(byte[] data, List<long>? reads) : PdfFileSource
    {
        private int _available = data.Length;
        private int _count;

        public long CutWhenReadAt { get; init; } = -1;

        public int CutTo { get; init; }

        public override long Length => data.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (++_count > ReadBudget)
            {
                throw new InvalidOperationException($"More than {ReadBudget} reads of a file of {data.Length} bytes.");
            }

            reads?.Add(offset);
            _available = offset == CutWhenReadAt ? Math.Min(_available, CutTo) : _available;

            if (offset >= _available)
            {
                return 0;
            }

            var count = (int)Math.Min(buffer.Length, _available - offset);
            data.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }
    }

    /// <summary>A source whose reads return the count they read plus <paramref name="error"/>.</summary>
    private sealed class MiscountingSource(byte[] data, int error) : PdfFileSource
    {
        public override long Length => data.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, data.Length - offset);
            data.AsSpan((int)offset, count).CopyTo(buffer);
            return error < 0 ? error : count + error;
        }
    }
}
