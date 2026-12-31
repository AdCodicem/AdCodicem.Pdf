using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The fonts read last: the pages of a document share theirs, and the text of one goes from one to another.</summary>
/// <param name="weigh">Weighs each font read, which a file may have every page read again.</param>
internal sealed class ShownFonts(Action<long> weigh)
{
    /// <summary>How much those kept weigh: more than the fonts of a page, but in a file made to have them hold much.</summary>
    private const long Most = 1L << 26;

    /// <summary>The fonts, by their object, or by their dictionary where it is written in what names it.</summary>
    private readonly Dictionary<(PdfObjectId Id, PdfDictionary? Written), ShownFont> _read = [];
    private long _weight;

    /// <summary>Gives the font <paramref name="raw"/> is or names; null where it is none.</summary>
    public ShownFont? Of(PdfObject? raw)
    {
        var key = raw is PdfReference { Id: var id } ? (id, null) : (default(PdfObjectId), raw as PdfDictionary);

        if (!_read.TryGetValue(key, out var font) && raw.AsDictionary() is { } dictionary)
        {
            font = ShownFont.Of(dictionary);
            weigh(font.Weight);
            _weight += font.Weight;

            if (_weight > Most)
            {
                _read.Clear();
                _weight = font.Weight;
            }

            _read.Add(key, font);
        }

        return font;
    }
}
