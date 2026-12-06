using System.Globalization;
using System.Security.Cryptography;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a source whose reads give fewer bytes than asked (#52), or whose data ends before the length it gives (#331), makes
/// of what the reader reads.
/// </summary>
public class ShortReadTests
{
    /// <summary>How many reads an opening and a read of every object may make of a file of a few hundred bytes.</summary>
    private const int ReadBudget = 100_000;

    public static TheoryData<string> CorpusDocuments => new(Corpus.Paths);

    [Theory]
    [MemberData(nameof(CorpusDocuments))]
    public void A_source_whose_reads_give_fewer_bytes_than_asked_reads_as_one_that_gives_them_all(string file)
    {
        // A read that gives part of what it was asked for is asked again for the rest: a source over blocks of 4,093 bytes,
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
    public void A_source_whose_data_ends_before_its_length_ends_every_search_where_its_data_ends(string shape, string guard)
    {
        // The search for a classic table's trailer past the rows a guard left unread, given a window shorter than asked,
        // looked at the same window again forever (#331). Whatever read the data is cut on, and wherever it is cut, opening
        // the file and reading every object end, within a bound of reads, without throwing.
        var (file, options) = shape switch
        {
            "table linking an older table twice" => (StoppedSectionFiles.Stopped("/Prev {older} /XRefStm {older}").File, StoppedSectionFiles.Guard(guard)),
            _ => (StoppedSectionFiles.CutBeforeItsRows("{self}", updated: true).File, new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionLength = 150 } }),
        };
        var reads = new List<long>();

        using (var recorded = PdfDocument.Open(new EndingSource(file, reads), options, ownsSource: true))
        {
            Everything(recorded);
        }

        foreach (var at in reads.Distinct())
        {
            foreach (var cut in Cuts(at, file.Length))
            {
                var source = new EndingSource(file, reads: null) { CutWhenReadAt = at, CutTo = cut };
                var open = () =>
                {
                    using var document = PdfDocument.Open(source, options, ownsSource: true);
                    Everything(document);
                };

                open.Should().NotThrow($"the data cut to {cut} bytes on the read at {at} ends every search");
            }
        }
    }

    public static TheoryData<string, string> StoppedTables => new()
    {
        { "table linking an older table twice", "table rows" },
        { "table linking an older table twice", "table index" },
        { "table cut before its rows, under an update", "table rows" },
    };

    /// <summary>
    /// The lengths a test cuts the data to on a read at <paramref name="at"/>: at the read, a byte past it, and about each of
    /// the lengths a search's windows end at, the edge of a classic table's search among them.
    /// </summary>
    private static IEnumerable<int> Cuts(long at, int length)
    {
        int[] past = [-50, -1, 0, 1, 2, 31, 32, 33, 40, 64, 100];
        return past.Select(offset => (int)Math.Clamp(at + offset, 0, length - 1)).Distinct();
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
