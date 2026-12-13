using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A file written forward only: its header, objects under numbers reserved ahead, streams of known and of unknown length,
/// compressed or not, a classic table whose every row lands on its object, the trailer and the identifier — read back by
/// the reader with nothing to say.
/// </summary>
public sealed class WriterTests
{
    private static readonly PdfName Type = PdfName.Get("Type");
    private static readonly PdfName Pages = PdfName.Get("Pages");
    private static readonly PdfName Kids = PdfName.Get("Kids");
    private static readonly PdfName Count = PdfName.Get("Count");
    private static readonly PdfName Parent = PdfName.Get("Parent");
    private static readonly PdfName MediaBox = PdfName.Get("MediaBox");
    private static readonly PdfName Contents = PdfName.Get("Contents");
    private static readonly PdfName Root = PdfName.Get("Root");
    private static readonly PdfName Filter = PdfName.Get("Filter");

    [Fact]
    public void A_written_document_reads_back_with_no_diagnostic_and_every_row_on_its_object()
    {
        var (bytes, contents) = WriteDocument();

        using var document = new PdfReader().Open(bytes);
        document.Diagnostics.Should().BeEmpty();
        document.Version.Should().Be(PdfVersion.Pdf17);
        document.Catalog![Type].Should().Be(PdfName.Catalog);

        var page = document.Catalog[Pages].Resolved().Should().BeOfType<PdfDictionary>().Subject[Kids].Should().BeOfType<PdfArray>().Subject.Resolved(0).Should().BeOfType<PdfDictionary>().Subject;
        var streams = page[Contents].Should().BeOfType<PdfArray>().Subject;
        streams.Count.Should().Be(contents.Length);

        for (var i = 0; i < contents.Length; i++)
        {
            streams.Resolved(i).Should().BeOfType<PdfStream>().Subject.Decode().ToArray().Should().Equal(contents[i], $"content stream {i} decodes to what was written");
        }

        foreach (var (number, offset) in Rows(bytes))
        {
            Encoding.ASCII.GetString(bytes, (int)offset, 16).Should().StartWith(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n"));
            _ = document.GetObject(new PdfObjectId(number));
        }

        document.Diagnostics.Should().BeEmpty("every object the table lists reads where the table says");
    }

    [Fact]
    public void The_header_names_the_version_and_carries_the_binary_marker()
    {
        var bytes = Write(writer => writer.Finish(Catalog(writer)), version: "2.0");

        Encoding.ASCII.GetString(bytes, 0, 9).Should().Be("%PDF-2.0\n");
        bytes[9].Should().Be((byte)'%');
        bytes.AsSpan(10, 4).ToArray().Should().OnlyContain(b => b > 127);
        bytes[14].Should().Be((byte)'\n');
    }

    [Fact]
    public void Every_row_of_the_table_is_twenty_bytes_ending_in_cr_lf()
    {
        var (bytes, _) = WriteDocument();
        var text = Encoding.Latin1.GetString(bytes);
        var table = text.LastIndexOf("\nxref\n", StringComparison.Ordinal) + 1;
        var rows = text[(text.IndexOf('\n', table + 5) + 1)..text.IndexOf("trailer", table, StringComparison.Ordinal)];

        rows.Length.Should().Be(20 * (Rows(bytes).Count + 1));

        for (var at = 0; at < rows.Length; at += 20)
        {
            rows.Substring(at + 18, 2).Should().Be("\r\n");
        }

        rows[..20].Should().Be("0000000000 65535 f\r\n");
    }

    [Fact]
    public void A_stream_of_known_length_is_given_it_directly_and_one_made_on_the_fly_an_object_right_after_it()
    {
        var output = new MemoryStream();
        using (var writer = new PdfWriter(output, "1.7"))
        {
            var known = writer.Reserve();
            var made = writer.Reserve();
            writer.WriteStream(known, new PdfDictionary(), "abc"u8);
            var data = writer.BeginStream(made, new PdfDictionary(), length: null, compress: false);
            data.Write("hello"u8);
            writer.EndStream();
            writer.Finish(Catalog(writer));
        }

        var text = Encoding.Latin1.GetString(output.ToArray());
        text.Should().Contain("1 0 obj\n<</Length 3>>\nstream\nabc\nendstream\nendobj\n");
        text.Should().Contain("2 0 obj\n<</Length 3 0 R>>\nstream\nhello\nendstream\nendobj\n3 0 obj\n5\nendobj\n");
    }

    [Fact]
    public void A_stream_compressed_on_the_fly_names_flate_and_decodes_to_its_data()
    {
        var data = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("0 0 m 100 100 l S\n", 500)));
        var output = new MemoryStream();
        PdfObjectId id;

        using (var writer = new PdfWriter(output, "1.7"))
        {
            id = writer.Reserve();
            var body = writer.BeginStream(id, Entry(Type, PdfName.Get("XObject")), length: null, compress: true);
            body.Write(data);
            writer.EndStream();
            writer.Finish(Catalog(writer));
        }

        using var document = new PdfReader().Open(output.ToArray());
        var stream = document.GetObject(id).Should().BeOfType<PdfStream>().Subject;
        stream.Dictionary[Filter].Should().Be(PdfName.Get("FlateDecode"));
        stream.RawLength.Should().BeLessThan(data.Length / 10);
        stream.Decode().ToArray().Should().Equal(data);
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_stream_written_as_it_was_encoded_keeps_its_own_filter()
    {
        var data = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("q Q\n", 300)));
        var encoded = new MemoryStream();

        using (var zlib = new System.IO.Compression.ZLibStream(encoded, System.IO.Compression.CompressionLevel.Optimal))
        {
            zlib.Write(data);
        }

        var output = new MemoryStream();
        PdfObjectId id;

        using (var writer = new PdfWriter(output, "1.7"))
        {
            id = writer.Reserve();
            writer.WriteStream(id, Entry(Filter, PdfName.Get("FlateDecode")), encoded.ToArray());
            writer.Finish(Catalog(writer));
        }

        using var document = new PdfReader().Open(output.ToArray());
        var stream = document.GetObject(id).Should().BeOfType<PdfStream>().Subject;
        stream.Dictionary[Filter].Should().Be(PdfName.Get("FlateDecode"));
        stream.Decode().ToArray().Should().Equal(data);
    }

    [Fact]
    public void A_stream_dictionarys_own_length_is_replaced_by_the_one_written()
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7"))
        {
            var id = writer.Reserve();
            var dictionary = new PdfDictionary();
            dictionary.Set(PdfName.Length, PdfInteger.Create(999));
            dictionary.Set(Type, PdfName.Get("Metadata"));
            writer.WriteStream(id, dictionary, "xy"u8);
            writer.Finish(Catalog(writer));
        }

        Encoding.Latin1.GetString(output.ToArray()).Should().Contain("<</Type /Metadata /Length 2>>\nstream\nxy\nendstream");
    }

    [Fact]
    public void A_number_reserved_and_never_written_fails_the_finish()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        var catalog = Catalog(writer);
        _ = writer.Reserve();

        FluentActions.Invoking(() => writer.Finish(catalog)).Should().Throw<InvalidOperationException>()
            .WithMessage("Object 2 was reserved and never written: a reference to it would name nothing.");

        using var first = new PdfWriter(new MemoryStream(), "1.7");
        _ = first.Reserve();
        first.WriteObject(first.Reserve(), PdfNull.Instance);
        FluentActions.Invoking(() => first.Finish(new PdfDictionary())).Should().Throw<InvalidOperationException>()
            .WithMessage("Object 1 was reserved and never written: a reference to it would name nothing.");
    }

    [Fact]
    public void A_stream_given_another_length_than_declared_is_refused_when_it_ends()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        var id = writer.Reserve();
        var data = writer.BeginStream(id, new PdfDictionary(), length: 4, compress: false);
        data.Write("abc"u8);

        FluentActions.Invoking(writer.EndStream).Should().Throw<InvalidOperationException>()
            .WithMessage("The stream 1 0 R was declared 4 bytes long and given 3: its /Length would lie.");
    }

    [Fact]
    public void Calls_out_of_turn_are_refused()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        var id = writer.Reserve();

        FluentActions.Invoking(() => writer.WriteObject(new PdfObjectId(2), PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("Object 2 0 R was not reserved by this writer.");
        FluentActions.Invoking(() => writer.WriteObject(new PdfObjectId(1, 1), PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("Object 1 1 R was not reserved by this writer.");
        FluentActions.Invoking(() => writer.WriteObject(new PdfObjectId(0), PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("Object 0 0 R was not reserved by this writer.");
        FluentActions.Invoking(() => writer.WriteObject(id, new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(default)))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(writer.EndStream).Should().Throw<InvalidOperationException>().WithMessage("No stream is open.");
        FluentActions.Invoking(() => writer.BeginStream(id, Entry(Filter, PdfName.Get("DCTDecode")), null, compress: true)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => writer.BeginStream(id, Entry(PdfName.Get("DecodeParms"), new PdfDictionary()), null, compress: true)).Should().Throw<ArgumentException>()
            .WithMessage("A stream compressed on the fly names no filter and no filter parameters*");
        FluentActions.Invoking(() => writer.BeginStream(id, new PdfDictionary(), 3, compress: true)).Should().Throw<ArgumentException>()
            .WithMessage("A stream compressed on the fly is given its length after its data*").And.ParamName.Should().Be("length");
        writer.Count.Should().Be(1, "a refused call reserves no number for a length");
        FluentActions.Invoking(() => writer.BeginStream(id, new PdfDictionary(), -1, compress: false)).Should().Throw<ArgumentOutOfRangeException>();

        FluentActions.Invoking(() => writer.WriteDictionary(new PdfObjectId(2), new PdfDictionary(), [], null)).Should().Throw<InvalidOperationException>().WithMessage("Object 2 0 R was not reserved by this writer.");

        writer.WriteObject(id, PdfInteger.Create(7));
        FluentActions.Invoking(() => writer.WriteObject(id, PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("Object 1 0 R is written already.");
        FluentActions.Invoking(() => writer.WriteDictionary(id, new PdfDictionary(), [], null)).Should().Throw<InvalidOperationException>().WithMessage("Object 1 0 R is written already.");

        var stream = writer.Reserve();
        _ = writer.BeginStream(stream, new PdfDictionary(), 0, compress: false);
        FluentActions.Invoking(writer.Reserve).Should().NotThrow("a number may be reserved while a stream is open, for what it refers to");
        FluentActions.Invoking(() => writer.WriteObject(writer.Reserve(), PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("The stream 2 0 R is open: EndStream ends it first.");
        FluentActions.Invoking(() => writer.Finish(new PdfDictionary())).Should().Throw<InvalidOperationException>().WithMessage("The stream 2 0 R is open*");
        writer.EndStream();
    }

    [Fact]
    public void Nothing_is_written_once_the_file_is_finished()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        writer.Finish(Catalog(writer));

        FluentActions.Invoking(writer.Reserve).Should().Throw<InvalidOperationException>().WithMessage("The file is finished: its trailer is written.");
        FluentActions.Invoking(() => writer.WriteObject(new PdfObjectId(1), PdfNull.Instance)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => writer.BeginStream(new PdfObjectId(1), new PdfDictionary(), null, compress: false)).Should().Throw<InvalidOperationException>()
            .WithMessage("The file is finished: its trailer is written.");
        writer.Count.Should().Be(1, "a stream refused reserves no number for its length");
        FluentActions.Invoking(() => writer.Finish(new PdfDictionary())).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_stream_refused_while_another_is_open_reserves_nothing_and_the_file_still_finishes()
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7"))
        {
            var trailer = Catalog(writer);
            var open = writer.Reserve();
            var other = writer.Reserve();
            _ = writer.BeginStream(open, new PdfDictionary(), null, compress: false);
            var reserved = writer.Count;

            FluentActions.Invoking(() => writer.BeginStream(other, new PdfDictionary(), null, compress: false)).Should().Throw<InvalidOperationException>()
                .WithMessage("The stream 2 0 R is open: EndStream ends it first.");
            FluentActions.Invoking(() => writer.BeginStream(new PdfObjectId(99), new PdfDictionary(), null, compress: true)).Should().Throw<InvalidOperationException>();
            writer.Count.Should().Be(reserved, "neither refusal reserved a number for a length it would never write");

            writer.EndStream();
            writer.WriteObject(other, PdfNull.Instance);
            writer.Finish(trailer);
        }

        using var document = new PdfReader().Open(output.ToArray());
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_exception_in_the_middle_of_an_object_leaves_the_writer_refusing_everything_but_dispose()
    {
        var writer = new PdfWriter(new MemoryStream(), "1.7", maxDepth: 2);
        var id = writer.Reserve();

        FluentActions.Invoking(() => writer.WriteObject(id, new PdfArray { new PdfArray { new PdfArray() } })).Should().Throw<PdfWriteException>();

        const string Faulted = "An earlier write failed: the output is unfinished, and is to be discarded.";
        var other = writer.Reserve();
        FluentActions.Invoking(() => writer.WriteObject(other, PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage(Faulted);
        FluentActions.Invoking(() => writer.WriteObject(id, PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage(Faulted);
        FluentActions.Invoking(() => writer.BeginStream(id, new PdfDictionary(), 0, compress: false)).Should().Throw<InvalidOperationException>().WithMessage(Faulted);
        FluentActions.Invoking(writer.EndStream).Should().Throw<InvalidOperationException>().WithMessage(Faulted);
        FluentActions.Invoking(() => writer.Finish(new PdfDictionary())).Should().Throw<InvalidOperationException>().WithMessage(Faulted);
        FluentActions.Invoking(writer.Dispose).Should().NotThrow();
    }

    [Fact]
    public void A_stream_dictionary_refused_or_a_length_that_lies_faults_the_writer()
    {
        using var deep = new PdfWriter(new MemoryStream(), "1.7", maxDepth: 1);
        FluentActions.Invoking(() => deep.BeginStream(deep.Reserve(), Entry(Contents, new PdfArray { new PdfArray() }), null, compress: false)).Should().Throw<PdfWriteException>();
        FluentActions.Invoking(() => deep.WriteObject(deep.Reserve(), PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("An earlier write failed*");

        using var lying = new PdfWriter(new MemoryStream(), "1.7");
        _ = lying.BeginStream(lying.Reserve(), new PdfDictionary(), length: 2, compress: false);
        FluentActions.Invoking(lying.EndStream).Should().Throw<InvalidOperationException>().WithMessage("*its /Length would lie.");
        FluentActions.Invoking(() => lying.WriteObject(lying.Reserve(), PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("An earlier write failed*");

        using var far = new PdfWriter(new MemoryStream(), "1.7", origin: PdfWriter.MaxTableOffset);
        far.WriteObject(far.Reserve(), PdfNull.Instance);
        FluentActions.Invoking(() => far.Finish(new PdfDictionary())).Should().Throw<PdfWriteException>();
        FluentActions.Invoking(() => far.Finish(new PdfDictionary())).Should().Throw<InvalidOperationException>().WithMessage("An earlier write failed*");
    }

    [Fact]
    public void A_stream_that_throws_as_it_is_written_to_faults_the_writer_and_is_given_nothing_more()
    {
        var output = new FailingStream();
        var writer = new PdfWriter(output, "1.7");
        var data = writer.BeginStream(writer.Reserve(), new PdfDictionary(), null, compress: false);

        FluentActions.Invoking(() => data.Write(new byte[PdfOutputBuffer.Capacity + 1])).Should().Throw<IOException>();
        output.Attempts.Should().Be(1);

        FluentActions.Invoking(writer.EndStream).Should().Throw<InvalidOperationException>().WithMessage("An earlier write failed*");
        FluentActions.Invoking(() => writer.Finish(new PdfDictionary())).Should().Throw<InvalidOperationException>().WithMessage("An earlier write failed*");
        FluentActions.Invoking(() => data.Write(new byte[PdfOutputBuffer.Capacity + 1])).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(writer.Dispose).Should().NotThrow();
        output.Attempts.Should().Be(1, "nothing more is given to a stream that threw, not even on dispose");
    }

    [Fact]
    public async Task A_deferred_writer_writes_the_bytes_a_synchronous_one_writes_through_write_async_alone()
    {
        // Enough objects for the table to be given to the stream in several writes, and a stream whose data, written at
        // once, grows the buffer past its capacity.
        var data = new byte[3 * PdfOutputBuffer.Capacity];
        new Random(5).NextBytes(data);
        var expected = Write(writer => writer.Finish(Fill(writer, data)));
        using var stream = new AsyncOnlyWriteStream();

        using (var writer = new PdfWriter(stream, "1.7", deferred: true))
        {
            var trailer = Fill(writer, data);
            await writer.FlushAsync(TestContext.Current.CancellationToken);
            await writer.FinishAsync(trailer, default, default, TestContext.Current.CancellationToken);
        }

        stream.Written.Should().Equal(expected);
        stream.AsyncWrites.Should().BeGreaterThan(2);

        // The stream is given a full buffer at a time, or more where an object grew it, but for the last write.
        stream.WriteLengths.SkipLast(1).Should().OnlyContain(length => length >= PdfOutputBuffer.Capacity);

        static PdfDictionary Fill(PdfWriter writer, byte[] data)
        {
            var trailer = Catalog(writer);
            writer.WriteStream(writer.Reserve(), new PdfDictionary(), data);

            for (var i = 0; i < 4000; i++)
            {
                writer.WriteObject(writer.Reserve(), PdfNull.Instance);
            }

            return trailer;
        }
    }

    [Fact]
    public async Task A_deferred_writer_whose_write_failed_partway_gives_the_stream_nothing_more()
    {
        using var stream = new AsyncOnlyWriteStream();
        using var writer = new PdfWriter(stream, "1.7", deferred: true);
        _ = writer.BeginStream(writer.Reserve(), new PdfDictionary(), length: 2, compress: false);
        FluentActions.Invoking(writer.EndStream).Should().Throw<InvalidOperationException>().WithMessage("*its /Length would lie.");

        await FluentActions.Awaiting(async () => await writer.FlushAsync(TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("An earlier write failed*");
        stream.AsyncWrites.Should().Be(0);
    }

    [Fact]
    public async Task Each_writer_refuses_the_other_ones_way_of_giving_the_stream_its_bytes()
    {
        var token = TestContext.Current.CancellationToken;
        using var synchronous = new PdfWriter(new MemoryStream(), "1.7");
        var catalog = Catalog(synchronous);
        await FluentActions.Awaiting(async () => await synchronous.FlushAsync(token)).Should().ThrowAsync<InvalidOperationException>().WithMessage("*not built deferred.");
        await FluentActions.Awaiting(async () => await synchronous.FinishAsync(catalog, default, default, token)).Should().ThrowAsync<InvalidOperationException>().WithMessage("*not built deferred.");
        synchronous.Finish(catalog);

        var deferred = new PdfWriter(new MemoryStream(), "1.7", deferred: true);
        var deferredCatalog = Catalog(deferred);
        FluentActions.Invoking(() => deferred.Finish(deferredCatalog)).Should().Throw<InvalidOperationException>().WithMessage("A deferred writer finishes with FinishAsync.");
        await deferred.FlushAsync(token);
        deferred.Room.Should().BeGreaterThan(0);
        deferred.Dispose();
        await FluentActions.Awaiting(async () => await deferred.FlushAsync(token)).Should().ThrowAsync<ObjectDisposedException>();
        await FluentActions.Awaiting(async () => await deferred.FinishAsync(deferredCatalog, default, default, token)).Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public void A_disposed_writer_refuses_every_call()
    {
        var writer = new PdfWriter(new MemoryStream(), "1.7");
        var id = writer.Reserve();
        writer.Dispose();
        writer.Dispose();

        FluentActions.Invoking(writer.Reserve).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => writer.WriteObject(id, PdfNull.Instance)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => writer.WriteStream(id, new PdfDictionary(), default)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => writer.BeginStream(id, new PdfDictionary(), null, compress: false)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(writer.EndStream).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => writer.Finish(new PdfDictionary())).Should().Throw<ObjectDisposedException>();
        writer.Count.Should().Be(1);
    }

    [Fact]
    public void The_trailer_takes_the_writers_size_and_identifier_and_drops_another_files_sections()
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7"))
        {
            var trailer = Catalog(writer);
            trailer.Set(PdfName.Get("Size"), PdfInteger.Create(99));
            trailer.Set(PdfName.Get("Prev"), PdfInteger.Create(1234));
            trailer.Set(PdfName.Get("XRefStm"), PdfInteger.Create(5678));
            trailer.Set(PdfName.Get("ID"), PdfInteger.Create(0));

            // A trailer read from a cross-reference stream carries the stream's own entries.
            foreach (var key in new[] { "Type", "W", "Index", "Length", "Filter", "DecodeParms", "F", "FFilter", "FDecodeParms", "DL" })
            {
                trailer.Set(PdfName.Get(key), PdfInteger.Create(1));
            }

            writer.Finish(trailer);
        }

        var bytes = output.ToArray();
        var text = Encoding.Latin1.GetString(bytes);
        var trailerAt = text.IndexOf("trailer\n", StringComparison.Ordinal);
        var hash = Convert.ToHexString(SHA256.HashData(bytes.AsSpan(0, trailerAt))[..16]);

        text[trailerAt..].Should().StartWith($"trailer\n<</Root 1 0 R /Size 2 /ID [<{hash}> <{hash}>]>>\nstartxref\n");
        text.Should().EndWith("%%EOF\n");
        text[(text.IndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Should().StartWith((text.LastIndexOf("\nxref\n0 2", StringComparison.Ordinal) + 1).ToString(CultureInfo.InvariantCulture) + "\n");
    }

    [Fact]
    public void The_identifier_takes_the_elements_it_is_given()
    {
        var first = Write(writer => writer.Finish(Catalog(writer), first: [1, 2]));
        var both = Write(writer => writer.Finish(Catalog(writer), first: [1, 2], second: [3, 4]), hashIdentifier: false);

        Encoding.Latin1.GetString(first).Should().MatchRegex("/ID \\[<0102> <[0-9A-F]{32}>\\]");
        Encoding.Latin1.GetString(both).Should().Contain("/ID [<0102> <0304>]");
        FluentActions.Invoking(() => Write(writer => writer.Finish(Catalog(writer)), hashIdentifier: false)).Should().Throw<InvalidOperationException>()
            .WithMessage("The writer was built not to hash, and no identifier was given.");
    }

    [Fact]
    public void Numbers_are_reserved_past_the_first_table_of_offsets()
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7"))
        {
            var trailer = Catalog(writer);

            for (var i = 0; i < 200; i++)
            {
                writer.WriteObject(writer.Reserve(), PdfInteger.Create(i));
            }

            writer.Count.Should().Be(201);
            writer.Finish(trailer);
        }

        using var document = new PdfReader().Open(output.ToArray());
        document.Diagnostics.Should().BeEmpty();
        document.GetObject(201).Should().Be(PdfInteger.Create(199));
        Rows(output.ToArray()).Should().HaveCount(201);
    }

    [Fact]
    public void The_same_calls_write_the_same_bytes()
    {
        WriteDocument().Bytes.Should().Equal(WriteDocument().Bytes);
    }

    [Fact]
    public void Offsets_count_from_the_files_start_when_the_writer_starts_past_it()
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7", origin: 1000))
        {
            writer.Position.Should().Be(1015);
            writer.Finish(Catalog(writer));
        }

        var text = Encoding.Latin1.GetString(output.ToArray());
        text.Should().Contain("0000001015 00000 n\r\n");
    }

    [Fact]
    public void An_object_past_the_offset_a_table_holds_is_refused()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7", origin: PdfWriter.MaxTableOffset - 14);
        var catalog = Catalog(writer);

        FluentActions.Invoking(() => writer.Finish(catalog)).Should().Throw<PdfWriteException>()
            .WithMessage("Object 1 starts at byte 10000000000, past the 9999999999 a classic table's row can give: a cross-reference stream says where it is.");
    }

    [Fact]
    public void An_object_at_the_last_offset_a_table_holds_is_written()
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7", origin: PdfWriter.MaxTableOffset - 15))
        {
            writer.Finish(Catalog(writer));
        }

        Encoding.Latin1.GetString(output.ToArray()).Should().Contain("9999999999 00000 n\r\n");
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.7 ")]
    [InlineData("1,7")]
    [InlineData("1.10")]
    [InlineData("17")]
    [InlineData(".7")]
    [InlineData("1.")]
    [InlineData("1.x")]
    [InlineData("x.7")]
    [InlineData("1..")]
    public void A_version_the_header_cannot_name_is_refused(string version)
    {
        FluentActions.Invoking(() => new PdfWriter(new MemoryStream(), version)).Should().Throw<ArgumentException>()
            .WithMessage($"The version {version} is not one digit, a point and one digit.*").And.ParamName.Should().Be("version");
    }

    [Fact]
    public void Arguments_are_checked()
    {
        FluentActions.Invoking(() => new PdfWriter(new MemoryStream(), "1.7", origin: -1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfWriter(new MemoryStream(), "1.7", origin: PdfWriter.MaxTableOffset + 1)).Should().Throw<ArgumentOutOfRangeException>().And.ParamName.Should().Be("origin");
        FluentActions.Invoking(() => new PdfWriter(new MemoryStream(), "1.7", maxDepth: 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfWriter(null!, "1.7")).Should().Throw<ArgumentNullException>().And.ParamName.Should().Be("output");
        FluentActions.Invoking(() => new PdfWriter(new MemoryStream(), null!)).Should().Throw<ArgumentNullException>().And.ParamName.Should().Be("version");
        FluentActions.Invoking(() => new PdfWriter(new MemoryStream([], writable: false), "1.7")).Should().Throw<ArgumentException>().And.ParamName.Should().Be("output");
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        var id = writer.Reserve();
        FluentActions.Invoking(() => writer.WriteObject(id, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => writer.BeginStream(id, null!, 0, false)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => writer.Finish(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => writer.WriteObject(id, PdfNull.Instance)).Should().NotThrow("a refused argument leaves the writer as it was");
    }

    [Fact]
    public void A_depth_refused_rents_no_buffer_it_would_leave_unreturned()
    {
        // The pool hands this thread back the array it last returned: a writer that rented one before throwing would get
        // it, and never return it.
        var returned = ArrayPool<byte>.Shared.Rent(PdfOutputBuffer.Capacity);
        ArrayPool<byte>.Shared.Return(returned);

        FluentActions.Invoking(() => new PdfWriter(new MemoryStream(), "1.7", maxDepth: 0)).Should().Throw<ArgumentOutOfRangeException>();

        var rented = ArrayPool<byte>.Shared.Rent(PdfOutputBuffer.Capacity);
        ArrayPool<byte>.Shared.Return(rented);
        rented.Should().BeSameAs(returned, "the depth is checked before the output rents its buffer");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hundred_megabyte_stream_made_on_the_fly_is_written_in_flat_memory(bool compress)
    {
        var chunk = new byte[64 * 1024];
        new Random(42).NextBytes(chunk);
        var output = new CountingStream();

        var allocated = Allocations.Least(
            () =>
            {
                output.Reset();
                using var writer = new PdfWriter(output, "1.7");
                var id = writer.Reserve();
                var data = writer.BeginStream(id, new PdfDictionary(), length: null, compress);

                for (var i = 0; i < 1600; i++)
                {
                    data.Write(chunk);
                }

                writer.EndStream();
                writer.Finish(Catalog(writer));
                return output.Count;
            },
            out var written);

        written.Should().BeGreaterThan(compress ? 90L * 1024 * 1024 : 100L * 1024 * 1024 - 1);
        allocated.Should().BeLessThan(2 * 1024 * 1024, "the data goes through the writer's pooled buffer, never kept");
    }

    [Fact]
    public void Disposing_of_a_writer_with_a_stream_open_gives_back_what_it_holds()
    {
        var output = new MemoryStream();
        var writer = new PdfWriter(output, "1.7");
        var data = writer.BeginStream(writer.Reserve(), new PdfDictionary(), null, compress: true);
        data.Write(new byte[1000]);
        var written = output.Length;
        FluentActions.Invoking(writer.Dispose).Should().NotThrow();
        FluentActions.Invoking(writer.Dispose).Should().NotThrow();
        output.Length.Should().Be(written, "what the compressor still held is dropped, and the buffer is not flushed");
        FluentActions.Invoking(() => data.Write([1])).Should().Throw<ObjectDisposedException>("the compressor is released");

        var plain = new PdfWriter(new MemoryStream(), "1.7");
        _ = plain.BeginStream(plain.Reserve(), new PdfDictionary(), null, compress: false);
        FluentActions.Invoking(plain.Dispose).Should().NotThrow();

        var failing = new FailingStream();
        var compressed = new PdfWriter(failing, "1.7");
        compressed.BeginStream(compressed.Reserve(), new PdfDictionary(), null, compress: true).Write(new byte[1000]);
        FluentActions.Invoking(compressed.Dispose).Should().NotThrow("disposing gives the stream nothing");
        failing.Attempts.Should().Be(0);

        // The buffer all but full when the writer is disposed of: what the compressor still held would overflow it.
        var full = new MemoryStream();
        var nearly = new PdfWriter(full, "1.7");
        var body = nearly.BeginStream(nearly.Reserve(), new PdfDictionary(), null, compress: true);
        var chunk = new byte[256];
        var random = new Random(11);

        while (nearly.Position - full.Length < PdfOutputBuffer.Capacity - 512 || full.Length == 0)
        {
            random.NextBytes(chunk);
            body.Write(chunk);
        }

        var flushed = full.Length;
        nearly.Dispose();
        full.Length.Should().Be(flushed, "the compressor's last bytes are dropped, not flushed through a full buffer");
    }

    [Fact]
    public void A_streams_data_is_written_forward_only_and_ends_with_the_stream()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        var data = writer.BeginStream(writer.Reserve(), new PdfDictionary(), null, compress: false);

        data.CanRead.Should().BeFalse();
        data.CanSeek.Should().BeFalse();
        data.CanWrite.Should().BeTrue();
        data.WriteByte((byte)'a');
        data.Write([0, (byte)'b', (byte)'c', 0], 1, 2);
        data.Flush();
        data.Position.Should().Be(3);
        FluentActions.Invoking(() => data.Write(null!, 0, 0)).Should().ThrowExactly<ArgumentNullException>();
        FluentActions.Invoking(() => data.Write(new byte[2], 1, 2)).Should().Throw<ArgumentException>();
        data.Position.Should().Be(3, "a write refused writes nothing");
        FluentActions.Invoking(() => data.Length).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => data.Position = 0).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => data.Read(new byte[1], 0, 1)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => data.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => data.SetLength(0)).Should().Throw<NotSupportedException>();

        writer.EndStream();
        data.CanWrite.Should().BeFalse();
        FluentActions.Invoking(() => data.WriteByte(0)).Should().Throw<ObjectDisposedException>();
    }

    /// <summary>A catalog, a page tree of one page whose contents are three streams — known length, made on the fly, compressed — and the trailer.</summary>
    private static (byte[] Bytes, byte[][] Contents) WriteDocument()
    {
        byte[][] contents = ["0 0 m 10 10 l S"u8.ToArray(), "BT /F1 12 Tf (made) Tj ET"u8.ToArray(), Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("1 0 0 1 0 0 cm\n", 200)))];
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, "1.7"))
        {
            var catalog = writer.Reserve();
            var pages = writer.Reserve();
            var page = writer.Reserve();
            var known = writer.Reserve();
            var made = writer.Reserve();
            var compressed = writer.Reserve();

            writer.WriteObject(catalog, Dictionary((Type, PdfName.Catalog), (Pages, new PdfReference(pages))));
            writer.WriteObject(pages, Dictionary((Type, Pages), (Kids, new PdfArray([new PdfReference(page)])), (Count, PdfInteger.Create(1))));
            writer.WriteObject(page, Dictionary(
                (Type, PdfName.Get("Page")),
                (Parent, new PdfReference(pages)),
                (MediaBox, new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), PdfInteger.Create(612), PdfInteger.Create(792)])),
                (Contents, new PdfArray([new PdfReference(known), new PdfReference(made), new PdfReference(compressed)]))));
            writer.WriteStream(known, new PdfDictionary(), contents[0]);

            var data = writer.BeginStream(made, new PdfDictionary(), length: null, compress: false);
            data.Write(contents[1]);
            writer.EndStream();

            data = writer.BeginStream(compressed, new PdfDictionary(), length: null, compress: true);
            data.Write(contents[2]);
            writer.EndStream();

            writer.Finish(Entry(Root, new PdfReference(catalog)));
        }

        return (output.ToArray(), contents);
    }

    /// <summary>Writes a catalog with no pages as object 1 and returns a trailer naming it.</summary>
    private static PdfDictionary Catalog(PdfWriter writer)
    {
        var catalog = writer.Reserve();
        writer.WriteObject(catalog, Entry(Type, PdfName.Catalog));
        return Entry(Root, new PdfReference(catalog));
    }

    private static byte[] Write(Action<PdfWriter> write, string version = "1.7", bool hashIdentifier = true)
    {
        var output = new MemoryStream();

        using (var writer = new PdfWriter(output, version, hashIdentifier: hashIdentifier))
        {
            write(writer);
        }

        return output.ToArray();
    }

    /// <summary>The rows of the file's table that are in use: each object's number and offset.</summary>
    private static List<(int Number, long Offset)> Rows(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var table = text.LastIndexOf("\nxref\n", StringComparison.Ordinal) + 1;
        var lines = text[table..text.IndexOf("trailer", table, StringComparison.Ordinal)].Split('\n');
        var rows = new List<(int, long)>();

        // "xref", "0 N", then rows; row i + 2 is object i.
        for (var i = 3; i < lines.Length - 1; i++)
        {
            rows.Add((i - 2, long.Parse(lines[i][..10], CultureInfo.InvariantCulture)));
        }

        return rows;
    }

    private static PdfDictionary Entry(PdfName key, PdfObject value) => Dictionary((key, value));

    private static PdfDictionary Dictionary(params (PdfName Key, PdfObject Value)[] entries)
    {
        var dictionary = new PdfDictionary();

        foreach (var (key, value) in entries)
        {
            dictionary.Set(key, value);
        }

        return dictionary;
    }

    /// <summary>A stream that counts what it is given and keeps none of it.</summary>
    /// <summary>A stream that throws at every write, and counts them.</summary>
    private sealed class FailingStream : MemoryStream
    {
        public int Attempts { get; private set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Attempts++;
            throw new IOException("The disk is full.");
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Attempts++;
            throw new IOException("The disk is full.");
        }
    }

    private sealed class CountingStream : Stream
    {
        public long Count { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => Count;

        public override long Position { get => Count; set => throw new NotSupportedException(); }

        public void Reset() => Count = 0;

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Count += count;

        public override void Write(ReadOnlySpan<byte> buffer) => Count += buffer.Length;
    }
}
