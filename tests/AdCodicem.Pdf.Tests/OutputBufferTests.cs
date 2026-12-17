using System.Diagnostics;
using System.Security.Cryptography;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The writer's output: bytes counted and handed to the stream a full buffer at a time, hashed for the identifier as they
/// leave, the pooled buffer given back once done.
/// </summary>
public sealed class OutputBufferTests
{
    [Fact]
    public void Bytes_reach_the_stream_a_full_buffer_at_a_time_and_on_flush()
    {
        var stream = new WriteCountingStream();
        using var output = new PdfOutputBuffer(stream, hash: false);
        var data = new byte[PdfOutputBuffer.Capacity + 10];
        new Random(7).NextBytes(data);

        output.Write(data.AsSpan(0, 100));
        stream.Writes.Should().Be(0, "bytes wait in the buffer");
        output.Position.Should().Be(100);

        output.Write(data.AsSpan(100));
        output.Position.Should().Be(data.Length);
        output.Flush();
        output.Flush();

        stream.ToArray().Should().Equal(data);
        stream.Writes.Should().Be(2, "a full buffer, then the rest on flush; a flush with nothing pending writes nothing");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_held_or_deferred_output_refuses_to_hold_more_than_an_array_as_a_write_refusal(bool held)
    {
        // An incremental update's revision is held whole (ADR 18): past what an array holds it is refused as a value no output
        // holds is, PdfWriteException, as the object-stream group refuses an object no array holds — before renting anything.
        var stream = new MemoryStream();
        using var output = new PdfOutputBuffer(stream, hash: false, deferred: !held, held: held);
        output.Write("abc"u8);

        var refusal = FluentActions.Invoking(() => output.GetSpan(int.MaxValue)).Should().Throw<Diagnostics.PdfWriteException>().Which;
        refusal.Message.Should().Contain("more than an array holds").And.Contain("Save the document in full");
        output.Position.Should().Be(3, "what it held is kept");

        FluentActions.Invoking(() => PdfOutputBuffer.ThrowIfPastArray(Array.MaxLength)).Should().NotThrow("an array holds that many");
        FluentActions.Invoking(() => PdfOutputBuffer.ThrowIfPastArray(Array.MaxLength + 1L)).Should().Throw<Diagnostics.PdfWriteException>();

        // A limit past what an array holds spills there, before the buffer would refuse to grow.
        PdfOutputBuffer.SpillLimit(long.MaxValue).Should().Be(Array.MaxLength);
        PdfOutputBuffer.SpillLimit(Array.MaxLength).Should().Be(Array.MaxLength);
        PdfOutputBuffer.SpillLimit(4096).Should().Be(4096);
    }

    [Fact]
    public void Room_asked_for_is_given_and_advanced_over()
    {
        var stream = new MemoryStream();
        using var output = new PdfOutputBuffer(stream, hash: false);

        var span = output.GetSpan(3);
        "abc"u8.CopyTo(span);
        output.Advance(3);
        var memory = output.GetMemory();
        memory.Length.Should().BeGreaterThan(0);
        memory.Span[0] = (byte)'d';
        output.Advance(1);
        output.Advance(0);
        output.Flush();

        stream.ToArray().Should().Equal("abcd"u8.ToArray());
        FluentActions.Invoking(() => output.Advance(-1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => output.Advance(output.GetSpan().Length + 1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => output.GetSpan(-1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Room_past_what_is_left_flushes_first_and_room_past_the_buffer_is_given_a_larger_one()
    {
        var stream = new MemoryStream();
        using var output = new PdfOutputBuffer(stream, hash: false);
        output.Write([1, 2, 3]);

        var room = output.GetSpan(PdfOutputBuffer.Capacity);
        stream.Length.Should().Be(3, "the pending bytes went to the stream to make room");
        room.Length.Should().BeGreaterThanOrEqualTo(PdfOutputBuffer.Capacity);

        var large = output.GetSpan(4 * PdfOutputBuffer.Capacity);
        large.Length.Should().BeGreaterThanOrEqualTo(4 * PdfOutputBuffer.Capacity);
        large[^1] = 9;
        output.Advance(large.Length);
        output.Flush();
        stream.Length.Should().Be(3 + large.Length);
        stream.ToArray()[^1].Should().Be(9);
    }

    [Fact]
    public void The_hash_takes_the_seed_then_every_byte_written_flushed_or_not()
    {
        var stream = new MemoryStream();
        using var output = new PdfOutputBuffer(stream, hash: true, hashSeed: [42]);
        var data = new byte[PdfOutputBuffer.Capacity + 5];
        new Random(3).NextBytes(data);

        output.Write(data);
        output.GetHash(16).Should().Equal(SHA256.HashData([42, .. data])[..16]);

        output.Write([1]);
        output.GetHash(64).Should().Equal(SHA256.HashData([42, .. data, 1]), "a hash longer than SHA-256's is the whole hash");
        output.Flush();
        output.GetHash(32).Should().Equal(SHA256.HashData([42, .. data, 1]), "bytes are hashed once, whether before or on flush");
        stream.ToArray().Should().Equal([.. data, 1]);
    }

    [Fact]
    public void An_output_built_not_to_hash_gives_no_hash()
    {
        using var output = new PdfOutputBuffer(new MemoryStream(), hash: false);

        FluentActions.Invoking(() => output.GetHash(16)).Should().Throw<InvalidOperationException>().WithMessage("The output was built not to hash what it writes.");
    }

    [Fact]
    public void A_disposed_output_writes_nothing_and_leaves_the_stream_open()
    {
        var stream = new MemoryStream();
        var output = new PdfOutputBuffer(stream, hash: true);
        output.Write([1]);
        output.Dispose();
        output.Dispose();

        stream.CanWrite.Should().BeTrue();
        FluentActions.Invoking(() => output.Write([1])).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(output.Flush).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => output.Advance(0)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => output.GetHash(16)).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_full_buffer_still_gives_room_when_none_is_asked_for()
    {
        var stream = new MemoryStream();
        using var output = new PdfOutputBuffer(stream, hash: false);
        output.Write(new byte[PdfOutputBuffer.Capacity]);

        output.GetSpan().Length.Should().BeGreaterThan(0, "room asked for with no size is room for one byte at least");
        stream.Length.Should().Be(PdfOutputBuffer.Capacity, "the full buffer went to the stream to make it");
        output.GetMemory().Length.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Room_is_judged_to_the_byte_at_the_end_of_the_buffer_and_past_it()
    {
        var stream = new WriteCountingStream();
        using var output = new PdfOutputBuffer(stream, hash: false);
        output.Write(new byte[PdfOutputBuffer.Capacity - 1]);

        output.GetSpan(1).Length.Should().Be(1, "the one byte left is room enough for one, given without flushing");
        stream.Writes.Should().Be(0);

        output.GetSpan(PdfOutputBuffer.Capacity + 1).Length.Should().BeGreaterThanOrEqualTo(PdfOutputBuffer.Capacity + 1, "room one byte past the buffer is a larger one");
        stream.Writes.Should().Be(1);
    }

    [Fact]
    public void A_stream_that_throws_faults_the_output_and_is_given_nothing_more()
    {
        var stream = new ThrowingStream();
        using var output = new PdfOutputBuffer(stream, hash: false);
        output.Write([1, 2, 3]);

        output.Faulted.Should().BeFalse();
        FluentActions.Invoking(output.Flush).Should().Throw<IOException>();
        output.Faulted.Should().BeTrue();
        FluentActions.Invoking(output.Flush).Should().Throw<InvalidOperationException>().WithMessage("The stream threw at an earlier write*");
        FluentActions.Invoking(() => output.GetSpan(PdfOutputBuffer.Capacity)).Should().Throw<InvalidOperationException>();
        stream.Attempts.Should().Be(1);
    }

    [Fact]
    public void The_stream_is_one_that_writes()
    {
        FluentActions.Invoking(() => new PdfOutputBuffer(null!, hash: false)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfOutputBuffer(new MemoryStream([], writable: false), hash: false)).Should().Throw<ArgumentException>()
            .WithMessage("The stream does not write.*").And.ParamName.Should().Be("stream");
    }

    [Fact]
    public async Task A_deferred_output_holds_what_it_is_given_until_it_is_flushed_asynchronously()
    {
        var token = TestContext.Current.CancellationToken;
        using var stream = new AsyncOnlyWriteStream();
        using var output = new PdfOutputBuffer(stream, hash: true, deferred: true);
        using var plain = new PdfOutputBuffer(new MemoryStream(), hash: true);
        var data = new byte[(3 * PdfOutputBuffer.Capacity) + 5];
        new Random(11).NextBytes(data);

        output.Write(data);
        plain.Write(data);

        output.Deferred.Should().BeTrue();
        plain.Deferred.Should().BeFalse();
        output.Pending.Should().Be(data.Length, "a deferred output grows rather than writes");
        output.Room.Should().BeGreaterThanOrEqualTo(0);
        stream.AsyncWrites.Should().Be(0);
        output.GetHash(16).Should().Equal(plain.GetHash(16), "what is hashed does not depend on when it is written");
        FluentActions.Invoking(output.Flush).Should().Throw<InvalidOperationException>().WithMessage("A deferred output gives its bytes to the stream through FlushAsync alone.");

        await output.FlushAsync(token);
        await output.FlushAsync(token);

        stream.Written.Should().Equal(data);
        stream.AsyncWrites.Should().Be(1, "what the buffer held, in one write; a flush with nothing pending writes nothing");
        output.Pending.Should().Be(0);
        output.Position.Should().Be(data.Length);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void A_deferred_output_gives_room_past_twice_its_buffer_and_keeps_what_it_holds(int buffers)
    {
        using var output = new PdfOutputBuffer(new MemoryStream(), hash: false, deferred: true);
        var size = buffers * PdfOutputBuffer.Capacity;

        // Asked for exactly twice the buffer, the pool's array is as long as asked: room enough, not one byte short. Asked
        // for more, the buffer grows to what is asked, not only to twice what it was.
        output.GetSpan(size).Length.Should().BeGreaterThanOrEqualTo(size);
        output.Write([7, 8, 9]);
        output.GetSpan(size).Length.Should().BeGreaterThanOrEqualTo(size);
        output.Pending.Should().Be(3);
        output.Room.Should().BeGreaterThanOrEqualTo(size);
    }

    [Fact]
    public async Task A_deferred_output_whose_stream_throws_is_given_nothing_more()
    {
        var stream = new ThrowingStream();
        using var output = new PdfOutputBuffer(stream, hash: false, deferred: true);
        output.Write([1, 2, 3]);

        await FluentActions.Awaiting(async () => await output.FlushAsync(TestContext.Current.CancellationToken)).Should().ThrowAsync<IOException>();
        output.Faulted.Should().BeTrue();
        await FluentActions.Awaiting(async () => await output.FlushAsync(TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("The stream threw at an earlier write*");
        FluentActions.Invoking(() => output.GetSpan(2 * PdfOutputBuffer.Capacity)).Should().Throw<InvalidOperationException>();
        stream.Attempts.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_held_output_past_its_limit_holds_the_rest_in_a_spool_it_deletes_and_gives_every_byte_in_order(bool async)
    {
        using var directory = new TempDirectory();
        using var stream = new AsyncOnlyWriteStream();
        var target = async ? (Stream)stream : new MemoryStream();
        using var output = new PdfOutputBuffer(target, hash: true, "seed"u8, held: true, spillDirectory: directory.Path, spillPast: PdfOutputBuffer.Capacity);
        using var plain = new PdfOutputBuffer(new MemoryStream(), hash: true, "seed"u8, held: true);
        var data = new byte[(5 * PdfOutputBuffer.Capacity) + 7];
        new Random(13).NextBytes(data);

        output.Write(data);
        plain.Write(data);

        output.Position.Should().Be(data.Length);
        output.HeldLength.Should().Be(data.Length);
        output.Pending.Should().BeLessThanOrEqualTo(PdfOutputBuffer.Capacity, "memory holds no more than the limit");
        HoldsTheSpool(directory.Path);
        output.GetHash(16).Should().Equal(plain.GetHash(16), "what is hashed does not depend on where it is held");

        // A read across the spool and the buffer, and past the end.
        var read = new byte[data.Length + 10];
        output.ReadHeld(0, read).Should().Be(data.Length);
        read.AsSpan(0, data.Length).SequenceEqual(data).Should().BeTrue();
        output.ReadHeld(data.Length - 3, read).Should().Be(3);
        output.ReadHeld(data.Length, read).Should().Be(0);
        output.ReadHeld(data.Length + 5, read).Should().Be(0);

        // A patch across the spool's end and the buffer's start.
        var across = output.Position - output.Pending - 2;
        output.Patch(across, "WXYZ"u8);
        "WXYZ"u8.CopyTo(data.AsSpan((int)across));
        output.Patch(1, "ab"u8);
        "ab"u8.CopyTo(data.AsSpan(1));

        if (async)
        {
            await output.FlushAsync(TestContext.Current.CancellationToken);
            stream.Written.Should().Equal(data);
        }
        else
        {
            output.Flush();
            ((MemoryStream)target).ToArray().Should().Equal(data);
        }

        Directory.GetFiles(directory.Path).Should().BeEmpty("the spool given to the stream is deleted");
        output.Position.Should().Be(data.Length);
        FluentActions.Invoking(() => output.Patch(1, "c"u8)).Should().Throw<ArgumentOutOfRangeException>("what the stream was given is not patched");
    }

    [Fact]
    public void A_held_output_spilled_takes_a_piece_larger_than_its_buffer_and_deletes_its_spool_once_disposed()
    {
        using var directory = new TempDirectory();
        var stream = new MemoryStream();
        var data = new byte[(3 * PdfOutputBuffer.Capacity) + 1];
        new Random(17).NextBytes(data);

        using (var output = new PdfOutputBuffer(stream, hash: false, held: true, spillDirectory: directory.Path, spillPast: 0))
        {
            output.Write(data.AsSpan(0, PdfOutputBuffer.Capacity));
            var piece = output.GetSpan(2 * PdfOutputBuffer.Capacity);
            piece.Length.Should().Be(2 * PdfOutputBuffer.Capacity, "the buffer grows for the piece alone, what it held gone to the spool");
            data.AsSpan(PdfOutputBuffer.Capacity, 2 * PdfOutputBuffer.Capacity).CopyTo(piece);
            output.Advance(2 * PdfOutputBuffer.Capacity);
            output.Write(data.AsSpan(3 * PdfOutputBuffer.Capacity));

            output.Position.Should().Be(data.Length);
            HoldsTheSpool(directory.Path);
            var read = new byte[data.Length];
            output.ReadHeld(0, read).Should().Be(data.Length);
            read.Should().Equal(data);
        }

        Directory.GetFiles(directory.Path).Should().BeEmpty("a revision not committed leaves no file");
        stream.Length.Should().Be(0, "nor any byte in the stream");
    }

    [Fact]
    public void A_spool_its_directory_refuses_fails_the_write_and_gives_the_stream_nothing()
    {
        var stream = new MemoryStream();
        using var output = new PdfOutputBuffer(
            stream, hash: false, held: true, spillDirectory: Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}"), spillPast: 0);
        output.Write(new byte[PdfOutputBuffer.Capacity]);

        FluentActions.Invoking(() => output.Write([1])).Should().Throw<IOException>();
        stream.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stream_that_throws_as_it_is_given_the_spool_faults_the_output(bool async)
    {
        using var directory = new TempDirectory();
        var stream = new ThrowingStream();
        using var output = new PdfOutputBuffer(stream, hash: false, held: true, spillDirectory: directory.Path, spillPast: 0);
        output.Write(new byte[PdfOutputBuffer.Capacity]);
        output.Write([1]);

        if (async)
        {
            await FluentActions.Awaiting(async () => await output.FlushAsync(TestContext.Current.CancellationToken)).Should().ThrowAsync<IOException>();
        }
        else
        {
            FluentActions.Invoking(output.Flush).Should().Throw<IOException>();
        }

        output.Faulted.Should().BeTrue("what the stream holds is unknown");
        stream.Attempts.Should().Be(1, "the spool goes first, and the output gives nothing more once the stream threw");
        FluentActions.Invoking(output.Flush).Should().Throw<InvalidOperationException>().WithMessage("The stream threw at an earlier write*");
    }

    [Fact]
    public void A_held_output_with_no_spill_directory_holds_every_byte_in_memory()
    {
        using var output = new PdfOutputBuffer(new MemoryStream(), hash: false, held: true, spillPast: 0);
        var data = new byte[(2 * PdfOutputBuffer.Capacity) + 1];

        output.Write(data);

        output.Pending.Should().Be(data.Length);
    }

    [Fact]
    public void A_deferred_output_given_a_spill_directory_holds_every_byte_in_memory()
    {
        using var directory = new TempDirectory();
        using var output = new PdfOutputBuffer(new MemoryStream(), hash: false, deferred: true, spillDirectory: directory.Path, spillPast: 0);
        var data = new byte[(2 * PdfOutputBuffer.Capacity) + 1];

        output.Write(data);

        output.Pending.Should().Be(data.Length, "only a held revision spills");
    }

    [Fact]
    public void A_held_output_spills_only_past_its_limit_and_keeps_its_buffer_for_a_piece_that_fits_it()
    {
        using var directory = new TempDirectory();
        using var output = new PdfOutputBuffer(new MemoryStream(), hash: false, held: true, spillDirectory: directory.Path, spillPast: PdfOutputBuffer.Capacity + 1);
        output.Write(new byte[PdfOutputBuffer.Capacity]);

        output.Write([1]);

        output.Pending.Should().Be(PdfOutputBuffer.Capacity + 1, "what reaches the limit exactly stays in memory");
        output.GetSpan(2 * PdfOutputBuffer.Capacity).Length.Should().Be(2 * PdfOutputBuffer.Capacity, "the buffer emptied into the spool takes the piece");
        output.Pending.Should().Be(0);
    }

    [Fact]
    public void A_spilled_output_disposed_closes_its_spool()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows a process's handles as files.");
        using var directory = new TempDirectory();
        var output = new PdfOutputBuffer(new MemoryStream(), hash: false, held: true, spillDirectory: directory.Path, spillPast: 0);
        output.Write(new byte[PdfOutputBuffer.Capacity]);
        output.Write([1]);
        SpoolHandles(directory.Path).Should().ContainSingle();

        output.Dispose();

        SpoolHandles(directory.Path).Should().BeEmpty("an unlinked spool lasts as long as its handle");
    }

    [Fact]
    public void A_spilled_output_gives_its_spool_to_the_stream_a_full_buffer_at_a_time()
    {
        using var directory = new TempDirectory();
        var stream = new WriteCountingStream();
        using var output = new PdfOutputBuffer(stream, hash: false, held: true, spillDirectory: directory.Path, spillPast: 0);
        var data = new byte[(3 * PdfOutputBuffer.Capacity) + 10];
        new Random(5).NextBytes(data);
        output.Write(data);
        var spooled = output.HeldLength - output.Pending;
        var pending = output.Pending;

        output.Flush();

        stream.ToArray().Should().Equal(data);
        spooled.Should().BeGreaterThan(PdfOutputBuffer.Capacity);
        stream.Writes.Should().Be((int)((spooled + PdfOutputBuffer.Capacity - 1) / PdfOutputBuffer.Capacity) + (pending > 0 ? 1 : 0));
    }

    [Fact]
    public void An_output_patches_the_first_byte_the_stream_was_not_given_in_its_buffer()
    {
        var stream = new MemoryStream();
        using var output = new PdfOutputBuffer(stream, hash: false, held: true);
        output.Write("abcdef"u8);

        output.Patch(0, "X"u8);

        output.Flush();
        stream.ToArray().Should().Equal("Xbcdef"u8.ToArray());
    }

    [Fact]
    public void A_held_revision_refuses_a_read_before_its_start()
    {
        using var output = new PdfOutputBuffer(new MemoryStream(), hash: false, held: true);
        output.Write("abc"u8);

        FluentActions.Invoking(() => new HeldRevision(output).Read(-1, new byte[2])).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_spool_cut_short_from_under_the_output_ends_its_reads_and_fails_its_flush()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux opens an unlinked file again through its handle.");
        using var directory = new TempDirectory();
        using var output = new PdfOutputBuffer(new MemoryStream(), hash: false, held: true, spillDirectory: directory.Path, spillPast: 0);
        output.Write(new byte[PdfOutputBuffer.Capacity]);
        output.Write([1]);

        // Through another process: the output's own handle locks the spool against any other open of this one.
        var handle = SpoolHandles(directory.Path).Single().Replace("/proc/self/", $"/proc/{Environment.ProcessId}/", StringComparison.Ordinal);
        using (var truncate = Process.Start("truncate", ["-s", "10", handle]))
        {
            truncate.WaitForExit();
            truncate.ExitCode.Should().Be(0);
        }

        output.ReadHeld(0, new byte[PdfOutputBuffer.Capacity + 1]).Should().Be(10, "the reads end where the spool does");
        FluentActions.Invoking(output.Flush).Should().Throw<IOException>().WithMessage("The temporary file the revision was held in ended*");
    }

    /// <summary>The handles of this process to a file of <paramref name="directory"/>, as Linux lists them.</summary>
    private static List<string> SpoolHandles(string directory)
    {
        var handles = new List<string>();

        foreach (var handle in Directory.GetFiles("/proc/self/fd"))
        {
            if (Target(handle)?.StartsWith(directory, StringComparison.Ordinal) == true)
            {
                handles.Add(handle);
            }
        }

        return handles;

        static string? Target(string handle)
        {
            try
            {
                return new FileInfo(handle).LinkTarget;
            }
            catch (IOException)
            {
                // The handle the listing itself used, closed since.
                return null;
            }
        }
    }

    /// <summary>
    /// Asserts that an output spilled holds its spool where no other process opens it: shared with none on Windows, where it
    /// is listed; elsewhere unlinked once open, and, on Linux, where its handle shows it, readable by its owner alone.
    /// </summary>
    private static void HoldsTheSpool(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.GetFiles(directory).Should().ContainSingle("the rest is in the spool");
            return;
        }

        Directory.GetFiles(directory).Should().BeEmpty("the spool is unlinked as soon as it is open");

        if (OperatingSystem.IsLinux())
        {
            File.GetUnixFileMode(SpoolHandles(directory).Single()).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>A stream that throws at every write, and counts them.</summary>
    private sealed class ThrowingStream : MemoryStream
    {
        public int Attempts { get; private set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Attempts++;
            throw new IOException("The disk is full.");
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Attempts++;
            return ValueTask.FromException(new IOException("The disk is full."));
        }
    }

    /// <summary>A memory stream that counts the writes it is given.</summary>
    private sealed class WriteCountingStream : MemoryStream
    {
        public int Writes { get; private set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Writes++;
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Writes++;
            base.Write(buffer);
        }
    }
}
