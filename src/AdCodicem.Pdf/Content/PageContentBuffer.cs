using System.Buffers;
using System.IO.Compression;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// The content of the page being drawn, compressed as it is written, and held until the page finishes: a file takes one stream at a time,
/// and a form may be added while a page is drawn. One serves every page of a document.
/// </summary>
internal sealed class PageContentBuffer(bool compress) : IBufferWriter<byte>, IDisposable
{
    /// <summary>What is gathered before it is compressed, in bytes.</summary>
    private const int ChunkLength = 16 * 1024;

    private readonly bool _compress = compress;
    private readonly MemoryStream _data = new();
    private byte[] _chunk = new byte[ChunkLength];
    private int _pending;
    private ZLibStream? _deflate;
    private bool _isDisposed;

    /// <summary>Gets how many bytes were written since the last <see cref="Clear"/>, before they are compressed.</summary>
    public int Length { get; private set; }

    /// <inheritdoc/>
    public void Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _chunk.Length - _pending);
        _pending += count;
        Length += count;
    }

    /// <inheritdoc/>
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        MakeRoom(sizeHint);
        return _chunk.AsMemory(_pending);
    }

    /// <inheritdoc/>
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        MakeRoom(sizeHint);
        return _chunk.AsSpan(_pending);
    }

    /// <summary>Gives the page's data, as its stream holds it, until <see cref="Clear"/>.</summary>
    public ReadOnlySpan<byte> Finish()
    {
        Drain();
        _deflate?.Dispose();
        _deflate = null;
        return _data.GetBuffer().AsSpan(0, (int)_data.Length);
    }

    /// <summary>Starts the next page's.</summary>
    public void Clear()
    {
        _data.SetLength(0);
        Length = 0;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _isDisposed = true;
        _deflate?.Dispose();
        _deflate = null;

        // A caller may keep the document, and the page it was drawing: what they grew to is not kept with them.
        _data.SetLength(0);
        _data.Capacity = 0;
        _data.Dispose();
        (_chunk, _pending) = ([], 0);
    }

    private void MakeRoom(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        ObjectDisposedException.ThrowIf(_isDisposed, typeof(IPdfDocumentWriter));
        var size = Math.Max(sizeHint, 1);

        if (_chunk.Length - _pending >= size)
        {
            return;
        }

        Drain();

        if (_chunk.Length < size)
        {
            _chunk = new byte[size];
        }
    }

    private void Drain()
    {
        if (_compress)
        {
            _deflate ??= new ZLibStream(_data, CompressionLevel.Optimal, leaveOpen: true);
            _deflate.Write(_chunk, 0, _pending);
        }
        else
        {
            _data.Write(_chunk, 0, _pending);
        }

        _pending = 0;
    }
}
