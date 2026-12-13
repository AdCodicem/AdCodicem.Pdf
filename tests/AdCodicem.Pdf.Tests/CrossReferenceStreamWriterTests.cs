using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A file written with a cross-reference stream and object streams (M03, slice 4): the stream's rows each locate their
/// object, its <c>/W</c> as narrow as its values, its dictionary the trailer; objects grouped at most a hundred and 64 KB
/// decoded to a stream, one larger than a group on its own — read back by the reader with nothing to say.
/// </summary>
public sealed class CrossReferenceStreamWriterTests
{
    private static readonly PdfName Type = PdfName.Get("Type");
    private static readonly PdfName Pages = PdfName.Get("Pages");
    private static readonly PdfName Kids = PdfName.Get("Kids");
    private static readonly PdfName Count = PdfName.Get("Count");
    private static readonly PdfName Values = PdfName.Get("Values");
    private static readonly PdfName W = PdfName.Get("W");

    [Fact]
    public void A_document_written_with_a_cross_reference_stream_and_object_streams_reads_back_with_no_diagnostic()
    {
        var bytes = Write(writer =>
        {
            var catalog = writer.Reserve();
            var pages = writer.Reserve();
            var content = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog), (Pages, new PdfReference(pages)), (Values, new PdfReference(content))), compressed: true);
            writer.WriteObject(pages, Dictionary((Type, Pages), (Kids, new PdfArray()), (Count, PdfInteger.Create(0))), compressed: true);
            writer.WriteStream(content, new PdfDictionary(), "0 0 m"u8);
            writer.Finish(Trailer(catalog));
        });

        using var document = new PdfReader().Open(bytes);
        document.Catalog![Pages].Resolved().Should().BeOfType<PdfDictionary>().Subject[Type].Should().Be(Pages);
        document.Catalog.Get(Values).Should().BeOfType<PdfStream>().Subject.GetRawBytes().ToArray().Should().Equal("0 0 m"u8.ToArray());
        document.Diagnostics.Should().BeEmpty();

        var reader = document.Reader;
        reader.Structure.Sections.Should().ContainSingle().Which.Kind.Should().Be(XRefSectionKind.Stream);
        reader.Index.TryGet(1, out var first).Should().BeTrue();
        first.Kind.Should().Be(XRefEntryKind.Compressed);
        first.IndexInObjectStream.Should().Be(0);
        reader.Index.TryGet(2, out var second).Should().BeTrue();
        second.Should().Be(XRefEntry.Compressed(first.ObjectStreamNumber, 1));
        reader.Index.TryGet(3, out var stream).Should().BeTrue();
        stream.Kind.Should().Be(XRefEntryKind.Regular, "a stream is never in an object stream");
    }

    [Fact]
    public void Every_row_locates_its_object_the_stream_itself_included()
    {
        var bytes = Write(writer =>
        {
            var catalog = writer.Reserve();
            var data = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog), (Values, new PdfReference(data))));
            writer.WriteObject(data, PdfInteger.Create(42));
            writer.Finish(Trailer(catalog));
        }, objectStreams: false);

        using var document = new PdfReader().Open(bytes);
        var startxref = StartXRef(bytes);

        foreach (var (number, entry) in document.Reader.Index)
        {
            if (number == 0)
            {
                entry.Kind.Should().Be(XRefEntryKind.Free);
                continue;
            }

            entry.Kind.Should().Be(XRefEntryKind.Regular, "a writer without object streams writes every object on its own");
            Encoding.ASCII.GetString(bytes, (int)entry.Offset, 12).Should().StartWith(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n"));
        }

        document.Reader.Index.TryGet(3, out var self).Should().BeTrue();
        self.Offset.Should().Be(startxref, "the cross-reference stream lists itself, where startxref names it");
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_widths_are_as_narrow_as_the_largest_offset_number_and_index()
    {
        var small = Write(writer =>
        {
            var catalog = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);
            writer.Finish(Trailer(catalog));
        });

        // An object past 65,535 bytes: three bytes of offset; 150 objects grouped: an index up to 49 in the second stream.
        var large = Write(writer =>
        {
            var catalog = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);

            for (var i = 0; i < 150; i++)
            {
                writer.WriteObject(writer.Reserve(), PdfInteger.Create(i), compressed: true);
            }

            writer.WriteStream(writer.Reserve(), new PdfDictionary(), new byte[70_000]);
            writer.WriteObject(writer.Reserve(), PdfInteger.Create(1));
            writer.Finish(Trailer(catalog));
        });

        Widths(small).Should().Equal(1, 1, 1);
        Widths(large).Should().Equal(1, 3, 1);
    }

    [Fact]
    public void An_object_stream_holds_at_most_a_hundred_objects()
    {
        var ids = new List<PdfObjectId>();
        var bytes = Write(writer =>
        {
            var catalog = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);

            for (var i = 0; i < 250; i++)
            {
                // Each object stream takes the next number when it is written, among the objects'.
                var id = writer.Reserve();
                ids.Add(id);
                writer.WriteObject(id, PdfInteger.Create(i), compressed: true);
            }

            writer.Finish(Trailer(catalog));
        });

        using var document = new PdfReader().Open(bytes);
        Groups(document).Should().Equal(100, 100, 51);

        for (var i = 0; i < ids.Count; i++)
        {
            document.GetObject(ids[i]).Should().Be(PdfInteger.Create(i));
        }

        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_object_stream_holds_at_most_64_KB_decoded_and_a_larger_object_stands_on_its_own()
    {
        var text = new string('a', 10_000);
        var strings = new List<PdfObjectId>();
        PdfObjectId large = default, seven = default;
        var bytes = Write(writer =>
        {
            var catalog = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);

            // Ten strings of 10,002 bytes and a line feed: six fit beside the catalog in 64 KB, the next four in another.
            for (var i = 0; i < 10; i++)
            {
                var id = writer.Reserve();
                strings.Add(id);
                writer.WriteObject(id, new PdfString(Encoding.ASCII.GetBytes(text)), compressed: true);
            }

            // Larger than any group: written on its own, and the group goes on with the next object.
            large = writer.Reserve();
            writer.WriteObject(large, new PdfString(new byte[ObjectStreamGroup.MaxDecodedLength]), compressed: true);
            seven = writer.Reserve();
            writer.WriteObject(seven, PdfInteger.Create(7), compressed: true);
            writer.Finish(Trailer(catalog));
        });

        using var document = new PdfReader().Open(bytes);
        Groups(document).Should().Equal(7, 5);
        document.Reader.Index.TryGet(large.Number, out var entry).Should().BeTrue();
        entry.Kind.Should().Be(XRefEntryKind.Regular, "an object larger than a group is written on its own");
        document.GetObject(large).Should().BeOfType<PdfString>().Subject.Bytes.Length.Should().Be(ObjectStreamGroup.MaxDecodedLength);
        document.GetObject(seven).Should().Be(PdfInteger.Create(7));

        foreach (var stream in ObjectStreams(document))
        {
            stream.Decode().Length.Should().BeLessThanOrEqualTo(ObjectStreamGroup.MaxDecodedLength);
        }

        foreach (var id in strings)
        {
            document.GetObject(id).Should().BeOfType<PdfString>().Subject.Bytes.Length.Should().Be(10_000);
        }

        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_cross_reference_stream_carries_the_trailer_and_drops_another_files_sections()
    {
        var trailer = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /Root 1 0 R /Info 2 0 R /Prev 1234 /XRefStm 99 /Type /XRef /W [1 4 2] /Index [0 3] /Size 7 /Length 3 /Filter /LZWDecode /DecodeParms << /Predictor 12 >> /ID [<00> <01>] /Custom (kept) >>")).ParseObject();
        var bytes = Write(writer =>
        {
            var catalog = writer.Reserve();
            var info = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);
            writer.WriteObject(info, new PdfDictionary(), compressed: true);
            writer.Finish((PdfDictionary)trailer, "permanent"u8);
        });

        using var document = new PdfReader().Open(bytes);
        var written = document.Trailer;
        written.GetRaw(PdfName.Get("Prev")).Should().BeNull();
        written.GetRaw(PdfName.Get("XRefStm")).Should().BeNull();
        written.GetRaw(PdfName.Get("Index")).Should().BeNull();
        written.GetRaw(PdfName.Get("DecodeParms")).Should().BeNull();
        written[PdfName.Get("Filter")].Should().Be(PdfName.Get("FlateDecode"));
        written[Type].Should().Be(PdfName.Get("XRef"));
        written.GetInteger(PdfName.Size).Should().Be(5, "a catalog, an information dictionary, an object stream, the cross-reference stream and the free head");
        written[PdfName.Get("Custom")].Should().BeOfType<PdfString>().Subject.ToText().Should().Be("kept");
        var id = written[PdfName.ID].Should().BeOfType<PdfArray>().Subject;
        ((PdfString)id[0]).Bytes.ToArray().Should().Equal("permanent"u8.ToArray());
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_identifier_hashes_every_byte_before_the_cross_reference_stream()
    {
        var bytes = Write(writer =>
        {
            var catalog = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);
            writer.Finish(Trailer(catalog));
        });

        using var document = new PdfReader().Open(bytes);
        var id = document.Trailer[PdfName.ID].Should().BeOfType<PdfArray>().Subject;
        var expected = SHA256.HashData(bytes.AsSpan(0, (int)StartXRef(bytes)))[..16];

        ((PdfString)id[1]).Bytes.ToArray().Should().Equal(expected);
        ((PdfString)id[0]).Bytes.ToArray().Should().Equal(expected, "the first element is the second when none is given");
    }

    [Fact]
    public void The_same_calls_write_the_same_bytes()
    {
        static void Document(PdfWriter writer)
        {
            var catalog = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);

            for (var i = 0; i < 120; i++)
            {
                writer.WriteObject(writer.Reserve(), PdfInteger.Create(i), compressed: true);
            }

            writer.Finish(Trailer(catalog));
        }

        Write(Document).Should().Equal(Write(Document));
    }

    [Fact]
    public void A_writer_built_with_object_streams_that_compresses_nothing_writes_no_object_stream()
    {
        var bytes = Write(writer =>
        {
            var catalog = writer.Reserve();
            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)));
            writer.Finish(Trailer(catalog));
        });

        using var document = new PdfReader().Open(bytes);
        document.Trailer.GetInteger(PdfName.Size).Should().Be(3, "the free head, the catalog and the cross-reference stream");
        Groups(document).Should().BeEmpty();
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_number_reserved_and_never_written_still_fails_the_finish_once_the_group_is_written()
    {
        var output = new MemoryStream();
        using var writer = new PdfWriter(output, "1.7", crossReferenceStream: true, objectStreams: true);
        var catalog = writer.Reserve();
        _ = writer.Reserve();
        writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);

        FluentActions.Invoking(() => writer.Finish(Trailer(catalog))).Should().Throw<InvalidOperationException>()
            .WithMessage("Object 2 was reserved and never written*");
    }

    [Fact]
    public void An_object_written_into_the_group_is_written_once()
    {
        var output = new MemoryStream();
        using var writer = new PdfWriter(output, "1.7", crossReferenceStream: true, objectStreams: true);
        var catalog = writer.Reserve();
        writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);

        FluentActions.Invoking(() => writer.WriteObject(catalog, PdfInteger.Create(1), compressed: true)).Should().Throw<InvalidOperationException>().WithMessage("*written already*");
        FluentActions.Invoking(() => writer.WriteObject(catalog, PdfInteger.Create(1))).Should().Throw<InvalidOperationException>().WithMessage("*written already*");
        writer.Finish(Trailer(catalog));
    }

    [Fact]
    public void Object_streams_need_a_writer_built_for_them_and_a_cross_reference_stream()
    {
        var output = new MemoryStream();

        FluentActions.Invoking(() => new PdfWriter(output, "1.7", objectStreams: true)).Should().Throw<ArgumentException>()
            .WithParameterName("objectStreams");
        output.Length.Should().Be(0);

        using var writer = new PdfWriter(output, "1.7", crossReferenceStream: true);
        var catalog = writer.Reserve();

        FluentActions.Invoking(() => writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true)).Should().Throw<InvalidOperationException>()
            .WithMessage("The writer was built without object streams*");
        FluentActions.Invoking(() => writer.WriteDictionary(catalog, new PdfDictionary(), [], null, compressed: true)).Should().Throw<InvalidOperationException>()
            .WithMessage("The writer was built without object streams*");
        writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)));
        writer.Finish(Trailer(catalog));
    }

    [Fact]
    public void A_dictionary_written_into_the_group_has_its_entries_replaced()
    {
        var bytes = Write(writer =>
        {
            var catalog = writer.Reserve();
            writer.WriteDictionary(catalog, Dictionary((Type, PdfName.Catalog), (PdfName.Version, PdfName.Get("1.4"))), [new(PdfName.Version, null)], null, compressed: true);
            writer.Finish(Trailer(catalog));
        });

        using var document = new PdfReader().Open(bytes);
        document.Catalog!.ContainsKey(PdfName.Version).Should().BeFalse();
        document.Reader.Index.TryGet(1, out var entry).Should().BeTrue();
        entry.Kind.Should().Be(XRefEntryKind.Compressed);
    }

    [Fact]
    public void An_exception_in_the_middle_of_a_grouped_object_leaves_the_writer_refusing_everything_but_dispose()
    {
        var output = new MemoryStream();
        var writer = new PdfWriter(output, "1.7", maxDepth: 2, crossReferenceStream: true, objectStreams: true);
        var catalog = writer.Reserve();
        var deep = new PdfArray { new PdfArray { new PdfArray() } };

        FluentActions.Invoking(() => writer.WriteObject(catalog, deep, compressed: true)).Should().Throw<PdfWriteException>();
        FluentActions.Invoking(() => writer.WriteObject(catalog, PdfInteger.Create(1), compressed: true)).Should().Throw<InvalidOperationException>().WithMessage("An earlier write failed*");
        FluentActions.Invoking(() => writer.Finish(Trailer(catalog))).Should().Throw<InvalidOperationException>().WithMessage("An earlier write failed*");
        writer.Dispose();
        writer.Dispose();
    }

    [Fact]
    public void Disposing_of_a_writer_with_objects_still_grouped_writes_nothing_more()
    {
        var output = new MemoryStream();
        var writer = new PdfWriter(output, "1.7", crossReferenceStream: true, objectStreams: true);
        var catalog = writer.Reserve();
        writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)), compressed: true);
        writer.Dispose();

        output.Length.Should().Be(0, "the header is still buffered, and nothing finished the file");
        FluentActions.Invoking(() => writer.WriteObject(writer.Reserve(), PdfInteger.Create(1), compressed: true)).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_cross_reference_stream_starts_past_the_offsets_a_table_holds()
    {
        var output = new MemoryStream();
        var origin = PdfWriter.MaxTableOffset + 1;

        FluentActions.Invoking(() => new PdfWriter(output, "1.7", origin: origin)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("origin");

        using var writer = new PdfWriter(output, "1.7", origin: origin, crossReferenceStream: true);
        var catalog = writer.Reserve();
        writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog)));
        writer.Finish(Trailer(catalog));

        var text = Encoding.Latin1.GetString(output.ToArray());
        var startxref = long.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..text.LastIndexOf("\n%%EOF", StringComparison.Ordinal)], CultureInfo.InvariantCulture);
        startxref.Should().Be(origin + text.LastIndexOf("2 0 obj", StringComparison.Ordinal), "offsets count from the file's start, past ten digits");
    }

    /// <summary>How many objects each object stream holds, in the order of the streams' numbers.</summary>
    private static List<int> Groups(PdfDocument document)
    {
        var counts = new SortedDictionary<int, int>();

        foreach (var (_, entry) in document.Reader.Index)
        {
            if (entry.Kind == XRefEntryKind.Compressed)
            {
                counts[entry.ObjectStreamNumber] = counts.GetValueOrDefault(entry.ObjectStreamNumber) + 1;
            }
        }

        return [.. counts.Values];
    }

    private static List<PdfStream> ObjectStreams(PdfDocument document)
    {
        var numbers = new SortedSet<int>();

        foreach (var (_, entry) in document.Reader.Index)
        {
            if (entry.Kind == XRefEntryKind.Compressed)
            {
                _ = numbers.Add(entry.ObjectStreamNumber);
            }
        }

        return [.. numbers.Select(number => (PdfStream)document.GetObject(new PdfObjectId(number)))];
    }

    private static List<long> Widths(byte[] bytes)
    {
        using var document = new PdfReader().Open(bytes);
        document.Diagnostics.Should().BeEmpty();
        return [.. document.Trailer[W].Should().BeOfType<PdfArray>().Subject.Select(width => ((PdfInteger)width).Value)];
    }

    private static long StartXRef(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10;
        return long.Parse(text[at..text.IndexOf('\n', at)], CultureInfo.InvariantCulture);
    }

    private static byte[] Write(Action<PdfWriter> write, bool objectStreams = true)
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7", crossReferenceStream: true, objectStreams: objectStreams))
        {
            write(writer);
        }

        return output.ToArray();
    }

    private static PdfDictionary Trailer(PdfObjectId catalog) => Dictionary((PdfName.Root, new PdfReference(catalog)));

    private static PdfDictionary Dictionary(params (PdfName Key, PdfObject Value)[] entries)
    {
        var dictionary = new PdfDictionary();

        foreach (var (key, value) in entries)
        {
            dictionary.Set(key, value);
        }

        return dictionary;
    }
}
