using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>The measures of the faces used last, as many as <paramref name="capacity"/> has room for and one at least.</summary>
/// <param name="guard">The guards the fonts are read under.</param>
/// <param name="capacity">What they hold at most together (<see cref="FontMeasures.Size"/>), in bytes.</param>
internal sealed class FontMeasuresCache(PdfLimitGuard guard, long capacity)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<RegisteredFont, LinkedListNode<(RegisteredFont Font, FontMeasures Measures)>> _places = [];

    /// <summary>The measures held, the one used last at the end.</summary>
    private readonly LinkedList<(RegisteredFont Font, FontMeasures Measures)> _held = [];
    private long _size;

    /// <summary>Gets how many faces' measures are held.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _held.Count;
            }
        }
    }

    /// <summary>Gives the measures of a face, read where they are not held.</summary>
    /// <exception cref="IOException">The font file can no longer be read.</exception>
    /// <exception cref="Diagnostics.PdfFontFormatException">The font file no longer holds the font.</exception>
    public FontMeasures Get(RegisteredFont font)
    {
        if (Find(font) is { } held)
        {
            return held;
        }

        // One thread reads a face, and holds back those that ask for it alone.
        lock (font.Reading)
        {
            if (Find(font) is { } other)
            {
                return other;
            }

            var read = font.ReadMeasures(guard);

            lock (_lock)
            {
                _places.Add(font, _held.AddLast((font, read)));
                _size += read.Size;

                while (_size > capacity && _held.Count > 1)
                {
                    var (first, measures) = _held.First!.Value;
                    _held.RemoveFirst();
                    _places.Remove(first);
                    _size -= measures.Size;
                }
            }

            return read;
        }
    }

    private FontMeasures? Find(RegisteredFont font)
    {
        lock (_lock)
        {
            if (!_places.TryGetValue(font, out var place))
            {
                return null;
            }

            _held.Remove(place);
            _held.AddLast(place);
            return place.Value.Measures;
        }
    }
}
