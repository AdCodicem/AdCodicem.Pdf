using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>Reads computed data at the places a document asks for: forward from where the last read ended, or made again from its start.</summary>
/// <remarks>
/// The start of the data is kept, as much as a reader takes with the object before it: the reader asks for that window, then for
/// the data from its start, and would have it made twice, at the cost of a third of an interlaced image each time.
/// </remarks>
/// <param name="segment">The stretch of the document the data is.</param>
/// <param name="data">The data.</param>
/// <param name="file">The image file, which this reading does not own.</param>
internal sealed class ComputedReading(int segment, ImageComputedData data, PdfFileSource file) : IDisposable
{
    private readonly byte[] _start = new byte[(int)Math.Min(data.Length, PdfFileReader.InitialObjectWindow)];
    private int _kept;
    private Stream? _open;
    private long _position;

    /// <summary>Gets the stretch of the document the data is.</summary>
    public int Segment => segment;

    /// <summary>Reads into <paramref name="buffer"/> from <paramref name="offset"/>, a part of it at least where the data goes on there.</summary>
    /// <exception cref="IOException">The image file cannot be read.</exception>
    public int Read(long offset, Span<byte> buffer)
    {
        try
        {
            return ReadOpen(offset, buffer);
        }
        catch
        {
            // A stream a read failed in may be past what it did not give: the next read makes the data again.
            Close();
            throw;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => Close();

    private int ReadOpen(long offset, Span<byte> buffer)
    {
        if (offset < _kept)
        {
            var held = _start.AsSpan((int)offset, Math.Min(buffer.Length, _kept - (int)offset));
            held.CopyTo(buffer);
            return held.Length;
        }

        if (_open is null || _position > offset)
        {
            Close();
            _open = data.Open(file);
            _position = 0;
        }

        while (_position < offset)
        {
            if (Advance(buffer[..(int)Math.Min(buffer.Length, offset - _position)]) == 0)
            {
                return 0;
            }
        }

        var read = Advance(buffer);

        if (_position == data.Length)
        {
            Close();
        }

        return read;
    }

    private void Close()
    {
        _open?.Dispose();
        _open = null;
    }

    private int Advance(Span<byte> buffer)
    {
        var read = _open!.Read(buffer);

        if (_position == _kept && _kept < _start.Length)
        {
            var kept = Math.Min(read, _start.Length - _kept);
            buffer[..kept].CopyTo(_start.AsSpan(_kept));
            _kept += kept;
        }

        _position += read;
        return read;
    }
}
