namespace AdCodicem.Pdf.IO;

/// <summary>
/// A range of another source, which it reads and never closes: a file stored uncompressed in another, read in place. A window
/// of a window reads the source itself, so that files nested to any depth are each one read away.
/// </summary>
internal sealed class SourceWindow : PdfFileSource
{
    private readonly PdfFileSource _source;
    private readonly long _start;

    /// <summary>Initializes the window of <paramref name="length"/> bytes at <paramref name="start"/>.</summary>
    public SourceWindow(PdfFileSource source, long start, long length)
    {
        (_source, _start) = source is SourceWindow window ? (window._source, window._start + start) : (source, start);
        Length = length;
    }

    /// <inheritdoc/>
    public override long Length { get; }

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer) =>
        offset < 0 || offset >= Length ? 0 : _source.Read(_start + offset, buffer[..(int)Math.Min(buffer.Length, Length - offset)]);

    /// <summary>Tells whether the window is one of <paramref name="source"/>, and ends at <paramref name="end"/>.</summary>
    public bool EndsAt(PdfFileSource? source, long end) => ReferenceEquals(_source, source) && _start + Length == end;

    private protected override bool TryGetMemory(long offset, int length, out ReadOnlyMemory<byte> memory) =>
        _source.TryLend(_start + offset, length, out memory);
}
