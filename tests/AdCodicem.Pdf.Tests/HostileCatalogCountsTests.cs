using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Absurd counts in what the catalog merges read (#1010, #1011, #1012): a portfolio whose name-tree nodes share their arrays, a
/// layer configuration with a huge category or intent array, and color profiles many intents name or many streams hold, each
/// copied inside a budget of allocations or time.
/// </summary>
public class HostileCatalogCountsTests
{
    private const string Tree = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>";
    private const string Page = "<< /Type /Page /Parent 2 0 R >>";

    [Fact]
    public void A_portfolio_whose_nodes_share_one_kids_array_is_counted_once_a_node()
    {
        // Every node of the tree names object 5 as its kids, and object 5 lists every node: each is entered once.
        const int Nodes = 8_000;
        var kids = new StringBuilder();
        var objects = new List<(int, string)> { (4, "<< /Kids 5 0 R >>") };

        for (var i = 0; i < Nodes; i++)
        {
            _ = kids.Append(10 + i).Append(" 0 R ");
            objects.Add((10 + i, "<< /Kids 5 0 R >>"));
        }

        objects.Add((5, $"[{kids}]"));
        using var document = Portfolio([.. objects]);

        var allocated = Allocations.Least(() => Extract(document), out var report);

        report.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PortfolioCoverOnly)
            .Which.Message.Should().Contain("its 0 members are not unpacked");
        allocated.Should().BeLessThan(48L * 1024 * 1024, "each node is entered once, not once for each node that names its kids");
    }

    [Fact]
    public void A_portfolio_whose_leaves_share_one_names_array_counts_its_members_once()
    {
        // Every leaf names object 5 as its names: the two members it lists are counted once, not once a leaf.
        const int Leaves = 8_000;
        var kids = new StringBuilder();
        var objects = new List<(int, string)>();

        for (var i = 0; i < Leaves; i++)
        {
            _ = kids.Append(10 + i).Append(" 0 R ");
            objects.Add((10 + i, "<< /Names 5 0 R >>"));
        }

        objects.Add((4, $"<< /Kids [{kids}] >>"));
        objects.Add((5, "[(a) 6 0 R (b) 6 0 R]"));
        objects.Add((6, "<< /Type /Filespec /F (a.txt) >>"));
        using var document = Portfolio([.. objects]);

        var allocated = Allocations.Least(() => Extract(document), out var report);

        report.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PortfolioCoverOnly)
            .Which.Message.Should().Contain("its 2 members are not unpacked");
        allocated.Should().BeLessThan(48L * 1024 * 1024, "the shared array is read once");
    }

    [Fact]
    public void A_usage_application_of_many_categories_builds_its_key_in_linear_allocations()
    {
        // 50,000 categories: concatenating one string a category would copy some 10^10 characters.
        const int Count = 50_000;
        var categories = new StringBuilder();

        for (var i = 0; i < Count; i++)
        {
            _ = categories.Append("/a ");
        }

        using var document = Layers($"/AS [<< /Event /View /OCGs [4 0 R] /Category [{categories}] >>]");

        var allocated = Allocations.Least(() => Extract(document), out _);

        allocated.Should().BeLessThan(64L * 1024 * 1024);
    }

    [Fact]
    public void One_profile_many_documents_and_output_intents_name_is_decoded_once()
    {
        // Four parts of 300 intents each name one profile, written alike, that decodes to 4 MB: decoded once for each intent
        // it would take 4.8 GB, once for each document 16 MB.
        const int Intents = 300;
        var intents = new StringBuilder();

        for (var i = 0; i < Intents; i++)
        {
            _ = intents.Append(string.Create(CultureInfo.InvariantCulture, $"<< /Type /OutputIntent /S /GTS_PDFA1 /OutputConditionIdentifier (C{i}) /DestOutputProfile 5 0 R >> "));
        }

        var profile = Deflate(new byte[4 * 1024 * 1024]);
        using var first = Profiles($"[{intents}]", (5, profile));
        using var second = Profiles($"[{intents}]", (5, profile));
        using var third = Profiles($"[{intents}]", (5, profile));

        var allocated = Allocations.Least(() => Merge(first, second, third, first), out var written);

        allocated.Should().BeLessThan(14L * 1024 * 1024, "the encoding is decoded once for the operation");
        using var merged = new PdfReader().Open(written);
        merged.Catalog!.GetArray(PdfName.OutputIntents)!.Count.Should().Be(1, "every intent is of one subtype, and their profiles are equal");
    }

    [Fact]
    public void Many_distinct_profiles_of_a_document_are_decoded_within_its_bound()
    {
        // Forty profiles that each decode to a megabyte, in a document whose bound holds eight: the others are keyed as encoded,
        // and the guard is reported once.
        const int Count = 40;
        var objects = new (int, byte[])[Count];
        var intents = new StringBuilder();

        for (var i = 0; i < Count; i++)
        {
            objects[i] = (10 + i, Large(i));
            _ = intents.Append(string.Create(CultureInfo.InvariantCulture, $"<< /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier (C{i}) /DestOutputProfile {10 + i} 0 R >> "));
        }

        using var document = Profiles($"[{intents}]", objects);
        var profiles = new ProfileDecoding();

        for (var i = 0; i < Count; i++)
        {
            profiles.DigestOf(Stream(document, 10 + i)).HasValue.Should().Be(i < Fit, "profile {0}", i);
        }

        profiles.Decoded.Should().Be(Fit);
        profiles.Left(Guard(document)).Should().Be(0);
        var reported = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitProfileDecode).Which;
        reported.Message.Should().Be("The color profiles of a document decode past 8 MB in all: each profile left whose encoding was not decoded yet is compared as encoded, and an output intent that names one may conflict with an intent that names the same profile encoded otherwise. Raise PdfReaderLimits.MaxProfileDecodeLength to read past it.");
        reported.Position.Should().Be(Stream(document, 10 + Fit).Data.Position, "where the data of the first profile left lies");

        var allocated = Allocations.Least(() => Merge(document), out _);
        allocated.Should().BeLessThan(4L * 1024 * 1024, "a profile compressed with Flate alone is hashed as it decodes, never held whole");
    }

    [Fact]
    public void Each_document_has_a_bound_of_its_own()
    {
        var objects = new (int, byte[])[Fit + 1];

        for (var i = 0; i <= Fit; i++)
        {
            objects[i] = (10 + i, Large(i));
        }

        using var first = Profiles("[]", objects);
        using var second = Profiles("[]", objects);
        var profiles = new ProfileDecoding();

        for (var i = 0; i < Fit; i++)
        {
            profiles.DigestOf(Stream(first, 10 + i)).Should().NotBeNull();
        }

        profiles.DigestOf(Stream(first, 10 + Fit)).Should().BeNull("the first document's bound is spent");
        profiles.DigestOf(Stream(second, 10 + Fit)).Should().NotBeNull("the second's is not, and a verdict a bound gave is not remembered");
        profiles.Decoded.Should().Be(Fit + 1);
        profiles.Left(Guard(second)).Should().Be(Bound - ProfileLength);
    }

    [Fact]
    public void A_profile_past_what_one_stream_may_decode_to_is_keyed_as_encoded_charged_and_reported_once()
    {
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Deflate(new byte[ProfileLength + 1]));
        builder.Stream(6, "/N 3 /Filter /FlateDecode", Large(0));
        builder.Stream(7, "/N 3 /Filter [/FlateDecode /ASCIIHexDecode]", Deflate(Encoding.ASCII.GetBytes(Convert.ToHexString(new byte[ProfileLength]) + "00>")));
        using var document = new PdfReader(Options(PdfReaderLimits.Default with { MaxProfileDecodeLength = 4 * Bound, MaxDecodedStreamLength = ProfileLength })).Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().BeNull();
        profiles.Left(Guard(document)).Should().BeLessThanOrEqualTo((4 * Bound) - ProfileLength);
        profiles.DigestOf(Stream(document, 5)).Should().BeNull("a stream past what one stream may decode to stays past it");
        profiles.DigestOf(Stream(document, 6)).Should().NotBeNull("a profile of the bound's length decodes");
        profiles.DigestOf(Stream(document, 7)).Should().BeNull("filters the pipeline decodes are cut there too");
        profiles.Decoded.Should().Be(3, "a stream found past what one stream may decode to is not decoded again");

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitDecodedStream).Select(entry => entry.Message).Should().Equal(
            "A color profile decodes past 1 MB: it is compared as encoded, and an output intent that names it may conflict with an intent that names the same profile encoded otherwise. Raise PdfReaderLimits.MaxDecodedStreamLength to read past it.",
            "A color profile decodes past 1 MB: it is compared as encoded, and an output intent that names it may conflict with an intent that names the same profile encoded otherwise. Raise PdfReaderLimits.MaxDecodedStreamLength to read past it.");
    }

    [Fact]
    public void A_profile_past_both_bounds_where_they_are_equal_reports_what_one_stream_may_decode_to_once()
    {
        // The defaults give both bounds 256 MB: the profile is past what one stream may decode to, whatever the document's
        // bound would have left, and keying it again reports nothing more.
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Deflate(new byte[ProfileLength + 1]));
        using var document = new PdfReader(Options(PdfReaderLimits.Default with { MaxProfileDecodeLength = ProfileLength, MaxDecodedStreamLength = ProfileLength }))
            .Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().BeNull();
        profiles.DigestOf(Stream(document, 5)).Should().BeNull();

        profiles.Decoded.Should().Be(1);
        document.Diagnostics.Where(entry => entry.Code.Value.StartsWith("limit.", StringComparison.Ordinal)).Select(entry => entry.Code)
            .Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
    }

    [Fact]
    public void A_profile_the_stream_decoder_gives_up_on_decodes_whole_where_it_fits_the_bound()
    {
        // Its checksum lost: the stream decoder reaches the data's end and gives up, the pipeline decodes it again under the
        // same bound, and the larger of the two decodings is charged.
        var bytes = new byte[100_000];

        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((i * 7) % 251);
        }

        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Deflate(bytes)[..^4]);
        using var document = new PdfReader(Options(PdfReaderLimits.Default with { MaxProfileDecodeLength = 150_000 })).Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().Be(ObjectKey.From(SHA256.HashData(bytes)));

        profiles.Left(Guard(document)).Should().Be(150_000 - bytes.Length);
        document.Diagnostics.Should().NotContain(entry => entry.Code.Value.StartsWith("limit.", StringComparison.Ordinal));
    }

    [Fact]
    public void A_profile_whose_line_endings_a_transfer_converted_keys_as_the_reader_restores_it()
    {
        // Stored blocks keep their length: the stream decoder reaches the data's end with a checksum that disagrees, and the
        // reader undoes the conversion that broke it.
        var bytes = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("profile line\r\n", 400)));
        var data = Stored(bytes);
        data[data.AsSpan().IndexOf((byte)'\r')] = (byte)'\n';
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", data);
        builder.Stream(6, "/N 3", bytes);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().Be(profiles.DigestOf(Stream(document, 6)));
    }

    [Fact]
    public void A_profile_encoded_with_a_predictor_keys_as_its_bytes()
    {
        // PNG's Up predictor, rows of 16 bytes: the stream decoder, which knows no parameters, leaves it to the pipeline.
        const int Columns = 16;
        var bytes = new byte[Columns * 64];

        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(i * 13);
        }

        var predicted = new byte[bytes.Length + (bytes.Length / Columns)];

        for (var row = 0; row < bytes.Length / Columns; row++)
        {
            predicted[row * (Columns + 1)] = 2;

            for (var column = 0; column < Columns; column++)
            {
                var above = row == 0 ? 0 : bytes[((row - 1) * Columns) + column];
                predicted[(row * (Columns + 1)) + 1 + column] = (byte)(bytes[(row * Columns) + column] - above);
            }
        }

        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 16 >>", Deflate(predicted));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        new ProfileDecoding().DigestOf(Stream(document, 5)).Should().Be(ObjectKey.From(SHA256.HashData(bytes)));
    }

    [Fact]
    public void A_profile_past_a_bound_throws_where_the_document_asks()
    {
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Large(0));
        builder.Stream(6, "/N 3 /Filter /FlateDecode", Deflate(new byte[ProfileLength + 1]));
        var limits = PdfReaderLimits.Default with { MaxProfileDecodeLength = ProfileLength + 1024, MaxDecodedStreamLength = ProfileLength };
        using var document = new PdfReader(Options(limits) with { ThrowOnLimit = true }).Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        FluentActions.Invoking(() => profiles.DigestOf(Stream(document, 6))).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxDecodedStreamLength));
        FluentActions.Invoking(() => profiles.DigestOf(Stream(document, 5))).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxProfileDecodeLength));
    }

    [Fact]
    public void An_encoding_met_again_is_decoded_once_and_another_encoding_of_the_profile_keys_alike()
    {
        var bytes = new byte[1024];
        bytes[7] = 7;
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Deflate(bytes));
        builder.Stream(6, "/N 3 /Filter /FlateDecode", Deflate(bytes));
        builder.Stream(7, "/N 3", bytes);
        builder.Stream(8, "/N 3 /Filter /FlateDecode /DecodeParms << /Predictor 1 >>", Deflate(bytes));
        builder.Stream(9, "/N 3 /Filter /FlateDecode", Deflate(new byte[1024]));
        builder.Stream(10, "/N 3 /Filter [/FlateDecode]", Deflate(bytes));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        var digest = profiles.DigestOf(Stream(document, 5));
        profiles.DigestOf(Stream(document, 6)).Should().Be(digest);
        profiles.Decoded.Should().Be(1, "object 6 is written as object 5 is");
        profiles.DigestOf(Stream(document, 7)).Should().Be(digest);
        profiles.Decoded.Should().Be(1, "a profile with no filter is hashed as it is");
        profiles.DigestOf(Stream(document, 8)).Should().Be(digest);
        profiles.DigestOf(Stream(document, 10)).Should().Be(digest);
        profiles.Decoded.Should().Be(3, "other parameters, or a filter written as an array, are another encoding");
        profiles.DigestOf(Stream(document, 9)).Should().NotBe(digest);
        profiles.Left(Guard(document)).Should().Be(PdfReaderLimits.Default.MaxProfileDecodeLength - (4 * 1024), "a profile with no filter produces nothing to charge");
    }

    [Theory]
    [InlineData("raw deflate")]
    [InlineData("damaged")]
    [InlineData("checksum wrong")]
    [InlineData("checksum cut")]
    [InlineData("run out")]
    [InlineData("one byte")]
    [InlineData("header check wrong")]
    public void Flate_data_the_stream_decoder_does_not_take_whole_is_decoded_as_reading_it_would(string shape)
    {
        // What the reader repairs keys as the reader reads it: the digest is the one of the bytes the pipeline decodes to.
        var bytes = new byte[100_000];

        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((i * 7) % 251);
        }

        var zlib = Deflate(bytes);
        var data = shape switch
        {
            "raw deflate" => zlib[2..^4],
            "damaged" => [.. zlib[..(zlib.Length / 2)], 0xFF, 0xFF, 0xFF, 0xFF, .. zlib[(zlib.Length / 2)..]],
            "checksum wrong" => [.. zlib[..^1], (byte)(zlib[^1] ^ 0xFF)],
            "checksum cut" => zlib[..^2],
            "run out" => zlib[..^40],
            "header check wrong" => [zlib[0], (byte)(zlib[1] ^ 1), .. zlib[2..]],
            _ => zlib[..1],
        };
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", data);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var stream = Stream(document, 5);
        var decoded = PdfFilterPipeline.DecodeWithin(stream, int.MaxValue, out var leftEncoded, out var cut, out var undecoded, out _);
        var profiles = new ProfileDecoding();

        var digest = profiles.DigestOf(stream);

        if (leftEncoded || cut || undecoded)
        {
            digest.Should().BeNull();
        }
        else
        {
            digest.Should().Be(ObjectKey.From(SHA256.HashData(decoded.Span)));
        }
    }

    [Fact]
    public void A_profile_whose_checksum_ends_in_another_piece_is_hashed_as_it_decodes()
    {
        // Stored deflate blocks that end two bytes before the first piece the data is read in does: the checksum runs into the
        // next.
        var bytes = new byte[(64 * 1024) - 14];
        bytes[0] = 1;
        var data = Stored(bytes);
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", data);
        builder.Stream(6, "/N 3", bytes);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().Be(profiles.DigestOf(Stream(document, 6)));
    }

    [Fact]
    public void A_profile_whose_checksum_ends_in_another_piece_is_compared_there_too()
    {
        // Stored blocks whose checksum's first byte ends the first piece: a carriage return turned into a line feed near the
        // data's end leaves that byte as it was, and the next piece's bytes disagree. The reader undoes the conversion.
        var bytes = new byte[(64 * 1024) - 13];
        bytes[^10] = (byte)'\r';
        bytes[^9] = (byte)'\n';
        var data = Stored(bytes);
        data[data.AsSpan().IndexOf((byte)'\r')] = (byte)'\n';
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", data);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        data.Length.Should().Be((64 * 1024) + 3, "the checksum's first byte is the first piece's last");
        new ProfileDecoding().DigestOf(Stream(document, 5)).Should().Be(ObjectKey.From(SHA256.HashData(bytes)));
    }

    [Fact]
    public void A_profile_whose_checksum_runs_out_is_read_again_as_reading_it_would()
    {
        // Its checksum cut after two bytes that agree, and the data past what a read holds: the stream decoder read it whole,
        // and gives up on the checksum; the pipeline's read is the reader's, cut and reported.
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Deflate(new byte[1000])[..^2]);
        using var document = new PdfReader(Options(PdfReaderLimits.Default with { MaxStreamLength = 8 })).Open(builder.BuildClassic(rootNumber: 1));

        new ProfileDecoding().DigestOf(Stream(document, 5)).Should().BeNull();
        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.LimitStreamLength);
    }

    [Fact]
    public void A_profile_read_where_the_document_throws_at_a_guard_is_keyed_as_encoded()
    {
        // The pipeline's read reaches MaxStreamLength, which throws: the profile is keyed as encoded, the copy needing no guard.
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /ASCIIHexDecode", Encoding.ASCII.GetBytes(Convert.ToHexString(new byte[300]) + ">"));
        using var document = new PdfReader(Options(PdfReaderLimits.Default with { MaxStreamLength = 100 }) with { ThrowOnLimit = true })
            .Open(builder.BuildClassic(rootNumber: 1));

        new ProfileDecoding().DigestOf(Stream(document, 5)).Should().BeNull();
    }

    [Fact]
    public void Output_a_decoder_holds_when_its_input_runs_out_is_counted_against_the_bound()
    {
        // The data's last byte holds its last match's distance: the decoder takes every byte while 255 bytes of the match are
        // still to come, which push it past what one stream may decode to.
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", HeldAtTheEnd());
        using var document = new PdfReader(Options(PdfReaderLimits.Default with { MaxDecodedStreamLength = 65_536, MaxProfileDecodeLength = 66_791 }))
            .Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().BeNull();
        profiles.Left(Guard(document)).Should().Be(1000, "the 65,791 bytes it decodes to are charged");
    }

    [Fact]
    public void A_profile_whose_end_a_guard_hides_is_keyed_as_encoded()
    {
        // Its /Length in an object a guard cut: whether the end-of-line before endstream is the data's only that length says.
        var data = Deflate(new byte[1000]);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, new string(' ', 2000) + data.Length.ToString(CultureInfo.InvariantCulture)),
            [4] = file.Position,
        };
        file.Raw($"4 0 obj\n<< /N 3 /Length 20 0 R /Filter /FlateDecode >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream\nendobj\n");
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        using var document = new PdfReader(Options(PdfReaderLimits.Default with { MaxObjectLength = 1024 })).Open(file.Bytes);
        var stream = Stream(document, 4);

        stream.Data.EndHidden.Should().BeTrue();
        new ProfileDecoding().DigestOf(stream).Should().BeNull();
    }

    [Fact]
    public void A_profile_past_what_a_read_holds_is_hashed_whole_as_it_streams_and_cut_where_the_pipeline_reads_it()
    {
        // MaxStreamLength bounds what a read holds in one piece: hashed a piece at a time, as a copy writes it, a profile is read
        // whole; the pipeline's read is cut, which the reader reports, and no bound of the profiles' is reached.
        var bytes = new byte[300];
        new Random(1030).NextBytes(bytes);
        var builder = Builder("[]");
        builder.Stream(5, "/N 3", bytes);
        builder.Stream(6, "/N 3 /Filter /FlateDecode", Deflate(bytes));
        builder.Stream(7, "/N 3 /Filter /ASCIIHexDecode", Encoding.ASCII.GetBytes(Convert.ToHexString(bytes) + ">"));
        builder.Stream(8, "/N 3 /Filter /FlateDecode", [.. Deflate(bytes)[..^1], (byte)(Deflate(bytes)[^1] ^ 0xFF)]);
        var file = builder.BuildClassic(rootNumber: 1);
        using var document = new PdfReader(Options(PdfReaderLimits.Default with { MaxStreamLength = 100 })).Open(file);
        using var whole = new PdfReader().Open(file);
        var profiles = new ProfileDecoding();
        var digest = ObjectKey.From(SHA256.HashData(bytes));

        Deflate(bytes).Length.Should().BeGreaterThan(100, "the Flate data is past what a read holds too");
        profiles.DigestOf(Stream(document, 5)).Should().Be(digest);
        profiles.DigestOf(Stream(document, 6)).Should().Be(digest);
        profiles.DigestOf(Stream(document, 7)).Should().BeNull();
        profiles.DigestOf(Stream(document, 7)).Should().BeNull();
        profiles.Decoded.Should().Be(2, "data known to be cut is not decoded again");
        profiles.DigestOf(Stream(whole, 7)).Should().Be(digest, "a verdict cut data gave is not remembered for a document that reads it whole");

        // Its checksum wrong, the stream decoder gives up on data it read whole; the pipeline's read is cut short. The larger
        // of the two decodings is charged.
        var left = profiles.Left(Guard(document));
        profiles.DigestOf(Stream(document, 8)).Should().BeNull();
        profiles.Left(Guard(document)).Should().Be(left - bytes.Length);

        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.LimitStreamLength);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitDecodedStream || entry.Code == PdfDiagnosticCode.LimitProfileDecode);
    }

    [Fact]
    public void An_encoding_met_before_keeps_its_digest_once_the_bound_is_spent()
    {
        var objects = new (int, byte[])[Fit + 1];

        for (var i = 0; i < Fit; i++)
        {
            objects[i] = (10 + i, Large(i));
        }

        objects[Fit] = (5, Deflate(new byte[1]));
        using var document = Profiles("[]", objects);
        var profiles = new ProfileDecoding();
        var first = profiles.DigestOf(Stream(document, 10));

        for (var i = 1; i < Fit; i++)
        {
            profiles.DigestOf(Stream(document, 10 + i)).Should().NotBeNull();
        }

        profiles.DigestOf(Stream(document, 5)).Should().BeNull("nothing is left");
        profiles.DigestOf(Stream(document, 10)).Should().Be(first, "its encoding was decoded already");
        profiles.Decoded.Should().Be(Fit);
    }

    [Fact]
    public void A_profile_past_what_the_bound_has_left_is_keyed_as_encoded()
    {
        // A kilobyte decoded first, then seven profiles of a megabyte: the eighth would take more than is left.
        var objects = new (int, byte[])[Fit + 1];

        for (var i = 0; i < Fit; i++)
        {
            objects[i] = (10 + i, Large(i));
        }

        objects[Fit] = (5, Deflate(new byte[1024]));
        using var document = Profiles("[]", objects);
        var profiles = new ProfileDecoding();
        profiles.DigestOf(Stream(document, 5)).Should().NotBeNull();

        for (var i = 1; i < Fit; i++)
        {
            profiles.DigestOf(Stream(document, 10 + i)).Should().NotBeNull();
        }

        profiles.DigestOf(Stream(document, 10)).Should().BeNull("only the bound's rest may be decoded");
        profiles.Left(Guard(document)).Should().BeLessThan(0, "what a decoding took past the rest is charged");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitProfileDecode);
    }

    [Fact]
    public void Every_filter_s_output_is_charged_to_the_bound()
    {
        // The first filter inflates to a small zlib stream and megabytes of padding, which the second stops before: what the
        // last filter gives is tiny, what the decoding did is not.
        var inner = Deflate(new byte[16]);
        var padded = new byte[inner.Length + (4 * 1024 * 1024)];
        inner.CopyTo(padded, 0);
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter [/FlateDecode /FlateDecode]", Deflate(padded));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        _ = profiles.DigestOf(Stream(document, 5));

        profiles.Left(Guard(document)).Should().BeLessThanOrEqualTo(PdfReaderLimits.Default.MaxProfileDecodeLength - padded.Length);
    }

    [Fact]
    public void Unbounded_bounds_no_document_s_profiles()
    {
        using var document = new PdfReader(Options(PdfReaderLimits.Unbounded)).Open(Builder("[]").BuildClassic(rootNumber: 1));

        new ProfileDecoding().Left(Guard(document)).Should().Be(long.MaxValue);
    }

    [Fact]
    public void An_encoding_whose_parameters_a_description_cannot_hold_is_keyed_as_encoded_undecoded()
    {
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode /DecodeParms << /A << /B << /C << /D << /E 1 >> >> >> >> >>", Deflate(new byte[64]));
        builder.Stream(6, "/N 3 /Filter /FlateDecode /DecodeParms << /A << /B << /C << /D 1 >> >> >> >>", Deflate(new byte[64]));
        builder.Stream(7, "/N 3 /Filter /FlateDecode /DecodeParms [1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 21 22 23 24 25 26 27 28 29 30 31 32 33 34 35 36 37 38 39 40 41 42 43 44 45 46 47 48 49 50 51 52 53 54 55 56 57 58 59 60 61 62 63 64 65]", Deflate(new byte[64]));
        builder.Stream(8, "/N 3 /Filter /FlateDecode /DecodeParms << /K0 [1 2 3 4 5] /K1 [1 2 3 4 5] /K2 [1 2 3 4 5] /K3 [1 2 3 4 5] /K4 [1 2 3 4 5] /K5 [1 2 3 4 5] /K6 [1 2 3 4 5] /K7 [1 2 3 4 5] /K8 [1 2 3 4 5] /K9 [1 2 3 4 5] /K10 [1 2 3 4 5] /K11 [1 2 3 4 5] /K12 [1 2 3 4 5] /K13 [1 2 3 4 5] /K14 [1 2 3 4 5] /K15 [1 2 3 4 5] /K16 [1 2 3 4 5] /K17 [1 2 3 4 5] /K18 [1 2 3 4 5] /K19 [1 2 3 4 5] /K20 [1 2 3 4 5] /K21 [1 2 3 4 5] /K22 [1 2 3 4 5] /K23 [1 2 3 4 5] /K24 [1 2 3 4 5] /K25 [1 2 3 4 5] /K26 [1 2 3 4 5] /K27 [1 2 3 4 5] /K28 [1 2 3 4 5] /K29 [1 2 3 4 5] /K30 [1 2 3 4 5] /K31 [1 2 3 4 5] /K32 [1 2 3 4 5] /K33 [1 2 3 4 5] /K34 [1 2 3 4 5] /K35 [1 2 3 4 5] /K36 [1 2 3 4 5] /K37 [1 2 3 4 5] /K38 [1 2 3 4 5] /K39 [1 2 3 4 5] /K40 [1 2 3 4 5] /K41 [1 2 3 4 5] /K42 [1 2 3 4 5] /K43 [1 2 3 4 5] /K44 [1 2 3 4 5] /K45 [1 2 3 4 5] /K46 [1 2 3 4 5] /K47 [1 2 3 4 5] /K48 [1 2 3 4 5] /K49 [1 2 3 4 5] /K50 [1 2 3 4 5] /K51 [1 2 3 4 5] /K52 [1 2 3 4 5] /K53 [1 2 3 4 5] /K54 [1 2 3 4 5] /K55 [1 2 3 4 5] /K56 [1 2 3 4 5] /K57 [1 2 3 4 5] /K58 [1 2 3 4 5] /K59 [1 2 3 4 5] >>", Deflate(new byte[64]));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().BeNull("parameters past the depth are not described");
        profiles.DigestOf(Stream(document, 7)).Should().BeNull("an array past the width is not described");
        profiles.DigestOf(Stream(document, 8)).Should().BeNull("parameters of more values than a description holds are not described");
        profiles.Decoded.Should().Be(0);
        var digest = profiles.DigestOf(Stream(document, 6));
        digest.Should().NotBeNull("parameters at the depth are described");
        profiles.DigestOf(Stream(document, 6)).Should().Be(digest);
        profiles.Decoded.Should().Be(1);
    }

    [Theory]
    [InlineData(988, true)]
    [InlineData(989, false)]
    public void A_description_holds_1024_at_most(int length, bool described)
    {
        // Eight for each value and the text of each name and string: /FlateDecode (8 + 11), the dictionary (8), its key and its
        // value — /S (1) and a string (8 + length), or a name one longer and an integer (8).
        var builder = Builder("[]");
        builder.WithObject(7, $"({new string('s', length)})");
        builder.Stream(5, "/N 3 /Filter /FlateDecode /DecodeParms << /S 7 0 R >>", Deflate(new byte[64]));
        builder.Stream(6, $"/N 3 /Filter /FlateDecode /DecodeParms << /{new string('n', length + 1)} 1 >>", Deflate(new byte[64]));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).HasValue.Should().Be(described, "a string");
        profiles.DigestOf(Stream(document, 6)).HasValue.Should().Be(described, "a name");
    }

    [Fact]
    public void A_shared_container_counts_against_a_description_each_time_it_is_reached()
    {
        // Object 7 holds 31 integers, 256 a description: four paths to it exceed 1024 where three do not.
        var builder = Builder("[]");
        builder.WithObject(7, $"[{string.Join(' ', Enumerable.Repeat(1, 31))}]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode /DecodeParms [7 0 R 7 0 R 7 0 R]", Deflate(new byte[64]));
        builder.Stream(6, "/N 3 /Filter /FlateDecode /DecodeParms [7 0 R 7 0 R 7 0 R 7 0 R]", Deflate(new byte[64]));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().NotBeNull();
        profiles.DigestOf(Stream(document, 6)).Should().BeNull();
    }

    [Fact]
    public void Parameters_that_differ_in_any_value_are_another_encoding()
    {
        var parameters = new[]
        {
            "/A 1.5 /B true /C (s) /D null /E /N /F 7 0 R",
            "/A 1.25 /B true /C (s) /D null /E /N /F 7 0 R",
            "/A 1.5 /B false /C (s) /D null /E /N /F 7 0 R",
            "/A 1.5 /B true /C (t) /D null /E /N /F 7 0 R",
            "/A 1.5 /B true /C (s) /D 0 /E /N /F 7 0 R",
            "/A 1.5 /B true /C (s) /D null /E /M /F 7 0 R",
            "/A 1.5 /B true /C (s) /D null /E /N /F 8 0 R",
        };
        var builder = Builder("[]");
        builder.WithObject(7, "[1 2]");
        builder.WithObject(8, "[1 3]");

        for (var i = 0; i < parameters.Length; i++)
        {
            builder.Stream(10 + i, $"/N 3 /Filter /FlateDecode /DecodeParms << {parameters[i]} >>", Deflate(new byte[64]));
            builder.Stream(20 + i, $"/N 3 /Filter /FlateDecode /DecodeParms << {parameters[i]} >>", Deflate(new byte[64]));
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        for (var i = 0; i < parameters.Length; i++)
        {
            profiles.DigestOf(Stream(document, 10 + i)).Should().NotBeNull();
            profiles.DigestOf(Stream(document, 20 + i)).Should().NotBeNull();
            profiles.Decoded.Should().Be(i + 1, "parameters {0} are an encoding of their own, met twice", i);
        }
    }

    [Fact]
    public void Keys_past_the_budget_are_neither_sorted_nor_hashed()
    {
        // Two keys of 100,000 characters: the dictionary is refused on their lengths, before a byte of either is hashed.
        var builder = Builder("[]");
        builder.Stream(5, $"/N 3 /Filter /FlateDecode /DecodeParms << /{new string('a', 100_000)} 1 /{new string('b', 100_000)} 2 >>", Deflate(new byte[64]));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var stream = Stream(document, 5);
        var profiles = new ProfileDecoding();
        _ = profiles.DigestOf(stream);

        var allocated = Allocations.Least(() => profiles.DigestOf(stream), out var digest);

        digest.Should().BeNull();
        allocated.Should().BeLessThan(32 * 1024);
    }

    [Fact]
    public void A_stream_that_is_no_profile_is_neither_decoded_nor_remembered()
    {
        var builder = Builder("[]");
        builder.Stream(5, "/N 3 /Subtype /Image", new byte[4]);
        builder.Stream(6, "/N 3 /Type /XObject /Filter /FlateDecode", Deflate(new byte[4]));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().BeNull();
        profiles.DigestOf(Stream(document, 6)).Should().BeNull();
        profiles.Decoded.Should().Be(0);
    }

    [Fact]
    public void A_profile_with_no_filter_is_hashed_whatever_its_length()
    {
        // Past the megabyte a profile's encoded data was once bounded by (#1030).
        var bytes = new byte[(1024 * 1024) + 1];
        bytes[^1] = 1;
        var builder = Builder("[]");
        builder.Stream(5, "/N 3", bytes);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var profiles = new ProfileDecoding();

        profiles.DigestOf(Stream(document, 5)).Should().Be(ObjectKey.From(SHA256.HashData(bytes)));
        profiles.Decoded.Should().Be(0);
    }

    /// <summary>What the profiles of the documents <see cref="Profiles"/> builds may decode to: 8 MB.</summary>
    private const int Bound = 8 * 1024 * 1024;

    /// <summary>What a profile <see cref="Large"/> gives decodes to: 1 MB.</summary>
    private const int ProfileLength = 1024 * 1024;

    /// <summary>How many profiles <see cref="Large"/> gives a document's bound decodes.</summary>
    private const int Fit = Bound / ProfileLength;

    /// <summary>A profile that decodes to <see cref="ProfileLength"/> bytes, its first byte <paramref name="mark"/>: one encoding for each mark.</summary>
    private static byte[] Large(int mark)
    {
        var bytes = new byte[ProfileLength];
        bytes[0] = (byte)mark;
        return Deflate(bytes);
    }

    /// <summary>Zlib data that stores <paramref name="bytes"/> in blocks of 32 KB at most, uncompressed, with its checksum.</summary>
    private static byte[] Stored(byte[] bytes)
    {
        using var output = new MemoryStream();
        output.Write([0x78, 0x01]);

        for (var start = 0; start < bytes.Length; start += 32 * 1024)
        {
            var length = Math.Min(32 * 1024, bytes.Length - start);
            output.WriteByte(start + length == bytes.Length ? (byte)1 : (byte)0);
            output.Write([(byte)length, (byte)(length >> 8), (byte)~length, (byte)(~length >> 8)]);
            output.Write(bytes, start, length);
        }

        var adler = Adler32.Update(Adler32.Initial, bytes);
        output.Write([(byte)(adler >> 24), (byte)(adler >> 16), (byte)(adler >> 8), (byte)adler]);
        return output.ToArray();
    }

    /// <summary>
    /// Zlib data of one fixed-Huffman block that gives a zero, then 255 matches of 258 bytes at distance 1 — 65,791 bytes —,
    /// and stops there, with no end of block and no checksum: its last byte holds the last match's distance.
    /// </summary>
    private static byte[] HeldAtTheEnd()
    {
        var output = new List<byte> { 0x78, 0x9C };
        var buffer = 0;
        var used = 0;
        Bits(1, 1);
        Bits(1, 2);
        Code(0x30, 8);

        for (var i = 0; i < 255; i++)
        {
            Code(0xC5, 8);
            Code(0, 5);
        }

        if (used > 0)
        {
            output.Add((byte)buffer);
        }

        return [.. output];

        // Header fields go least significant bit first, Huffman codes most significant bit first.
        void Bits(int value, int length)
        {
            for (var i = 0; i < length; i++)
            {
                Bit((value >> i) & 1);
            }
        }

        void Code(int value, int length)
        {
            for (var i = length - 1; i >= 0; i--)
            {
                Bit((value >> i) & 1);
            }
        }

        void Bit(int bit)
        {
            buffer |= bit << used;

            if (++used == 8)
            {
                output.Add((byte)buffer);
                (buffer, used) = (0, 0);
            }
        }
    }

    private static PdfReaderOptions Options(PdfReaderLimits limits) => new() { Limits = limits };

    private static PdfLimitGuard Guard(PdfDocument document) => document.Reader.Guard;

    private static PdfStream Stream(PdfDocument document, int number) => (PdfStream)document.GetObject(new PdfObjectId(number))!;

    /// <summary>A layer configuration's intent array of many names, timed alone: each name is tested once against a set.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class Intents
    {
        [Fact]
        public void An_intent_array_four_times_longer_costs_about_four_times_more()
        {
            var shorter = Measure(Count / 4);
            var longer = Measure(Count);

            longer.Should().BeLessThan((8 * shorter) + TimeSpan.FromMilliseconds(250), "a list's search would make it sixteen times");
        }

        private const int Count = 200_000;

        private static TimeSpan Measure(int count)
        {
            var names = new StringBuilder();

            for (var i = 0; i < count; i++)
            {
                _ = names.Append(string.Create(CultureInfo.InvariantCulture, $"/i{i} "));
            }

            using var document = Layers($"/Intent [{names}]");

            var started = ThreadCpuTime.Used;
            _ = Extract(document);
            return ThreadCpuTime.Used - started;
        }
    }

    /// <summary>A one-page portfolio whose embedded-files tree is object 4, with <paramref name="objects"/>.</summary>
    private static PdfDocument Portfolio(params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles 4 0 R >> >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);

        foreach (var (number, body) in objects)
        {
            builder.WithObject(number, body);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>A one-page document of one layer, object 4, whose default configuration holds <paramref name="entries"/>.</summary>
    private static PdfDocument Layers(string entries)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R] /D << /Order [4 0 R] {entries} >> >> >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /L 4 0 R >> >> >>");
        builder.WithObject(4, "<< /Type /OCG /Name (Layer) >>");
        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>A one-page document whose output intents are <paramref name="intents"/>, with the profile streams given.</summary>
    private static PdfDocument Profiles(string intents, params (int Number, byte[] Data)[] profiles)
    {
        var builder = Builder(intents);

        foreach (var (number, data) in profiles)
        {
            builder.Stream(number, "/N 3 /Filter /FlateDecode", data);
        }

        return new PdfReader(Options(PdfReaderLimits.Default with { MaxProfileDecodeLength = Bound })).Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>A builder of a one-page document whose output intents are <paramref name="intents"/>.</summary>
    private static TestPdfBuilder Builder(string intents)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OutputIntents {intents} >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);
        return builder;
    }

    private static byte[] Deflate(byte[] bytes)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(bytes);
        }

        return output.ToArray();
    }

    private static IReadOnlyList<PdfOperationEntry> Extract(PdfDocument document) =>
        document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report.Entries;

    private static byte[] Merge(params PdfDocument[] documents)
    {
        var parts = new PageAssemblyWriter.Part[documents.Length];

        for (var i = 0; i < documents.Length; i++)
        {
            parts[i] = new(documents[i], [0]);
        }

        var output = new MemoryStream();
        _ = PageAssemblyWriter.Write(parts, output, null, default);
        return output.ToArray();
    }
}
