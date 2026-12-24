using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The data of an image made as it is read (#1120): how the document around the image gives it, wherever it is read, and what a
/// save writes of it.
/// </summary>
public class ComputedImageDataTests
{
    private static readonly SampleRows Rgb = new(100, 3, 8);

    /// <summary>Where data that is made from no file comes from.</summary>
    private static readonly ImagePieces Nowhere = new(Budget());

    [Fact]
    public void Plain_samples_are_compressed_by_the_save_and_decode_to_themselves()
    {
        var samples = Bytes(300 * 90);
        using var image = Open(Frame(ImageComputedData.OfSamples(Rgb, 90, Nowhere, _ => new Trickle(samples))));
        ImagePage.ImageOf(image.Pages[(PdfPageIndex)0]).Dictionary.ContainsKey(PdfName.Filter).Should().BeFalse();

        using var saved = Saved(image);

        var stream = ImagePage.ImageOf(saved.Pages[(PdfPageIndex)0]);
        stream.Decode().ToArray().Should().Equal(samples);
        ImagePage.Written(stream.Dictionary.GetRaw(PdfName.Filter)).Should().Be("/FlateDecode");
        ImagePage.Written(stream.Dictionary.GetRaw(PdfName.Get("DecodeParms"))).Should().Be("<</Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns 100>>");
    }

    [Fact]
    public void Bytes_a_filter_decodes_keep_it_and_are_copied()
    {
        // As a fax's whose bits a file holds in the other order.
        var encoded = Bytes(20_000);
        var frame = Frame(new ImageComputedData(encoded.Length, samples: null, Nowhere, _ => new Trickle(encoded)), "<</K -1/Columns 100>>") with { Filter = "CCITTFaxDecode" };
        using var image = Open(frame);

        using var saved = Saved(image);

        var stream = ImagePage.ImageOf(saved.Pages[(PdfPageIndex)0]);
        stream.GetRawBytes().ToArray().Should().Equal(encoded);
        ImagePage.Written(stream.Dictionary.GetRaw(PdfName.Filter)).Should().Be("/CCITTFaxDecode");
        ImagePage.Written(stream.Dictionary.GetRaw(PdfName.Length)).Should().Be("20000");
    }

    [Fact]
    public void Data_a_read_failed_in_is_made_again()
    {
        // The first stream takes some bytes, then fails: gone on with, it would give what follows them in their place.
        var data = Bytes(20_000);
        var opened = 0;
        var computed = new ImageComputedData(data.Length, samples: null, Nowhere, _ => new Faulty(data, failsAt: opened++ == 0 ? 10_000 : int.MaxValue));
        using var source = PdfFileSource.FromMemory(data);
        using var reading = new ComputedReading(0, computed, source);
        var buffer = new byte[5000];

        reading.Read(0, buffer).Should().Be(5000);
        reading.Read(5000, buffer).Should().Be(5000);
        FluentActions.Invoking(() => reading.Read(10_000, new byte[5000])).Should().Throw<IOException>();

        reading.Read(10_000, buffer).Should().Be(5000);
        buffer.Should().Equal(data[10_000..15_000]);
        opened.Should().Be(2);
    }

    /// <summary>A stream that fails at a place, past some bytes it does not give.</summary>
    private sealed class Faulty(byte[] data, int failsAt) : MemoryStream(data)
    {
        public override int Read(Span<byte> buffer)
        {
            if (Position < failsAt)
            {
                return base.Read(buffer);
            }

            Position += 100;
            throw new IOException("the disk is gone");
        }
    }

    [Theory]
    [InlineData(20_000)]
    [InlineData(10)]
    public void Data_is_opened_once_for_a_document_read_and_saved_and_never_to_find_the_files_end(int length)
    {
        var data = Bytes(length);
        var streams = new List<Trickle>();
        var computed = new ImageComputedData(length, samples: null, Nowhere, _ =>
        {
            streams.Add(new Trickle(data));
            return streams[^1];
        });

        using (var image = Open(Frame(computed) with { Filter = "CCITTFaxDecode" }))
        {
            streams.Sum(stream => stream.Total).Should().BeLessThanOrEqualTo(8192, "a window over the object before the data reads its start alone");
            ImagePage.ImageOf(image.Pages[(PdfPageIndex)0]).GetRawBytes().ToArray().Should().Equal(data);
            streams.Should().ContainSingle().Which.Disposed.Should().BeTrue("nothing is held of data read to its end");
        }

        streams.Should().OnlyContain(stream => stream.Disposed);
    }

    [Fact]
    public void Data_given_up_half_read_is_closed_with_its_document()
    {
        var streams = new List<Trickle>();
        var file = PdfFileSource.FromMemory(new byte[10]);

        using (Open(Frame(new ImageComputedData(20_000, samples: null, Nowhere, _ => Added())) with { Filter = "CCITTFaxDecode" }, file))
        {
            // The window over the object before it.
        }

        streams.Should().ContainSingle().Which.Disposed.Should().BeTrue();

        Trickle Added()
        {
            streams.Add(new Trickle(Bytes(20_000)));
            return streams[^1];
        }
    }

    [Fact]
    public void Sixty_four_images_of_a_document_are_open_at_once_at_most()
    {
        var streams = new List<Trickle>();
        var builder = new ImageDocumentBuilder(14, Budget());

        for (var i = 0; i < 70; i++)
        {
            var data = Bytes(50_000 + i);
            var frame = Frame(new ImageComputedData(data.Length, samples: null, Nowhere, _ =>
            {
                streams.Add(new Trickle(data));
                return streams[^1];
            })) with
            { Filter = "CCITTFaxDecode" };
            builder.AddPage(frame, ImagePageGeometry.Of(frame, i, PdfImagePageOptions.Default, []));
        }

        using var source = builder.Build(PdfFileSource.FromMemory(new byte[1]), out _);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var buffer = new byte[100];
        var whole = ReadOnlyMemory<byte>.Empty;

        for (var i = 0; i < 70; i++)
        {
            _ = ImagePage.ImageOf(document.Pages[(PdfPageIndex)i]).Data.ReadPiece(10_000, buffer, ref whole);
            streams.Count(stream => !stream.Disposed).Should().BeLessThanOrEqualTo(64);
        }

        ImagePage.ImageOf(document.Pages[(PdfPageIndex)0]).GetRawBytes().ToArray().Should().Equal(Bytes(50_000), "one closed is opened again");
    }

    [Fact]
    public void Data_that_falls_short_of_its_length_ends_the_stream_there()
    {
        using var image = Open(Frame(new ImageComputedData(20_000, samples: null, Nowhere, _ => new Trickle(Bytes(9_000)))) with { Filter = "CCITTFaxDecode" });
        var data = ImagePage.ImageOf(image.Pages[(PdfPageIndex)0]).Data;
        var whole = ReadOnlyMemory<byte>.Empty;

        data.ReadPiece(12_000, new byte[100], ref whole).Length.Should().Be(0);
        data.ReadPiece(8_990, new byte[100], ref whole).Length.Should().Be(10);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void A_row_predicted_and_undone_is_the_row(int pixel)
    {
        var random = new Random(pixel);

        for (var columns = 1; columns < 40; columns++)
        {
            var rows = new SampleRows(columns, pixel is 6 or 8 ? pixel / 2 : pixel, pixel is 6 or 8 ? 16 : 8);
            var samples = new byte[rows.Length * 5];
            random.NextBytes(samples);
            using var output = new MemoryStream();
            var predictor = new PngPredictorStream(output, rows);

            // Handed over in pieces that end within rows.
            for (var at = 0; at < samples.Length; at += 7)
            {
                predictor.Write(samples, at, Math.Min(7, samples.Length - at));
            }

            predictor.Dispose();
            var predicted = output.ToArray();
            var above = new byte[rows.Length];

            for (var row = 0; row < 5; row++)
            {
                var line = predicted.AsSpan(row * ((int)rows.Length + 1), (int)rows.Length + 1).ToArray();
                line[0].Should().Be(4);

                for (var i = 1; i < line.Length; i++)
                {
                    // What PNG says of the filter, a byte at a time.
                    var (left, up, corner) = (i > pixel ? samples[(row * (int)rows.Length) + i - 1 - pixel] : 0, above[i - 1], i > pixel ? above[i - 1 - pixel] : 0);
                    var estimate = left + up - corner;
                    var nearest = new[] { left, up, corner }.MinBy(value => Math.Abs(estimate - value));
                    line[i].Should().Be((byte)(samples[(row * (int)rows.Length) + i - 1] - nearest));
                }

                PredictorTransform.UndoPngRow(4, line.AsSpan(1), above, pixel).Should().BeTrue();
                line.AsSpan(1).ToArray().Should().Equal(samples.AsSpan(row * (int)rows.Length, (int)rows.Length).ToArray());
                above = line[1..];
            }
        }
    }

    [Fact]
    public void Rows_that_fill_what_the_compressor_is_handed_at_once_are_all_written()
    {
        // Five bytes a row, the byte that names its filter among them: 16,380 of the 16,384 held, and no room for one more.
        var rows = new SampleRows(4, 1, 8);
        var samples = Bytes(4 * 4000);
        using var output = new MemoryStream();

        using (var predictor = new PngPredictorStream(output, rows))
        {
            predictor.Write(samples);
        }

        var predicted = output.ToArray();
        predicted.Should().HaveCount(5 * 4000);
        var above = new byte[4];

        for (var row = 0; row < 4000; row++)
        {
            var line = predicted.AsSpan((row * 5) + 1, 4);
            PredictorTransform.UndoPngRow(predicted[row * 5], line, above, 1).Should().BeTrue();
            line.SequenceEqual(samples.AsSpan(row * 4, 4)).Should().BeTrue();
            above = line.ToArray();
        }
    }

    [Fact]
    public void Lengths_past_what_a_stream_holds_are_refused()
    {
        FluentActions.Invoking(() => ImageComputedData.OfSamples(new SampleRows(int.MaxValue, 4, 16), int.MaxValue, Nowhere, _ => Stream.Null)).Should().Throw<OverflowException>();
        FluentActions.Invoking(() => Open(Frame(new ImageComputedData(1L + int.MaxValue, samples: null, Nowhere, _ => Stream.Null)))).Should()
            .Throw<PdfImageException>().Which.Fault.Should().Be(PdfImageFault.Unsupported);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_identity_of_a_file_says_where_its_data_lies(bool computed)
    {
        // Eight bytes in two stretches each time, of a file of one length: another start, another cut between the two, the two
        // exchanged, and bytes the library writes in place of the file's, or others.
        ImagePieces[] all =
        [
            Pieces((0, 4), (10, 4)), Pieces((1, 4), (10, 4)), Pieces((0, 5), (10, 3)), Pieces((10, 4), (0, 4)),
            After([1, 2], (0, 6)), After([1, 3], (0, 6)),
        ];

        UInt128[] identities = [.. all.Concat(all).Select(pieces => Identity(computed ? new ImageComputedData(8, samples: null, pieces, _ => Stream.Null) : pieces))];

        identities.Distinct().Should().HaveCount(all.Length);

        static ImagePieces Pieces(params (long Offset, long Length)[] stretches) => After([], stretches);

        static ImagePieces After(byte[] written, params (long Offset, long Length)[] stretches)
        {
            var pieces = new ImagePieces(Budget());

            if (written.Length > 0)
            {
                pieces.Write(written);
            }

            foreach (var (offset, length) in stretches)
            {
                pieces.Add(offset, length);
            }

            return pieces;
        }

        static UInt128 Identity(ImageData data)
        {
            var frame = Frame(data) with { Filter = "CCITTFaxDecode" };
            var builder = new ImageDocumentBuilder(14, Budget());
            builder.AddPage(frame, ImagePageGeometry.Of(frame, 0, PdfImagePageOptions.Default, []));
            using var source = builder.Build(PdfFileSource.FromMemory(new byte[20]), out var identity);
            return identity;
        }
    }

    [Fact]
    public void Samples_read_past_their_last_row_give_nothing()
    {
        var samples = PngFiles.Samples(4, 3, 8, 6);
        var data = PngFiles.Compressed(PngFiles.Filtered(4, 3, 8, 6, samples));
        var pieces = new ImagePieces(Budget());
        pieces.Add(0, data.Length);
        using var opacity = PngSamples.Opacity(new PngImage(4, 3, 8, 4, Interlaced: false, pieces)).Open(PdfFileSource.FromMemory(data));
        var buffer = new byte[100];

        opacity.Read(buffer).Should().Be(12);
        opacity.Read(buffer).Should().Be(0);
    }

    [Fact]
    public void Streams_that_go_one_way_say_so()
    {
        using var predictor = new PngPredictorStream(new MemoryStream(), Rgb);
        using var pieces = new ImagePieceStream(PdfFileSource.FromMemory(new byte[4]), new ImagePieces(Budget()));

        (predictor.CanRead, predictor.CanSeek, predictor.CanWrite).Should().Be((false, false, true));
        (pieces.CanRead, pieces.CanSeek, pieces.CanWrite).Should().Be((true, false, false));
        predictor.Flush();
        pieces.Flush();
        pieces.Read(new byte[4], 0, 4).Should().Be(0);

        foreach (var refused in (Action[])
            [
                () => _ = predictor.Read(new byte[1], 0, 1), () => _ = predictor.Length, () => _ = predictor.Position, () => predictor.Position = 0, () => predictor.Seek(0, SeekOrigin.Begin), () => predictor.SetLength(0),
                () => pieces.Write(new byte[1], 0, 1), () => _ = pieces.Length, () => _ = pieces.Position, () => pieces.Position = 0, () => pieces.Seek(0, SeekOrigin.Begin), () => pieces.SetLength(0),
            ])
        {
            refused.Should().Throw<NotSupportedException>();
        }
    }

    [Fact]
    public void Samples_of_a_dictionary_that_names_a_filter_are_refused()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        var id = writer.Reserve();
        var filtered = new PdfDictionary();
        filtered.Set(PdfName.Filter, PdfName.Get("LZWDecode"));

        FluentActions.Invoking(() => writer.BeginSamples(id, filtered, Rgb)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => writer.BeginSamples(id, filtered, Rgb with { BitsPerComponent = 1 })).Should().Throw<ArgumentException>();
    }

    private static byte[] Bytes(int length)
    {
        var bytes = new byte[length];
        new Random(length).NextBytes(bytes);
        return bytes;
    }

    private static ImagePieceBudget Budget() => new(new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: true));

    private static ImageFrame Frame(ImageData data, string? parameters = null) =>
        new() { Width = 100, Height = 90, Tiles = ImageTile.Whole(100, 90, data, parameters), BitsPerComponent = 8, ColorSpace = "DeviceRGB" };

    private static PdfDocument Open(ImageFrame frame, PdfFileSource? file = null)
    {
        var builder = new ImageDocumentBuilder(14, Budget());
        builder.AddPage(frame, ImagePageGeometry.Of(frame, 0, PdfImagePageOptions.Default, []));
        return new PdfReader().Open(builder.Build(file ?? PdfFileSource.FromMemory(new byte[1]), out _), ownsSource: true);
    }

    private static PdfDocument Saved(PdfDocument document)
    {
        var output = new MemoryStream();
        _ = document.Save(output);
        return new PdfReader().Open(output.ToArray());
    }

    /// <summary>A stream that gives a few hundred bytes a read, as a decoder may, and says what became of it.</summary>
    private sealed class Trickle(byte[] bytes) : ForwardStream
    {
        private int _position;

        public long Total => _position;

        public bool Disposed { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            var part = bytes.AsSpan(_position, Math.Min(Math.Min(buffer.Length, 333), bytes.Length - _position));
            part.CopyTo(buffer);
            _position += part.Length;
            return part.Length;
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
