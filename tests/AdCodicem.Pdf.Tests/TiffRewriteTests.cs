using System.IO.Compression;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;
using static AdCodicem.Pdf.TestSupport.TiffFile;
using Field = (int Tag, int Type, long[] Values);

namespace AdCodicem.Pdf.Tests;

/// <summary>#1119: the data of a TIFF file PDF has no filter for as it is, given otherwise without a sample changed.</summary>
public class TiffRewriteTests
{
    private const int
        Width = 256, Height = 257, Bits = 258, Compression = 259, Photometric = 262, FillOrder = 266, StripOffsets = 273, Samples = 277,
        RowsPerStrip = 278, StripByteCounts = 279, XResolution = 282, YResolution = 283, T4Options = 292, Predictor = 317, ColorMap = 320;

    private static readonly PdfImagePageOptions Refusing = new() { AllowLosslessRewrites = false };

    /// <summary>A frame of 3 by 2, at 36 dots an inch, in one strip of <paramref name="data"/>.</summary>
    private static byte[] One(byte[] data, bool little, params Field[] over)
    {
        var file = new TiffFile(little);
        var fields = new List<Field> { Shorts(Width, 3), Shorts(Height, 2), Shorts(Photometric, 1), Longs(StripOffsets, file.Put(data)), Longs(StripByteCounts, data.Length), Fraction(XResolution, 36), Fraction(YResolution, 36) };
        _ = fields.RemoveAll(field => over.Any(other => other.Tag == field.Tag));
        return file.Directory([.. fields.Concat(over).OrderBy(field => field.Tag)]).ToArray();
    }

    private static byte[] Reversed(params byte[] bytes)
    {
        var reversed = bytes.ToArray();
        BitReversedStream.Reverse(reversed);
        return reversed;
    }

    private static byte[] Little(params ushort[] samples) => [.. samples.SelectMany(sample => (byte[])[(byte)sample, (byte)(sample >> 8)])];

    private static byte[] Big(params ushort[] samples) => [.. samples.SelectMany(sample => (byte[])[(byte)(sample >> 8), (byte)sample])];

    private static byte[] Coded(int compression, byte[] data)
    {
        if (compression is 1 or 5)
        {
            return compression == 1 ? data : FilterDamageTests.LzwEncode(data);
        }

        var output = new MemoryStream();

        using (var flate = new ZLibStream(output, CompressionLevel.Optimal))
        {
            flate.Write(data);
        }

        return output.ToArray();
    }

    [Theory]
    [InlineData(1, 0, new byte[] { 0b1010_0000, 0b0100_0000 }, "/DeviceGray", "[1 0 ]")]
    [InlineData(8, 1, new byte[] { 1, 2, 3, 4, 5, 6 }, "/DeviceGray", null)]
    public void Samples_that_are_not_compressed_are_compressed_and_said(int bits, int photometric, byte[] data, string space, string? decode)
    {
        using var made = ImagePage.Of(One([.. data, 9, 9], false, Shorts(Bits, bits), Shorts(Photometric, photometric)));

        made.Image.Decode().ToArray().Should().Equal(data, "what follows the last row is none of the image");
        (made["Filter"], made["ColorSpace"], made["BitsPerComponent"], made["Decode"]?.Replace("[ ", "[", StringComparison.Ordinal)).Should().Be(("/FlateDecode", space, $"{bits}", decode?.Replace(" ]", "]", StringComparison.Ordinal)));
        made.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ImageRewritten);
    }

    public static MatrixTheoryData<int, bool, bool> WideSamples() => new([1, 5, 8, 32946], [false, true], [false, true]);

    [Fact]
    public void Colors_and_palettes_that_are_not_compressed_keep_what_they_are()
    {
        byte[] colors = [.. Enumerable.Range(1, 18).Select(value => (byte)value)];
        using var rgb = ImagePage.Of(One(colors, false, Shorts(Bits, 8, 8, 8), Shorts(Samples, 3), Shorts(Photometric, 2)));
        using var palette = ImagePage.Of(One([0b0110_0000, 0b1000_0000], false, Shorts(Photometric, 3), Shorts(ColorMap, 0, 65535, 0, 0, 0, 256)));

        rgb.Image.Decode().ToArray().Should().Equal(colors);
        (rgb["ColorSpace"], rgb["Filter"]).Should().Be(("/DeviceRGB", "/FlateDecode"));
        palette.Image.Decode().ToArray().Should().Equal(0b0110_0000, 0b1000_0000);
        ImagePage.Written(palette.Image.Dictionary.Get(PdfName.Get("ColorSpace"))).Should().Contain("/Indexed");
    }

    [Theory]
    [InlineData(6, 2, false)]
    [InlineData(5, 1, true)]
    [InlineData(3, 1, true)]
    public void Rows_that_are_not_compressed_are_those_the_file_holds_whole(int held, int rows, bool said)
    {
        using var made = ImagePage.Of(One([.. Enumerable.Range(1, held).Select(value => (byte)value)], false, Shorts(Bits, 8)));

        made["Height"].Should().Be($"{rows}");
        made.Image.Decode().Length.Should().Be(rows * 3);
        made.Codes.Contains(PdfOperationCode.ImageDataTruncated).Should().Be(said);

        // The rows held stand at the top, the rest of the page blank.
        made.Page.MediaBox.Height.Should().Be(4);
        ImagePage.Content(made.Page).Should().Contain(rows == 2 ? " 0 0 cm" : " 0 2 cm");
    }

    [Fact]
    public void Less_than_a_row_that_is_not_compressed_is_a_strip_missing() =>
        FluentActions.Invoking(() => ImagePage.Of(One([1, 2], false, Shorts(Bits, 8)))).Should().Throw<PdfImageException>().Which.Fault.Should().Be(PdfImageFault.Damaged);

    [Theory]
    [MemberData(nameof(WideSamples))]
    public void Samples_of_two_bytes_in_the_other_order_are_put_in_that_of_pdf(int compression, bool differenced, bool reversed)
    {
        differenced &= compression != 1;
        ushort[] samples = [0x0102, 0xFFFE, 0x0001, 0x8000, 0x7FFF, 0x1234];
        ushort[] stored = differenced ? [0x0102, 0xFFFE - 0x0102, 0x0003, 0x8000, 0xFFFF, unchecked((ushort)(0x1234 - 0x7FFF))] : samples;
        var data = Coded(compression, Little(stored));

        using var made = ImagePage.Of(One(
            reversed ? Reversed(data) : data, true, Shorts(Bits, 16), Shorts(Compression, compression), Shorts(Predictor, differenced ? 2 : 1), Shorts(FillOrder, reversed ? 2 : 1)));

        made.Image.Decode().ToArray().Should().Equal(Big(samples));
        (made["Filter"], made["BitsPerComponent"], made["Width"], made["Height"]).Should().Be(("/FlateDecode", "16", "3", "2"));
        made["DecodeParms"].Should().Contain("/Predictor 15").And.Contain("/Columns 3");
        made.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ImageRewritten);
    }

    [Fact]
    public void Differences_are_those_of_a_color_and_start_again_with_each_row()
    {
        ushort[] samples = [1, 2, 3, 11, 22, 33, 5, 5, 5, 100, 200, 300, 101, 202, 303, 1, 1, 1];
        var stored = samples.Select((sample, i) => i % 9 < 3 ? sample : (ushort)(sample - samples[i - 3])).ToArray();

        using var made = ImagePage.Of(One(Coded(5, Little(stored)), true, Shorts(Bits, 16, 16, 16), Shorts(Samples, 3), Shorts(Photometric, 2), Shorts(Compression, 5), Shorts(Predictor, 2)));

        made.Image.Decode().ToArray().Should().Equal(Big(samples));
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(8, true)]
    [InlineData(5, false)]
    public void Samples_whose_data_is_damaged_go_on_as_zeros(int compression, bool garbled)
    {
        // Enough to decode in several goes, and cut or broken halfway: noise, which the coding leaves as long as it is.
        var random = new Random(5);
        var samples = Enumerable.Range(0, 60_000).Select(_ => (ushort)random.Next(65536)).ToArray();
        var data = Coded(compression, Little(samples));
        data = garbled ? [.. data[..(data.Length / 2)], .. Enumerable.Repeat((byte)0xFF, 40)] : data[..(data.Length / 2)];

        using var made = ImagePage.Of(One(data, true, Shorts(Width, 300), Shorts(Height, 200), Shorts(Bits, 16), Shorts(Compression, compression)));

        made.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ImageDataTruncated).Which.Message.Should().Contain("1 strip or tile is cut short, damaged or missing");
        var decoded = made.Image.Decode().ToArray();
        decoded.Should().HaveCount(120_000);

        // All that decodes before the damage is there: a hundred bytes at most are lost to the coding of the noise.
        var kept = decoded.AsSpan().CommonPrefixLength(Big(samples));
        kept.Should().BeGreaterThan(Decodable(compression, data) - 100);
        decoded.AsSpan(kept + 1000).ContainsAnyExcept((byte)0).Should().BeFalse();
    }

    [Fact]
    public void Samples_whose_checksum_is_wrong_are_all_there()
    {
        var samples = Enumerable.Range(0, 6000).Select(value => (ushort)(value * 31)).ToArray();
        var data = Coded(8, Little(samples));
        data[^1] ^= 1;

        using var made = ImagePage.Of(One(data, true, Shorts(Width, 100), Shorts(Height, 60), Shorts(Bits, 16), Shorts(Compression, 8)));

        made.Image.Decode().ToArray().Should().Equal(Big(samples));
        made.Codes.Should().NotContain(PdfOperationCode.ImageDataTruncated);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    public void Samples_two_bytes_short_are_said_and_those_past_the_last_row_are_not(int compression)
    {
        ushort[] samples = [1, 2, 3, 4, 5, 6];
        PdfOperationCode[] Codes(ushort[] held) =>
            [.. ImagePage.Of(One(Coded(compression, Little(held)), true, Shorts(Bits, 16), Shorts(Compression, compression))).Codes];

        Codes(samples[..5]).Should().Contain(PdfOperationCode.ImageDataTruncated);
        Codes(samples).Should().Equal(PdfOperationCode.ImageRewritten);
        Codes([.. samples, 7, 8]).Should().Equal(PdfOperationCode.ImageRewritten);
    }

    [Fact]
    public void Damaged_samples_are_said_of_the_frame_that_holds_them_once()
    {
        // Two frames, of two strips each, the second strip of the second frame cut.
        var file = new TiffFile(little: true);
        var sound = Coded(5, Little([1, 2, 3]));

        for (var i = 0; i < 2; i++)
        {
            var (one, other) = (file.Put(sound), file.Put(i == 0 ? sound : sound[..3]));
            _ = file.Directory(
                Shorts(Width, 3), Shorts(Height, 2), Shorts(Bits, 16), Shorts(Compression, 5), Shorts(Photometric, 1), Longs(273, one, other), Shorts(278, 1), Longs(279, sound.Length, i == 0 ? sound.Length : 3));
        }

        using var assembled = new MemoryStream();
        var assembler = new PdfAssembler();
        var report = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(file.ToArray()))]), assembled);

        var said = report.Entries.Where(entry => entry.Code == PdfOperationCode.ImageDataTruncated).Should().ContainSingle().Subject;
        said.Message.Should().Contain("1 strip or tile is");
        said.PageIndex.Should().Be((PdfPageIndex)1);
    }

    [Fact]
    public void The_check_of_the_samples_can_be_canceled()
    {
        using var canceling = new CancellationTokenSource();
        var noise = new byte[600 * 600 * 2];
        new Random(7).NextBytes(noise);
        var data = Coded(8, noise);
        var bytes = One(data, true, Shorts(Width, 600), Shorts(Height, 600), Shorts(Bits, 16), Shorts(Compression, 8));

        // Canceled by the first read of the strip, some ninety long: the headers have been read by then.
        var file = new CancelingStream(bytes, canceling);
        FluentActions.Invoking(() => ImageDocument.Open(PdfImageSource.FromStream(() => file), PdfImagePageOptions.Default, PdfReaderLimits.Default, canceling.Token))
            .Should().Throw<OperationCanceledException>();
        file.Reads.Should().BeInRange(3, 12);
    }

    [Fact]
    public void A_file_opened_again_is_not_checked_again()
    {
        var bytes = One(Coded(5, Little([1, 2, 3, 4, 5])), true, Shorts(Bits, 16), Shorts(Compression, 5));
        PdfOperationCode[] Codes(bool check)
        {
            var image = ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(bytes)), PdfImagePageOptions.Default, PdfReaderLimits.Default, TestContext.Current.CancellationToken, check);
            using var document = image.Document;
            return [.. image.Findings.Select(finding => finding.Code)];
        }

        Codes(check: true).Should().Contain(PdfOperationCode.ImageDataTruncated);
        Codes(check: false).Should().NotContain(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void Samples_that_are_not_compressed_are_not_read_before_the_page_is_written()
    {
        // Their file holds them or it does not: there is no damage to look for.
        using var canceling = new CancellationTokenSource();
        var bytes = One(new byte[600 * 600 * 2], true, Shorts(Width, 600), Shorts(Height, 600), Shorts(Bits, 16));
        var file = new CancelingStream(bytes, canceling);

        using var document = ImageDocument.Open(PdfImageSource.FromStream(() => file), PdfImagePageOptions.Default, PdfReaderLimits.Default, TestContext.Current.CancellationToken).Document;

        file.Reads.Should().BeLessThan(12);
    }

    /// <summary>A file whose third read cancels: that of the strip, after those of its header and of its directory.</summary>
    private sealed class CancelingStream(byte[] bytes, CancellationTokenSource canceling) : MemoryStream(bytes)
    {
        public int Reads { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (++Reads == 3)
            {
                canceling.Cancel();
            }

            return base.Read(buffer, offset, count);
        }
    }

    /// <summary>Gives how much of <paramref name="data"/>, cut halfway, decodes: noise does not compress, so as much as is left.</summary>
    private static int Decodable(int compression, byte[] data)
    {
        if (compression == 8)
        {
            return data.Length - 60;
        }

        using var stream = new LzwStream(new MemoryStream(data));
        return Drained(stream, 4096).Length;
    }

    [Fact]
    public void A_file_that_fails_under_the_samples_is_no_damage()
    {
        var samples = Enumerable.Range(0, 60_000).Select(value => (ushort)(value * 31)).ToArray();
        var data = Coded(8, Little(samples));
        var bytes = One(data, true, Shorts(Width, 300), Shorts(Height, 200), Shorts(Bits, 16), Shorts(Compression, 8));
        using var stream = new InflatedStream(() => new ImagePieceStream(new Failing(bytes), Pieces(8, data.Length)), long.MaxValue);

        FluentActions.Invoking(() => Drained(stream, 4096)).Should().Throw<IOException>().WithMessage("the disk is gone");
    }

    [Fact]
    public void Data_the_inflater_fails_on_otherwise_goes_on_as_zeros()
    {
        // The start of what the fuzzing found: a stream that asks for a dictionary nobody has.
        using var made = ImagePage.Of(One([0x78, 0xBB, 1, 2, 3, 4, 5, 6, 7, 8], true, Shorts(Bits, 16), Shorts(Compression, 8)));

        made.Image.Decode().ToArray().Should().Equal(new byte[12]);
    }

    private static ImagePieces Pieces(long offset, long length)
    {
        var pieces = new ImagePieces(new ImagePieceBudget(PdfLimitGuard.Default));
        pieces.Add(offset, length);
        return pieces;
    }

    /// <summary>A file that fails past its first 20 KB.</summary>
    private sealed class Failing(byte[] bytes) : PdfFileSource
    {
        public override long Length => bytes.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (offset > 20_000)
            {
                throw new IOException("the disk is gone");
            }

            var part = Math.Min(buffer.Length, 1000);
            bytes.AsSpan((int)offset, part).CopyTo(buffer);
            return part;
        }
    }

    [Fact]
    public void A_size_the_data_cannot_decode_to_is_no_strip()
    {
        var data = Coded(8, Little(1, 2, 3));
        byte[] File(int height) => One(data, true, Shorts(Width, 2048), Longs(Height, height), Shorts(Bits, 16), Shorts(Compression, 8));

        FluentActions.Invoking(() => ImagePage.Of(File(data.Length + 1))).Should().Throw<PdfImageException>().Which.Fault.Should().Be(PdfImageFault.Damaged);
        using var made = ImagePage.Of(File(data.Length));
        made.Image.Decode().Length.Should().Be(data.Length * 4096);
    }

    [Fact]
    public void Samples_longer_than_a_stream_may_decode_to_are_refused_by_the_guard()
    {
        var file = One(new byte[6], false, Shorts(Bits, 8));
        void Read(int length) => ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(file)), PdfImagePageOptions.Default, PdfReaderLimits.Default with { MaxDecodedStreamLength = length }, default).Document.Dispose();

        FluentActions.Invoking(() => Read(5)).Should().Throw<PdfLimitExceededException>().Which.Message.Should().Contain("MaxDecodedStreamLength");
        FluentActions.Invoking(() => Read(6)).Should().NotThrow();
    }

    [Fact]
    public void What_samples_decode_to_past_the_usual_is_counted_as_the_file_repeated()
    {
        // Two strips of 100 rows of 4,096 bytes: 800 pieces of a kilobyte, but for sixteen times what the file takes.
        var data = Coded(8, new byte[100 * 4096]);
        var tiff = new TiffFile(little: true);
        var (one, two) = (tiff.Put(data), tiff.Put(data));
        var file = tiff.Directory(Shorts(Width, 2048), Shorts(Height, 200), Shorts(Bits, 16), Shorts(Compression, 8), Shorts(Photometric, 1), Longs(StripOffsets, one, two), Shorts(RowsPerStrip, 100), Longs(StripByteCounts, data.Length, data.Length)).ToArray();
        var most = 10 + (((200 * 4096) - (16 * file.Length)) / 1024);
        void Read(int pieces) => ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(file)), PdfImagePageOptions.Default, PdfReaderLimits.Default with { MaxImagePieces = pieces }, default).Document.Dispose();

        FluentActions.Invoking(() => Read(most - 1)).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => Read(most)).Should().NotThrow();
    }

    [Theory]
    [InlineData(4, "/CCITTFaxDecode")]
    [InlineData(5, "/LZWDecode")]
    [InlineData(8, "/FlateDecode")]
    [InlineData(32773, "/RunLengthDecode")]
    public void Bits_in_the_other_order_are_put_in_that_of_pdf_under_the_same_filter(int compression, string filter)
    {
        byte[] data = compression == 32773 ? [1, 0x60, 0x40, 0x80, 0, 0x35] : [0x80, 0x0B, 0x60, 0x50, 0x22];

        using var made = ImagePage.Of(One(Reversed(data), false, Shorts(Compression, compression), Shorts(FillOrder, 2)));

        // PackBits loses the byte that does nothing, and gains the one that ends it.
        made.Image.GetRawBytes().ToArray().Should().Equal(compression == 32773 ? [1, 0x60, 0x40, 0, 0x35, 0x80] : data);
        made["Filter"].Should().Be(filter);
        var entry = made.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.ImageRewritten);
        entry.Message.Should().Contain("bits of each");
        entry.Message.Contains("do nothing", StringComparison.Ordinal).Should().Be(compression == 32773);
    }

    [Fact]
    public void Samples_that_are_not_compressed_have_their_bits_put_in_the_order_of_pdf()
    {
        using var made = ImagePage.Of(One([0b0000_0101, 0b0000_0010], false, Shorts(FillOrder, 2)));

        made.Image.Decode().ToArray().Should().Equal(0b1010_0000, 0b0100_0000);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_fax_is_told_to_start_with_an_end_of_line_in_either_order_of_bits(int order)
    {
        byte[] data = [0x00, 0x1A, 0x55, 0x60];

        using var made = ImagePage.Of(One(order == 2 ? Reversed(data) : data, false, Shorts(Compression, 3), Shorts(FillOrder, order), Longs(T4Options, 0)));

        made["DecodeParms"].Should().Contain("/EndOfLine true");
    }

    [Fact]
    public void A_jpeg_is_read_in_its_own_order_of_bits()
    {
        var jpeg = ImageFiles.Jpeg(3, 2, 1);

        using var made = ImagePage.Of(One(jpeg, false, Shorts(Bits, 8), Shorts(Compression, 7), Shorts(FillOrder, 2)));

        made.Image.GetRawBytes().ToArray().Should().Equal(jpeg);
        made.Codes.Should().NotContain(PdfOperationCode.ImageRewritten);
    }

    [Theory]
    [InlineData(1, 8, 1, false)]
    [InlineData(5, 16, 1, true)]
    [InlineData(4, 1, 2, false)]
    public void Data_that_must_be_rewritten_is_refused_where_the_caller_allows_none(int compression, int bits, int order, bool little)
    {
        var file = One([0x80, 1, 2, 3, 4, 5], little, Shorts(Bits, bits), Shorts(Compression, compression), Shorts(FillOrder, order));

        FluentActions.Invoking(() => ImagePage.Of(file, Refusing)).Should().Throw<PdfImageException>().WithMessage("*AllowLosslessRewrites is false*").Which.Fault.Should().Be(PdfImageFault.RewriteRefused);
    }

    [Theory]
    [InlineData(1, 8)]
    [InlineData(2, 8)]
    [InlineData(1, 16)]
    [InlineData(2, 16)]
    public void The_lzw_of_tiff_5_is_refused_in_either_order_of_bits(int order, int bits)
    {
        byte[] data = [0x00, 0x01, 0x02, 0x03];
        var file = One(order == 2 ? Reversed(data) : data, true, Shorts(Bits, bits), Shorts(Compression, 5), Shorts(FillOrder, order));

        FluentActions.Invoking(() => ImagePage.Of(file)).Should().Throw<PdfImageException>().WithMessage("*TIFF 5.0*");
    }

    [Fact]
    public void Samples_of_two_bytes_in_packbits_are_refused_in_the_other_order_alone()
    {
        byte[] data = [5, 1, 2, 3, 4, 5, 6, 5, 1, 2, 3, 4, 5, 6];

        FluentActions.Invoking(() => ImagePage.Of(One(data, true, Shorts(Bits, 16), Shorts(Compression, 32773)))).Should().Throw<PdfImageException>().WithMessage("*PackBits*");
        using var made = ImagePage.Of(One(data, false, Shorts(Bits, 16), Shorts(Compression, 32773)));
        made["Filter"].Should().Be("/RunLengthDecode");
    }

    [Fact]
    public void A_strip_two_frames_shape_otherwise_is_read_as_each_says()
    {
        var file = new TiffFile();
        var at = file.Put(1, 2, 3, 4, 5, 6);
        Field[] fields = [Shorts(Width, 3), Shorts(Height, 2), Shorts(Bits, 8), Shorts(Photometric, 1), Longs(StripOffsets, at), Longs(StripByteCounts, 6)];
        Field[] other = [Shorts(Width, 2), Shorts(Height, 3), .. fields[2..]];
        _ = file.Directory(fields).Directory(other).Directory(fields);

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Select(page => ImagePage.Written(ImagePage.ImageOf(page).Dictionary.Get(PdfName.Get("Width")))).Should().Equal("3", "2", "3");
        made.Document.Pages.Should().OnlyContain(page => ImagePage.ImageOf(page).Decode().Length == 6);
        made.Document.Pages.Select(page => (page.Resources.GetDictionary(PdfName.XObject)!.GetRaw(PdfName.Get("Im0")) as PdfReference)?.Id).Distinct().Should().HaveCount(2, "the first and the last are one image");
    }

    [Fact]
    public void A_strip_two_frames_read_otherwise_is_read_as_each_says()
    {
        // Two samples that are differences to the first frame, and samples to the second; then one of 16 bits for one pixel of four of 4.
        var file = new TiffFile(little: true);
        var at = file.Put(Coded(5, [1, 0, 2, 0]));
        Field[] fields = [Shorts(Width, 2), Shorts(Height, 1), Shorts(Bits, 16), Shorts(Photometric, 1), Shorts(Compression, 5), Longs(StripOffsets, at), Longs(StripByteCounts, file.ToArray().Length - at)];
        _ = file.Directory([.. fields, Shorts(Predictor, 2)]).Directory(fields);

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Select(page => Convert.ToHexString(ImagePage.ImageOf(page).Decode().Span)).Should().Equal("00010003", "00010002");
    }

    [Fact]
    public void What_frames_decode_of_one_strip_again_is_held_to_the_guard()
    {
        // 100 KB of samples in a strip of some hundred bytes, which each frame reads at a width of its own.
        var file = new TiffFile(little: true);
        var data = Coded(8, new byte[100 * 1024]);
        var at = file.Put([.. data, .. new byte[1000]]);

        for (var i = 0; i < 200; i++)
        {
            _ = file.Directory(Shorts(Width, 50 + i), Shorts(Height, 51_200 / (50 + i)), Shorts(Bits, 16), Shorts(Photometric, 1), Shorts(Compression, 8), Longs(StripOffsets, at), Longs(StripByteCounts, data.Length));
        }

        var bytes = file.ToArray();

        FluentActions.Invoking(() => ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(bytes)), PdfImagePageOptions.Default, PdfReaderLimits.Default with { MaxImagePieces = 200 * 95 }, default))
            .Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void One_wrong_length_costs_the_other_strips_nothing()
    {
        // Ten strips that decode to eight times their length, the first said to take the whole file.
        var file = new TiffFile(little: true);
        var random = new Random(3);
        var strips = Enumerable.Range(0, 10).Select(_ => Coded(8, [.. Enumerable.Range(0, 5120).SelectMany(_ => Enumerable.Repeat((byte)random.Next(256), 20))])).ToArray();
        var at = strips.Select(strip => (long)file.Put(strip)).ToArray();
        long[] lengths = [strips.Sum(strip => (long)strip.Length), .. strips[1..].Select(strip => (long)strip.Length)];
        _ = file.Directory(Shorts(Width, 512), Shorts(Height, 1000), Shorts(Bits, 16), Shorts(Photometric, 1), Shorts(Compression, 8), Shorts(RowsPerStrip, 100), Longs(StripOffsets, at), Longs(StripByteCounts, lengths));
        var bytes = file.ToArray();

        // The page, a piece a strip, and the bytes of the file the first strip takes again.
        var most = 8 + 10 + (lengths.Sum() / 1024) + 10;
        using var document = ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(bytes)), PdfImagePageOptions.Default, PdfReaderLimits.Default with { MaxImagePieces = (int)most }, default).Document;

        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void Small_images_are_made_once_each()
    {
        // Two hundred images of a pixel, read one after another as a save reads them: a window of the document holds dozens.
        var opened = new int[200];
        var builder = new ImageDocumentBuilder(14, new ImagePieceBudget(PdfLimitGuard.Default));
        var tiles = Enumerable.Range(0, opened.Length).Select(i => new ImageTile(0, i, 1, 1, Counted(i), null)).ToArray();
        var frame = new ImageFrame { Width = 1, Height = opened.Length, Tiles = tiles, ColorSpace = "/DeviceGray", BitsPerComponent = 8 };
        builder.AddPage(frame, ImagePageGeometry.Of(frame, 0, PdfImagePageOptions.Default, []));
        using var source = builder.Build(PdfFileSource.FromMemory(new byte[1]), out _);
        using var document = new PdfReader().Open(source, ownsSource: false);

        var images = document.Pages.Single().Resources.GetDictionary(PdfName.XObject)!;

        foreach (var key in images.Keys.ToArray())
        {
            images.GetStream(key)!.Decode().Length.Should().Be(1);
        }

        opened.Should().OnlyContain(count => count == 1);

        ImageData Counted(int i) => ImageComputedData.OfSamples(new SampleRows(1, 1, 8), 1, new ImagePieces(new ImagePieceBudget(PdfLimitGuard.Default)), _ =>
        {
            opened[i]++;
            return new MemoryStream([1]);
        });
    }

    [Fact]
    public void A_file_cut_since_it_was_read_is_no_end_of_its_samples()
    {
        using var pieces = new ImagePieceStream(PdfFileSource.FromMemory(new byte[4]), Pieces(2, 10));

        FluentActions.Invoking(() => Drained(pieces, 16)).Should().Throw<EndOfStreamException>();
    }

    [Theory]
    [InlineData(1024 * 1024, true)]
    [InlineData((1024 * 1024) + 1, false)]
    public void A_row_is_predicted_up_to_a_megabyte(int columns, bool predicted) =>
        new SampleRows(columns, 1, 8).Predicted.Should().Be(predicted);

    [Fact]
    public void The_lzw_decoded_as_it_is_read_is_that_of_the_filter() =>
        Check.One(Config.QuickThrowOnFailure.WithMaxTest(200).WithReplay(0x5EED_1119UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true), Prop.ForAll<byte[], int, byte>(DecodesAsTheFilter));

    private static void DecodesAsTheFilter(byte[] noise, int seed, byte split)
    {
        // What an encoder writes, long enough to fill the table, then with a byte of it changed, then noise alone.
        var random = new Random(seed);
        var plain = new byte[random.Next(40_000)];

        for (var i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)random.Next(1 + (seed & 7));
        }

        var sound = FilterDamageTests.LzwEncode(plain);
        var damaged = sound.ToArray();
        damaged[random.Next(damaged.Length)] ^= (byte)(1 << random.Next(8));

        foreach (var data in (byte[][])[sound, damaged, noise])
        {
            using var stream = new LzwStream(new MemoryStream(data));
            Drained(stream, split + 1).Should().Equal(LzwFilter.Decode(data, 1, out _, out _, out _, int.MaxValue / 4));
        }
    }

    [Fact]
    public void Damaged_data_inflates_as_far_as_it_does_a_byte_at_a_time() =>
        Check.One(Config.QuickThrowOnFailure.WithMaxTest(300).WithReplay(0x5EED_1119UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true), Prop.ForAll<int, byte>(InflatesAsFarAsItDoes));

    private static void InflatesAsFarAsItDoes(int seed, byte split)
    {
        // Text of a few letters, which is coded, long enough for several reads of the data; then bits of it are wrong, or its end is lost.
        var random = new Random(seed);
        var plain = new byte[random.Next(150_000)];

        for (var i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)(random.Next(8) * random.Next(8));
        }

        var data = Coded(8, plain);
        var at = random.Next(data.Length);
        data[at] ^= (byte)(1 << random.Next(8));
        data = random.Next(4) == 0 ? data[..at] : data;
        var reads = 0;

        using var stream = new InflatedStream(() => new Slow(data, int.MaxValue, () => reads++), long.MaxValue);
        var inflated = Drained(stream, 1 + (split * 100));

        inflated.Should().Equal(ByteByByte(data));
        reads.Should().BeLessThan((3 * data.Length / 8192) + 8192 + 20, "the last read alone is made again a byte at a time");
    }

    /// <summary>Inflates <paramref name="data"/> as far as it goes, each read decoding what one byte completes.</summary>
    private static byte[] ByteByByte(byte[] data)
    {
        var output = new MemoryStream();
        using var inflater = new DeflateStream(new Slow(data.Length < 2 ? [] : data[2..], 1, () => { }), CompressionMode.Decompress);
        var buffer = new byte[4096];

        try
        {
            while (inflater.Read(buffer) is > 0 and var read)
            {
                output.Write(buffer, 0, read);
            }
        }
        catch (Exception damage) when (damage is InvalidDataException or IOException)
        {
        }

        return output.ToArray();
    }

    /// <summary>Data handed over so many bytes at a time at most.</summary>
    private sealed class Slow(byte[] data, int most, Action read) : ForwardStream
    {
        private int _at;

        public override int Read(Span<byte> buffer)
        {
            read();
            var part = Math.Min(Math.Min(buffer.Length, most), data.Length - _at);
            data.AsSpan(_at, part).CopyTo(buffer);
            _at += part;
            return part;
        }
    }

    [Fact]
    public void Data_that_is_no_longer_there_the_second_time_ends()
    {
        var random = new Random(1);
        var data = Coded(8, [.. Enumerable.Range(0, 200_000).Select(_ => (byte)(random.Next(8) * random.Next(8)))]);
        random.NextBytes(data.AsSpan(data.Length / 2));
        var opened = 0;

        using var stream = new InflatedStream(() => new MemoryStream(opened++ == 0 ? data : []), long.MaxValue);

        Drained(stream, 1000).Length.Should().BeLessThan(200_000);
        opened.Should().Be(3);
    }

    [Fact]
    public void A_strip_whose_first_code_is_a_byte_is_no_old_lzw()
    {
        // The table is not cleared first, which TIFF asks: 0 then 1, on nine bits, the end.
        using var made = ImagePage.Of(One([0x00, 0x00, 0x60, 0x20], true, Shorts(Bits, 8), Shorts(Compression, 5)));

        made["Filter"].Should().Be("/LZWDecode");
    }

    [Fact]
    public void A_table_that_is_full_and_never_cleared_is_read_to_its_last_code()
    {
        // The code of one byte 5,000 times, at the width each is read at, then of another, then the last code there is, of the first twice.
        var (bits, count, output) = (0L, 0, new List<byte>());
        int[] codes = [.. Enumerable.Repeat(97, 5000), 98, 4095, 98];

        for (var i = 0; i < codes.Length; i++)
        {
            var defined = 258 + Math.Max(0, i - 1);
            var width = defined + 1 >= 2048 ? 12 : defined + 1 >= 1024 ? 11 : defined + 1 >= 512 ? 10 : 9;
            (bits, count) = ((bits << width) | (uint)codes[i], count + width);

            for (; count >= 8; count -= 8)
            {
                output.Add((byte)(bits >> (count - 8)));
            }

            bits &= (1L << count) - 1;
        }

        output.Add((byte)(bits << (8 - count)));
        using var stream = new LzwStream(new MemoryStream([.. output]));

        Drained(stream, 1000).Should().Equal([.. Enumerable.Repeat((byte)97, 5000), 98, 97, 97, 98]);
    }

    [Fact]
    public void Half_a_sample_is_none()
    {
        using var made = ImagePage.Of(One(Coded(8, [1, 2, 3, 4, 5]), true, Shorts(Bits, 16), Shorts(Compression, 8)));

        made.Image.Decode().ToArray().Should().Equal(2, 1, 4, 3, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    [Fact]
    public void Samples_end_with_their_length()
    {
        using var stream = new WideSampleStream(new MemoryStream(new byte[100_000]), new SampleRows(20_000, 1, 16), 40_000, false);

        Drained(stream, 30_000).Should().HaveCount(40_000);
    }

    [Fact]
    public void Samples_two_images_give_are_counted_again()
    {
        // The same strip in a frame that counts from white and in one that counts from black.
        var file = new TiffFile();
        var at = file.Put(new byte[100 * 1024]);
        Field[] fields = [Shorts(Width, 1024), Shorts(Height, 100), Shorts(Bits, 8), Longs(StripOffsets, at), Longs(StripByteCounts, 100 * 1024)];
        var bytes = file.Directory([.. fields, Shorts(Photometric, 0)]).Directory([.. fields, Shorts(Photometric, 1)]).ToArray();
        void Read(int pieces) => ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(bytes)), PdfImagePageOptions.Default, PdfReaderLimits.Default with { MaxImagePieces = pieces }, default).Document.Dispose();

        // A kibibyte repeated is a piece, and so is the strip the samples are made from once more.
        FluentActions.Invoking(() => Read((2 * 9) + 100)).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => Read((2 * 9) + 1 + 100)).Should().NotThrow();
    }

    private static byte[] Drained(Stream stream, int split)
    {
        var output = new MemoryStream();
        var buffer = new byte[split];

        while (stream.Read(buffer) is > 0 and var read)
        {
            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }
}
