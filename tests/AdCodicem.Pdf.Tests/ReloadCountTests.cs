using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the reader tells of loading the same objects again, which finding the resources pages use weighs.</summary>
public class ReloadCountTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";
    private const string Tree = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
    private const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] >>";

    [Fact]
    public void An_object_the_cache_let_go_costs_what_it_is_parsed_from_and_a_first_load_nothing()
    {
        var builder = Document().WithObject(4, "[1 2 3]");

        for (var i = 0; i < 128; i++)
        {
            builder.WithObject(5 + i, "[7]");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(rootNumber: 1));
        document.Reader.CountReloads();

        Load(document, Enumerable.Range(4, 129)).Should().Be(0, "each was loaded once");
        Load(document, [132]).Should().Be(0, "the cache holds it");
        Load(document, [4]).Should().BeInRange(8 * "4 0 obj\n[1 2 3]".Length, 8 * "4 0 obj\n[1 2 3]\nendobj\n5 0 obj".Length);
    }

    [Fact]
    public void A_stream_loaded_again_costs_its_data_once_and_not_as_what_is_parsed()
    {
        var builder = Document().Stream(4, "", new string(' ', 100_000));

        for (var i = 0; i < 128; i++)
        {
            builder.WithObject(5 + i, "[7]");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(rootNumber: 1));
        document.Reader.CountReloads();
        _ = Load(document, Enumerable.Range(4, 129));

        Load(document, [4]).Should().BeInRange(100_000, 101_000);
    }

    [Fact]
    public void An_object_stream_decoded_again_costs_what_each_of_its_filters_took_and_gave()
    {
        // Two that the reader does not keep together, the index rebuilt from what they hold.
        var padding = new string(' ', 17 * 1024 * 1024);
        var first = Pack("10 0 11 4 12 8 ", "[1] [2] [3] " + padding);
        var second = Pack("20 0 21 4 ", "[4] [5] " + padding);
        var bytes = Document()
            .Stream(4, "/Type /ObjStm /N 3 /First 15 /Filter [/ASCIIHexDecode /FlateDecode]", first.Encoded)
            .Stream(5, "/Type /ObjStm /N 2 /First 10 /Filter [/ASCIIHexDecode /FlateDecode]", second.Encoded)
            .BuildClassic(rootNumber: 1, includeXRef: false);
        using var document = new PdfReader().Open(bytes);
        document.Reader.CountReloads();
        Load(document, [10, 20]).Should().Be(0, "each stream was decoded once");
        _ = Load(document, [11, 21]);

        // Another object of the stream, never loaded itself.
        Load(document, [12]).Should().Be(first.Encoded.Length + first.Deflated + first.Decoded);
        document.Reader.ReloadTables.Should().Be(2, "one entry for the objects, and one for the streams");
    }

    [Fact]
    public void An_object_stream_decoded_again_costs_what_looking_for_a_line_ending_spent()
    {
        // Stored line feeds, none of which makes the checksum agree.
        var padding = new string('\n', 80) + new string(' ', 17 * 1024 * 1024);
        var bytes = Document()
            .Stream(4, "/Type /ObjStm /N 3 /First 15 /Filter /FlateDecode", Damaged("10 0 11 4 12 8 [1] [2] [3] " + padding))
            .Stream(5, "/Type /ObjStm /N 2 /First 10 /Filter /FlateDecode", Damaged("20 0 21 4 [4] [5] " + padding))
            .BuildClassic(rootNumber: 1, includeXRef: false);
        using var document = new PdfReader().Open(bytes);
        document.Reader.CountReloads();
        _ = Load(document, [10, 20, 11, 21]);

        Load(document, [12]).Should().BeGreaterThan(3L * 2 * padding.Length, "the search reads the data again, and more for its edits, where a reading takes and gives it once");
    }

    [Fact]
    public void A_member_of_an_object_stream_loaded_again_costs_what_it_is_parsed_from()
    {
        var pack = Pack("10 0 11 4 ", "[1] [2] ");
        var builder = Document().Stream(4, "/Type /ObjStm /N 2 /First 10 /Filter [/ASCIIHexDecode /FlateDecode]", pack.Encoded);

        for (var i = 0; i < 128; i++)
        {
            builder.WithObject(100 + i, "[7]");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(rootNumber: 1, includeXRef: false));
        document.Reader.CountReloads();
        Load(document, Enumerable.Range(100, 128).Prepend(10)).Should().Be(0);

        Load(document, [10]).Should().BeInRange(8 * "[1]".Length, 8 * "[1] ".Length, "the reader still holds what the stream decodes to");
    }

    [Fact]
    public void A_copy_ends_the_counting_with_its_part()
    {
        using var document = new PdfReader().Open(Document()
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents 4 0 R >>").Stream(4, "", "q Q").BuildClassic(rootNumber: 1));

        _ = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        document.Reader.ReloadTables.Should().Be(0);
    }

    [Fact]
    public void Counting_ended_tells_nothing_more()
    {
        var builder = Document();

        for (var i = 0; i < 128; i++)
        {
            builder.WithObject(5 + i, "[7]");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(rootNumber: 1));
        document.Reader.CountReloads();
        Load(document, Enumerable.Range(5, 128).Concat([5])).Should().BePositive();

        document.Reader.CountReloads(counting: false);

        Load(document, Enumerable.Range(5, 128)).Should().Be(0);
    }

    [Fact]
    public void What_loading_takes_holds_the_object_stream_decoded_for_it_the_first_time_too()
    {
        var other = $"[{string.Concat(Enumerable.Repeat("0 ", 20_000))}]";
        using var document = new PdfReader().Open(Document().WithObject(5, "[7]").WithObject(6, other).BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], compressObjectStream: true));
        var before = document.Reader.LoadingCost;

        Load(document, [5]).Should().Be(0, "it is not loaded again");

        (document.Reader.LoadingCost - before).Should().BeGreaterThan(other.Length);
    }

    private static TestPdfBuilder Document() => new TestPdfBuilder().WithObject(1, Catalog).WithObject(2, Tree).WithObject(3, Page);

    private static long Load(PdfDocument document, IEnumerable<int> numbers)
    {
        var before = document.Reader.ReloadingCost;

        foreach (var number in numbers)
        {
            document.GetObject(new PdfObjectId(number, 0)).Should().NotBe(PdfNull.Instance);
        }

        return document.Reader.ReloadingCost - before;
    }

    private static byte[] Damaged(string text)
    {
        using var encoded = new MemoryStream();

        using (var zlib = new ZLibStream(encoded, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.Write(Encoding.ASCII.GetBytes(text));
        }

        var data = encoded.ToArray();
        data[^1] ^= 1;
        return data;
    }

    private static (string Encoded, int Deflated, int Decoded) Pack(string header, string members)
    {
        var data = Encoding.ASCII.GetBytes(header + members);
        using var deflated = new MemoryStream();

        using (var zlib = new ZLibStream(deflated, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return (Convert.ToHexString(deflated.ToArray()) + ">", (int)deflated.Length, data.Length);
    }
}
