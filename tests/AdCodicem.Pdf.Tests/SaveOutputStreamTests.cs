using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The stream an asynchronous save writes the caller's through: it passes every write on, and while one it gives has not
/// completed, the document refuses a read (#670).
/// </summary>
public sealed class SaveOutputStreamTests
{
    [Fact]
    public async Task Writes_and_flushes_pass_on_and_the_document_refuses_reads_only_while_one_waits()
    {
        using var document = new PdfReader().Open(CancellationTests.File("sound"));
        var inner = new WaitingStream();
        using var stream = new SaveOutputStream(inner, document);

        stream.Write([1, 2], 0, 2);
        stream.Write([3]);
        stream.Flush();
        var completed = stream.WriteAsync(new byte[] { 4 }, 0, 1, TestContext.Current.CancellationToken);
        completed.IsCompleted.Should().BeTrue("a write that completes at once marks no wait");
        await completed;
        _ = document.GetObject(1);

        inner.Wait = true;
        var writing = stream.WriteAsync(new byte[] { 5 }, TestContext.Current.CancellationToken).AsTask();
        FluentActions.Invoking(() => document.GetObject(1)).Should().Throw<InvalidOperationException>();
        inner.Release();
        await writing;
        _ = document.GetObject(1);

        var flushing = stream.FlushAsync(TestContext.Current.CancellationToken);
        FluentActions.Invoking(() => document.GetObject(1)).Should().Throw<InvalidOperationException>();
        inner.Release();
        await flushing;
        _ = document.GetObject(1);

        inner.Wait = false;
        await stream.FlushAsync(TestContext.Current.CancellationToken);
        inner.ToArray().Should().Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public async Task A_write_that_fails_while_it_waits_ends_the_wait()
    {
        using var document = new PdfReader().Open(CancellationTests.File("sound"));
        var inner = new WaitingStream { Wait = true };
        using var stream = new SaveOutputStream(inner, document);

        var writing = stream.WriteAsync(new byte[] { 1 }, TestContext.Current.CancellationToken).AsTask();
        inner.Fail();

        await FluentActions.Awaiting(() => writing).Should().ThrowAsync<IOException>();
        document.GetObject(1).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void It_writes_as_the_callers_stream_does_and_neither_reads_nor_seeks()
    {
        using var document = new PdfReader().Open(CancellationTests.File("sound"));
        using var stream = new SaveOutputStream(new MemoryStream([], writable: false), document);

        stream.CanWrite.Should().BeFalse();
        stream.CanRead.Should().BeFalse();
        stream.CanSeek.Should().BeFalse();
        FluentActions.Invoking(() => stream.Length).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.Position).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.Position = 0).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.Read(new byte[1], 0, 1)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.SetLength(0)).Should().Throw<NotSupportedException>();
    }

    /// <summary>A stream whose asynchronous writes and flushes, while <see cref="Wait"/> is set, complete when released.</summary>
    private sealed class WaitingStream : MemoryStream
    {
        private TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Wait { get; set; }

        public void Release()
        {
            var gate = _gate;
            _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            gate.SetResult();
        }

        public void Fail() => _gate.SetException(new IOException("The output failed."));

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Wait)
            {
                await _gate.Task;
            }

            await base.WriteAsync(buffer, cancellationToken);
        }

        public override async Task FlushAsync(CancellationToken cancellationToken)
        {
            if (Wait)
            {
                await _gate.Task;
            }

            await base.FlushAsync(cancellationToken);
        }
    }
}
