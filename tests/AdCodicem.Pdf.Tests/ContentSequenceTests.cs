using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M08's third slice: a page's streams joined into the one sequence they are, within what the reader's guards let it hold.</summary>
public class ContentSequenceTests
{
    [Fact]
    public void Operands_may_lie_in_two_streams_and_a_token_in_one()
    {
        var content = Join(new PdfArray([Stream("1 0 0 1 72"), Stream("720 cm q"), Stream("Q")]), out var diagnostics);

        Encoding.Latin1.GetString(content.Span).Should().Be("1 0 0 1 72\n720 cm q\nQ\n");
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void One_stream_is_what_it_decodes_to()
    {
        Encoding.Latin1.GetString(Join(Stream("q Q"), out _).Span).Should().Be("q Q");
        Encoding.Latin1.GetString(Join(Flate("q Q"u8.ToArray()), out _).Span).Should().Be("q Q");
    }

    [Fact]
    public void No_content_is_none()
    {
        Join(PdfNull.Instance, out var diagnostics).IsEmpty.Should().BeTrue();
        Join(new PdfArray(), out _).IsEmpty.Should().BeTrue();
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Content_that_is_neither_a_stream_nor_an_array_is_empty_and_reported()
    {
        Join(PdfInteger.Create(4), out var diagnostics).IsEmpty.Should().BeTrue();

        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.SyntaxUnexpectedToken);
    }

    [Fact]
    public void What_an_array_holds_that_is_no_stream_is_passed_over_and_reported_once()
    {
        var content = Join(new PdfArray([PdfInteger.Create(4), Stream("q"), PdfNull.Instance, PdfInteger.Create(5), Stream("Q")]), out var diagnostics);

        Encoding.Latin1.GetString(content.Span).Should().Be("q\nQ\n");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.SyntaxUnexpectedToken);
        _ = Join(new PdfArray([PdfNull.Instance]), out diagnostics);
        diagnostics.Should().BeEmpty("a null is what a missing stream resolves to");
    }

    [Fact]
    public void Streams_that_join_into_more_than_one_may_decode_to_are_cut_and_reported()
    {
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 10 };

        var content = Join(new PdfArray([Stream("1234567"), Stream("89"), Stream("q")]), out var diagnostics, limits);

        Encoding.Latin1.GetString(content.Span).Should().Be("1234567\n89");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitDecodedStream);
        Encoding.Latin1.GetString(Join(new PdfArray([Stream("123"), Stream("4567")]), out diagnostics, limits).Span).Should().Be("123\n4567\n");
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void One_stream_named_without_end_is_read_as_far_as_the_content_checks_go()
    {
        var one = Stream("q Q");
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 };

        // Each weighs 1,024 bytes twice, those it holds and those it decodes to: 2,054.
        var content = Join(new PdfArray(Enumerable.Repeat(one, 1000)), out var diagnostics, limits);

        content.Length.Should().Be(4 * 4);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
        Join(new PdfArray(Enumerable.Repeat(one, 4)), out diagnostics, limits).Length.Should().Be(4 * 4);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void What_every_filter_of_a_stream_gives_is_weighed()
    {
        // Flate gives a megabyte that RunLengthDecode ends at once: the stream decodes to nothing.
        var data = new byte[1_000_000];
        Array.Fill(data, (byte)0x80);
        var stream = Flate(data);
        stream.Dictionary.Set(PdfName.Filter, new PdfArray([PdfName.FlateDecode, PdfName.Get("RunLengthDecode")]));
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000_000 };

        var content = Join(new PdfArray(Enumerable.Repeat(stream, 1000)), out var diagnostics, limits);

        content.Length.Should().Be(10, "each gives the white space that ends it, and weighs more than a million bytes");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void What_a_stream_holds_weighs_though_it_gives_nothing()
    {
        var stream = Stream(new string(' ', 100_000) + '>');
        stream.Dictionary.Set(PdfName.Filter, PdfName.Get("ASCIIHexDecode"));
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 };

        Join(new PdfArray(Enumerable.Repeat(stream, 100)), out var diagnostics, limits).Length.Should().Be(9);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void What_is_read_again_of_damaged_data_weighs()
    {
        // Where data that ends inside its checksum ends is learned from a second reading, which weighs as much as the first.
        var data = Flate(new byte[100_000]).Data.GetBytes();
        var builder = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents [{string.Join(' ', Enumerable.Repeat("4 0 R", 100))}] >>")
            .Stream(4, "/Filter /FlateDecode", data[..^2].ToArray());
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } }).Open(builder.BuildClassic(1));

        PdfContentSequence.Join(document.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents)!, document.Reader.Guard, document.Reader, new PdfDiagnostics())
            .Length.Should().Be(5 * 100_001);
    }

    [Fact]
    public void Each_filter_weighs_whatever_it_gives()
    {
        var stream = Stream(string.Empty);
        stream.Dictionary.Set(PdfName.Filter, new PdfArray(Enumerable.Repeat(PdfName.Get("ASCIIHexDecode"), 9)));
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 100 * 1024 };

        Join(new PdfArray(Enumerable.Repeat(stream, 1000)), out var diagnostics, limits).Length.Should().Be(9);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void What_is_no_stream_weighs_too()
    {
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10 * 1024 };

        Join(new PdfArray([.. Enumerable.Repeat(PdfNull.Instance, 9), Stream("q")]), out var diagnostics, limits).Length.Should().Be(0);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
        Join(new PdfArray(Enumerable.Repeat(PdfNull.Instance, 9)), out diagnostics, limits).Length.Should().Be(0);
        diagnostics.Should().BeEmpty();
        Join(new PdfArray(Enumerable.Repeat(PdfNull.Instance, 10)), out diagnostics, limits).Length.Should().Be(0);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void An_object_loaded_again_for_each_time_the_array_names_it_is_weighed()
    {
        // More objects than the reader keeps, each long to read, named in turn: every one is read again on each round.
        const int count = 100;
        var builder = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents [{string.Join(' ', Enumerable.Range(0, 1000).Select(i => $"{10 + (i % count)} 0 R"))}] >>");

        for (var i = 0; i < count; i++)
        {
            builder.WithObject(10 + i, $"({new string('a', 20_000)})");
        }

        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 20_000_000 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits, ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(1));
        var diagnostics = new PdfDiagnostics();

        PdfContentSequence.Join(document.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents)!, document.Reader.Guard, document.Reader, diagnostics).Length.Should().Be(0);

        diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck, "the thousand elements themselves weigh a megabyte");
        document.Reader.CountsReloads.Should().BeFalse();
        diagnostics = new PdfDiagnostics();
        PdfContentSequence.Join(new PdfArray([.. Enumerable.Repeat(PdfNull.Instance, 1000), Stream("q")]), document.Reader.Guard, document.Reader, diagnostics).Length.Should().Be(2);
        diagnostics.Should().BeEmpty("what was loaded again before weighs nothing here");
        document.Reader.CountReloads();
        _ = PdfContentSequence.Join(document.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents)!, document.Reader.Guard, document.Reader, diagnostics);
        document.Reader.CountsReloads.Should().BeTrue("the count another keeps goes on");
    }

    [Fact]
    public void A_guard_a_caller_lifts_is_not_reached()
    {
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = int.MaxValue };

        Join(new PdfArray(Enumerable.Repeat(Stream("q Q"), 300_000)), out var diagnostics, limits).Length.Should().Be(1_200_000);
        diagnostics.Should().BeEmpty();
        Join(new PdfArray(Enumerable.Repeat(PdfNull.Instance, 2_200_000)), out diagnostics, limits).Length.Should().Be(0);
        diagnostics.Should().BeEmpty("they weigh more than an int holds, and nothing bounds them");
    }

    [Fact]
    public void A_guard_throws_where_the_document_asked()
    {
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 };
        var pieces = new PdfArray(Enumerable.Repeat(Stream("q Q"), 1000));

        FluentActions.Invoking(() => PdfContentSequence.Join(pieces, new PdfLimitGuard(limits, throwOnLimit: true), null, new PdfDiagnostics()))
            .Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void How_much_of_the_content_the_streams_gave_is_told()
    {
        var flate = new PdfDictionary();
        flate.Set(PdfName.Filter, PdfName.Get("FlateDecode"));
        var unknown = new PdfDictionary();
        unknown.Set(PdfName.Filter, PdfName.Get("Unknown"));

        ExtentOf(new PdfArray([Stream("q"), Stream("Q")])).Should().Be(PdfContentExtent.Whole);
        ExtentOf(new PdfArray([Stream("q"), new PdfStream(flate, PdfStreamData.FromMemory(Deflated(damaged: false)))])).Should().Be(PdfContentExtent.Whole);
        ExtentOf(new PdfArray([Stream("q"), new PdfStream(flate, PdfStreamData.FromMemory(Deflated(damaged: true)))])).Should().Be(PdfContentExtent.Damaged, "its checksum disagrees");
        ExtentOf(new PdfStream(flate, PdfStreamData.FromMemory(Deflated(damaged: false).AsMemory(..^4)))).Should().Be(PdfContentExtent.Doubtful, "the data is whole, unchecked");
        ExtentOf(new PdfStream(flate, PdfStreamData.FromMemory(Deflated(damaged: false).AsMemory(..^7)))).Should().Be(PdfContentExtent.Doubtful, "the data only ends early");
        ExtentOf(new PdfStream(flate, PdfStreamData.FromMemory("no Flate data"u8.ToArray()))).Should().Be(PdfContentExtent.Damaged);
        ExtentOf(new PdfArray([new PdfStream(flate, PdfStreamData.FromMemory("no Flate data"u8.ToArray())), Stream("q")])).Should().Be(PdfContentExtent.Damaged, "what follows does not mend it");
        ExtentOf(new PdfArray([new PdfStream(flate, PdfStreamData.FromMemory("no Flate data"u8.ToArray())), new PdfStream(unknown, PdfStreamData.FromMemory("q"u8.ToArray()))])).Should().Be(PdfContentExtent.Cut);
        ExtentOf(new PdfStream(unknown, PdfStreamData.FromMemory("data"u8.ToArray()))).Should().Be(PdfContentExtent.Cut);
        ExtentOf(Encoded("LZWDecode", 0x80, 0x0B, 0x60, 0x50)).Should().Be(PdfContentExtent.Doubtful, "no code ends it");
        ExtentOf(Encoded("LZWDecode", 0xFF, 0xFF)).Should().Be(PdfContentExtent.Damaged, "a code it does not define");
        ExtentOf(Encoded("RunLengthDecode", 5, (byte)'q')).Should().Be(PdfContentExtent.Doubtful, "it ends inside a run");
        ExtentOf(Encoded("ASCIIHexDecode", [.. "713"u8])).Should().Be(PdfContentExtent.Doubtful, "it ends after a digit without its pair");
        ExtentOf(Encoded("ASCIIHexDecode", [.. "71!>"u8])).Should().Be(PdfContentExtent.Damaged, "a byte encodes nothing");
        ExtentOf(Encoded("ASCII85Decode", [.. "uuuuu~>"u8])).Should().Be(PdfContentExtent.Damaged, "a group fits in no four bytes");
        ExtentOf(Encoded("ASCII85Decode", [.. "87cUR~x"u8])).Should().Be(PdfContentExtent.Damaged, "the marker that ends it is broken");
        ExtentOf(Encoded("ASCII85Decode", [.. "87cUR8~>"u8])).Should().Be(PdfContentExtent.Damaged, "a group of one digit encodes nothing");
        ExtentOf(new PdfArray(Enumerable.Repeat(Stream("q Q"), 1000)), PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 }).Should().Be(PdfContentExtent.Cut);

        // The filter after the damaged one decodes what it is given whole.
        var chained = new PdfDictionary();
        chained.Set(PdfName.Filter, new PdfArray([PdfName.FlateDecode, PdfName.Get("ASCIIHexDecode")]));
        var hexadecimal = Flate([.. "71>"u8]).GetRawBytes().ToArray();
        hexadecimal[^1] ^= 1;
        ExtentOf(new PdfStream(chained, PdfStreamData.FromMemory(hexadecimal))).Should().Be(PdfContentExtent.Damaged);

        // The checksum's last byte is an end-of-line only a length a guard hides says is the data's or not.
        var hidden = Flate([.. "0 0 1 1 re f"u8]).GetRawBytes().ToArray();
        hidden[^1] = (byte)'\n';
        ExtentOf(new PdfStream(flate, PdfStreamData.FromMemory(hidden))).Should().Be(PdfContentExtent.Damaged);
        ExtentOf(new PdfStream(flate, new DataOfHiddenEnd(hidden))).Should().Be(PdfContentExtent.Whole);

        // What the page before had says nothing of this one.
        var diagnostics = new PdfDiagnostics();
        diagnostics.Warn(PdfDiagnosticCode.FilterFailed, "The page before.");
        _ = PdfContentSequence.JoinAndMeasure(Stream("q"), new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false), null, diagnostics, [], out var next, out _);
        next.Should().Be(PdfContentExtent.Whole);

        static PdfStream Encoded(string filter, params byte[] data)
        {
            var dictionary = new PdfDictionary();
            dictionary.Set(PdfName.Filter, PdfName.Get(filter));
            return new PdfStream(dictionary, PdfStreamData.FromMemory(data));
        }

        static byte[] Deflated(bool damaged)
        {
            var output = new MemoryStream();

            using (var flate = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            {
                flate.Write("0 0 1 1 re f"u8);
            }

            var data = output.ToArray();
            data[^1] ^= damaged ? (byte)1 : (byte)0;
            return data;
        }

        static PdfContentExtent ExtentOf(PdfObject contents, PdfReaderLimits? limits = null)
        {
            _ = PdfContentSequence.JoinAndMeasure(contents, new PdfLimitGuard(limits ?? PdfReaderLimits.Default, throwOnLimit: false), null, new PdfDiagnostics(), [], out var extent, out _);
            return extent;
        }
    }

    private static ReadOnlyMemory<byte> Join(PdfObject contents, out PdfDiagnostics diagnostics, PdfReaderLimits? limits = null)
    {
        diagnostics = new PdfDiagnostics();
        return PdfContentSequence.Join(contents, new PdfLimitGuard(limits ?? PdfReaderLimits.Default, throwOnLimit: false), null, diagnostics);
    }

    /// <summary>Data whose end a guard hides.</summary>
    private sealed class DataOfHiddenEnd(byte[] data) : PdfStreamData
    {
        public override int Length => data.Length;

        internal override bool EndHidden => true;

        public override ReadOnlyMemory<byte> GetBytes() => data;
    }

    private static PdfStream Stream(string content) => new(new PdfDictionary(), PdfStreamData.FromMemory(Encoding.Latin1.GetBytes(content)));

    private static PdfStream Flate(byte[] content)
    {
        using var output = new MemoryStream();

        using (var deflate = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(content);
        }

        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
        return new PdfStream(dictionary, PdfStreamData.FromMemory(output.ToArray()));
    }
}
