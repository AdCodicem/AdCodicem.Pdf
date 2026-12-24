using AdCodicem.Pdf.IO;
using AwesomeAssertions;
using Xunit;

namespace AdCodicem.Pdf.Tests;

/// <summary>What an operation that takes streams reads of a file held elsewhere.</summary>
public class SourceStreamTests
{
    [Fact]
    public void A_source_is_read_from_where_its_stream_was_sought_and_left_open()
    {
        using var source = PdfFileSource.FromMemory(new byte[] { 1, 2, 3, 4, 5 });
        var buffer = new byte[2];

        using (var stream = new SourceStream(source))
        {
            (stream.CanRead, stream.CanSeek, stream.CanWrite, stream.Length).Should().Be((true, true, false, 5));
            stream.Seek(-2, SeekOrigin.End).Should().Be(3);
            stream.Read(buffer, 0, 2).Should().Be(2);
            buffer.Should().Equal(4, 5);
            stream.Read(buffer, 0, 2).Should().Be(0);
            stream.Seek(-4, SeekOrigin.Current).Should().Be(1);
            stream.ReadByte().Should().Be(2);
            stream.Seek(0, SeekOrigin.Begin).Should().Be(0);
            stream.Position.Should().Be(0);
        }

        source.Read(0, buffer).Should().Be(2);
    }

    [Fact]
    public void A_source_read_as_a_stream_takes_no_byte_and_no_place_before_its_start()
    {
        using var source = PdfFileSource.FromMemory(new byte[5]);
        using var stream = new SourceStream(source);

        stream.Flush();
        stream.Invoking(it => it.Write([1], 0, 1)).Should().Throw<NotSupportedException>();
        stream.Invoking(it => it.SetLength(1)).Should().Throw<NotSupportedException>();
        stream.Invoking(it => it.Position = -1).Should().Throw<ArgumentOutOfRangeException>();
        stream.Invoking(it => it.Seek(0, (SeekOrigin)9)).Should().Throw<ArgumentOutOfRangeException>();
    }
}
