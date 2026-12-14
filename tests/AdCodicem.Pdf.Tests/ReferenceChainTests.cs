using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The chains of references a copy of one part follows (<see cref="ReferenceChain"/>): what no file can produce, and the
/// shapes a test reaches more directly through the type than through a copy.
/// </summary>
public sealed class ReferenceChainTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(31, 32)]
    [InlineData(32, null)]
    [InlineData(40, null)]
    public void A_chain_is_followed_as_far_as_a_resolution_follows_it(int links, int? holder)
    {
        var source = new ChainSource(links, 0);
        var start = new PdfReference(new PdfObjectId(1), source);

        var found = new ReferenceChain().Holder(start);

        (found?.Number).Should().Be(holder);
        (start.Resolve() is PdfNull).Should().Be(holder is null, "a chain is cut where a resolution cuts it");
    }

    [Theory]
    [InlineData(40, 0, 0)]
    [InlineData(5, 3, 3)]
    [InlineData(5, 1, 1)]
    [InlineData(5, 5, 5)]
    [InlineData(32, 7, 7)]
    public void A_cut_chain_is_told_of_as_the_links_followed_describe_it(int links, int loopsBackTo, int described)
    {
        var source = new ChainSource(links, loopsBackTo);
        var chain = new ReferenceChain();
        var start = new PdfReference(new PdfObjectId(1), source);
        chain.Holder(start).Should().BeNull();
        var reads = source.Reads;

        chain.Value(start, null).Should().BeSameAs(PdfNull.Instance);

        source.Reads.Should().Be(reads, "the chain is not read again to be described");
        source.Cut.Should().Equal((new PdfObjectId(1), new PdfObjectId(described)));
    }

    [Fact]
    public void A_chain_followed_before_is_not_read_again()
    {
        var source = new ChainSource(10, 0);
        var chain = new ReferenceChain();
        _ = chain.Holder(new PdfReference(new PdfObjectId(1), source));
        var reads = source.Reads;

        var holder = chain.Holder(new PdfReference(new PdfObjectId(4), source));

        (holder?.Number).Should().Be(11);
        source.Reads.Should().Be(reads);
    }

    [Fact]
    public void A_reference_without_a_source_is_its_own_holder_and_reads_as_null()
    {
        var chain = new ReferenceChain();
        var reference = new PdfReference(new PdfObjectId(5));

        var holder = chain.Holder(reference);

        holder.Should().Be(new PdfObjectId(5));
        chain.Value(reference, holder).Should().BeSameAs(PdfNull.Instance);
        chain.Value(reference, null).Should().BeSameAs(PdfNull.Instance);
    }

    [Fact]
    public void A_cut_chain_of_a_source_that_observes_none_reads_as_null()
    {
        var source = new LoopSource();
        var chain = new ReferenceChain();
        var start = new PdfReference(new PdfObjectId(1), source);

        chain.Holder(start).Should().BeNull();
        chain.Value(start, null).Should().BeSameAs(PdfNull.Instance);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(4)]
    public void A_holder_an_index_rebuilt_since_defines_as_a_reference_reads_as_a_resolution_reads_it(int number)
    {
        // Object 5 is defined twice: the table indexes [3 0 R /Fit], and a later definition, 6 0 R, is what a rebuild keeps.
        // Object 9's row names that later definition's header, so that loading 9 rebuilds the index.
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new Dictionary<int, int>();
        Define(text, offsets, 1, "<< /Type /Catalog /Pages 2 0 R >>");
        Define(text, offsets, 2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        Define(text, offsets, 3, "<< /Type /Page /Parent 2 0 R >>");
        Define(text, offsets, 4, "5 0 R");
        Define(text, offsets, 5, "[3 0 R /Fit]");
        var indexed = offsets[5];
        Define(text, offsets, 6, "[3 0 R /XYZ 0 0 0]");
        Define(text, offsets, 5, "6 0 R");
        offsets[9] = offsets[5];
        offsets[5] = indexed;
        var table = text.Length;
        text.Append("xref\n0 10\n0000000000 65535 f \n");

        for (var n = 1; n < 10; n++)
        {
            text.Append(offsets.TryGetValue(n, out var at) ? $"{at:D10} 00000 n \n" : "0000000000 00000 f \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 10 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(text.ToString()));
        var start = new PdfReference(new PdfObjectId(number), ((PdfReference)document.Catalog!.GetRaw(PdfName.Pages)!).Source);
        var chain = new ReferenceChain();
        var holder = chain.Holder(start);
        chain.Value(start, holder).Should().BeOfType<PdfArray>().Which.Count.Should().Be(2);

        _ = document.GetObject(new PdfObjectId(9));

        document.Diagnostics.Contains(PdfDiagnosticCode.XRefRebuilt).Should().BeTrue();
        chain.Value(start, holder).Should().BeOfType<PdfArray>().Which.Count.Should().Be(5, "the holder now leads on to 6");
    }

    private static void Define(StringBuilder text, Dictionary<int, int> offsets, int number, string body)
    {
        offsets[number] = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
    }

    /// <summary>
    /// Serves objects 1 to <c>links</c>, each naming the next, or the last naming object <c>loopsBackTo</c> where it is not
    /// 0, and the one past them holding 7; counts its reads, and records each cut chain it is told of with the object it
    /// loops back to, numbered -1 where it is not given.
    /// </summary>
    private sealed class ChainSource(int links, int loopsBackTo) : IPdfObjectSource, IPdfReferenceChainObserver
    {
        public int Reads { get; private set; }

        public List<(PdfObjectId Start, PdfObjectId LoopsBackTo)> Cut { get; } = [];

        public PdfObject GetObject(PdfObjectId id)
        {
            Reads++;
            return id.Number > links ? PdfInteger.Create(7)
                : id.Number == links && loopsBackTo > 0 ? new PdfReference(new PdfObjectId(loopsBackTo), this)
                : new PdfReference(new PdfObjectId(id.Number + 1), this);
        }

        public void ChainCut(PdfReference start) => Cut.Add((start.Id, new PdfObjectId(-1)));

        public void ChainCut(PdfReference start, PdfObjectId loopsBackTo) => Cut.Add((start.Id, loopsBackTo));
    }

    /// <summary>Serves objects 1 and 2, each naming the other, and observes no chain.</summary>
    private sealed class LoopSource : IPdfObjectSource
    {
        public PdfObject GetObject(PdfObjectId id) => new PdfReference(new PdfObjectId(3 - id.Number), this);
    }
}
