using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>A Type 0 font, whose <c>/Encoding</c> divides a string into codes and gives the character of its CIDFont each shows.</summary>
internal sealed class CompositeShownFont : ShownFont
{
    private static readonly PdfName Encoding = PdfName.Get("Encoding");
    private static readonly PdfName DescendantFonts = PdfName.Get("DescendantFonts");
    private static readonly PdfName DW = PdfName.Get("DW");
    private static readonly PdfName W2 = PdfName.Get("W2");
    private static readonly PdfName DW2 = PdfName.Get("DW2");

    /// <summary>
    /// How many widths are read: a CIDFont has 65,536 characters at most (ISO 32000-1, table C.1), whose width a valid file gives once, where an array it names again and again
    /// gives as many as it likes.
    /// </summary>
    private const int MostWidths = 1 << 17;

    /// <summary>What a width kept weighs.</summary>
    private const int WidthCost = 24;

    private readonly CodeRangeMap _advances = new();
    private readonly double _default;
    private readonly FontCodeMap? _map;

    /// <summary>Reads the font.</summary>
    public CompositeShownFont(PdfDictionary font)
    {
        var encoding = font.Get(Encoding);
        _map = encoding is PdfStream stream ? FontCodeMap.Read(stream) : null;
        var name = (encoding as PdfName)?.Value;
        IsVertical = _map?.IsVertical ?? name?.EndsWith("-V", StringComparison.Ordinal) == true;
        IsIdentity = name is "Identity-H" or "Identity-V";
        var descendant = font.GetArray(DescendantFonts) is { Count: > 0 } fonts ? fonts[0].AsDictionary() : null;

        if (IsVertical)
        {
            _default = descendant.GetArray(DW2) is { Count: > 1 } both && both[1].AsNumber() is { } down ? down : -1000;
            Fill(descendant.GetArray(W2), 3);
        }
        else
        {
            _default = descendant.GetNumber(DW, 1000);
            Fill(descendant.GetArray(PdfName.W), 1);
        }
    }

    /// <inheritdoc/>
    public override bool IsVertical { get; }

    /// <inheritdoc/>
    public override long Weight => base.Weight + (_advances.Count * (long)WidthCost) + (_map?.Weight ?? 0);

    /// <summary>Gets whether it gives no more widths than are read.</summary>
    private bool IsWhole => _advances.Count < MostWidths;

    /// <summary>Gets whether each code is two bytes, which are the character's number.</summary>
    private bool IsIdentity { get; }

    /// <inheritdoc/>
    public override TextAdvance Measure(ReadOnlySpan<byte> codes)
    {
        var (sum, characters, spaces, isKnown) = (0d, 0L, 0L, IsWhole);

        if (_map is null && !IsIdentity)
        {
            // The library has none of the predefined CMaps' tables, all of East Asian scripts, where a character of two bytes is as wide as the size.
            return new TextAdvance(codes.Length / 2d * (_default / 1000), (codes.Length + 1) / 2, 0, IsKnown: codes.IsEmpty);
        }

        while (!codes.IsEmpty)
        {
            long character;
            int length;

            if (_map is null)
            {
                length = Math.Min(2, codes.Length);
                character = length == 2 ? (codes[0] << 8) | codes[1] : codes[0];
            }
            else
            {
                isKnown &= _map.TryRead(codes, out length, out character);
                spaces += length == 1 && codes[0] == ' ' ? 1 : 0;
            }

            sum += (_advances.TryFind(character, out var entry) ? entry.Value : _default) / 1000;
            characters++;
            codes = codes[length..];
        }

        return new TextAdvance(sum, characters, spaces, isKnown);
    }

    /// <summary>Reads <c>/W</c> or <c>/W2</c>: a first character and an array, or a first, a last and what each has.</summary>
    /// <param name="listed">The array.</param>
    /// <param name="each">How many numbers a character has, the first of which is its displacement.</param>
    private void Fill(PdfArray? listed, int each)
    {
        for (var i = 0; listed is not null && i + 1 < listed.Count && IsWhole;)
        {
            if (listed[i].AsInteger() is not { } first)
            {
                i++;
                continue;
            }

            if (listed.Resolved(i + 1) is PdfArray own)
            {
                for (var j = 0; j + each <= own.Count && IsWhole; j += each)
                {
                    _advances.Add(first, first, own[j].AsNumber() ?? _default);
                    first = unchecked(first + 1);
                }

                i += 2;
                continue;
            }

            if (i + 1 + each < listed.Count && listed[i + 1].AsInteger() is { } last)
            {
                _advances.Add(first, last, listed[i + 2].AsNumber() ?? _default);
            }

            i += 2 + each;
        }
    }
}
