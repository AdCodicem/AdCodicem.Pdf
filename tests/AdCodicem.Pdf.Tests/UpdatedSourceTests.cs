using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>The file followed by a revision not yet written, which the write guard reads (M04, #738).</summary>
public sealed class UpdatedSourceTests
{
    [Fact]
    public void A_read_across_the_files_end_gives_the_file_then_the_revision()
    {
        using var revision = PdfFileSource.FromMemory("+rev"u8.ToArray());
        using var source = new UpdatedSource(PdfFileSource.FromMemory("file"u8.ToArray()), revision);
        var buffer = new byte[8];

        source.Length.Should().Be(8);
        source.Read(2, buffer).Should().Be(6);
        buffer[..6].Should().Equal("le+rev"u8.ToArray());
        source.Read(6, buffer).Should().Be(2, "the revision's last bytes");
        source.Read(8, buffer).Should().Be(0, "nothing lies past the revision");
    }

    [Fact]
    public void A_file_that_gives_less_than_its_length_ends_the_read_there()
    {
        // A file shorter than it said, changed since it was read: what it gave is what the read gives, the revision unread.
        using var revision = PdfFileSource.FromMemory("+rev"u8.ToArray());
        using var source = new UpdatedSource(new ShortSource(declared: 6, held: 4), revision);
        var buffer = new byte[10];

        source.Read(0, buffer).Should().Be(4);
    }

    private sealed class ShortSource(long declared, int held) : PdfFileSource
    {
        public override long Length => declared;

        public override int Read(long offset, Span<byte> buffer)
        {
            var count = (int)Math.Max(0, Math.Min(buffer.Length, held - offset));
            buffer[..count].Fill((byte)'f');
            return count;
        }
    }
}
