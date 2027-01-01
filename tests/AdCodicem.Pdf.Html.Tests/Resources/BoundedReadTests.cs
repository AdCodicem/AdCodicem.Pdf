using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>A resource is read whole or not at all, and never past its limit, whatever its stream says of its length.</summary>
public class BoundedReadTests
{
    [Theory]
    [InlineData(3, 3, 3)]
    [InlineData(4, 3, null)]
    [InlineData(16_385, 16_385, 16_385)]
    [InlineData(16_386, 16_385, null)]
    public async Task A_stream_that_does_not_say_its_length_is_read_up_to_the_limit(int length, int limit, int? read) =>
        (await ReadAsync(new ToldStream(length, null), limit)).Should().Be(read);

    [Fact]
    public async Task A_stream_that_says_it_is_too_long_is_not_read()
    {
        using var stream = new MemoryStream(new byte[100]);

        (await ReadAsync(stream, 99)).Should().BeNull();
        stream.Position.Should().Be(0);
    }

    [Fact]
    public async Task A_stream_longer_than_any_array_is_too_long() => (await ReadAsync(new ToldStream(0, int.MaxValue), int.MaxValue)).Should().BeNull();

    [Theory]
    [InlineData(10, 8, 5, 2)]
    [InlineData(3, 5, 10, 0)]
    public async Task A_stream_is_read_from_where_it_is(int length, int position, int limit, int read) =>
        (await ReadAsync(new MemoryStream(new byte[length]) { Position = position }, limit)).Should().Be(read);

    [Fact]
    public async Task A_stream_is_not_read_again_once_it_ended() => (await ReadAsync(new EndedStream(), 100)).Should().Be(3);

    private static async Task<int?> ReadAsync(Stream stream, int limit) => (await BoundedRead.ReadAsync(stream, limit, TestContext.Current.CancellationToken))?.Length;

    private sealed class EndedStream : MemoryStream
    {
        private int _reads;

        public override bool CanSeek => false;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _reads++ switch
        {
            0 => new(3),
            1 => new(0),
            _ => throw new ObjectDisposedException(nameof(EndedStream)),
        };
    }

    private sealed class ToldStream(int length, int? told) : MemoryStream(new byte[length])
    {
        public override bool CanSeek => told is not null;

        public override long Length => told ?? throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(base.Read(buffer.Span));
    }
}
