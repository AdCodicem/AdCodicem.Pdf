using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>A source in memory that runs a caller's action once, from inside the next read made of it.</summary>
internal sealed class CallbackSource(byte[] data) : PdfFileSource
{
    private readonly PdfFileSource _inner = FromMemory(data);

    /// <summary>Gets or sets what the next read runs before it reads, once: it is cleared as it starts.</summary>
    public Action? OnNextRead { get; set; }

    /// <summary>Gets or sets a value indicating whether a read fails, with <see cref="IOException"/>, after the action ran.</summary>
    public bool Failing { get; set; }

    public override long Length => _inner.Length;

    public override int Read(long offset, Span<byte> buffer)
    {
        if (OnNextRead is { } action)
        {
            OnNextRead = null;
            action();
        }
        else if (Failing)
        {
            throw new IOException("The source failed.");
        }

        return _inner.Read(offset, buffer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
