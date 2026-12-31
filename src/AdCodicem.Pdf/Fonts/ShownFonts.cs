using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The fonts read last: the pages of a document share theirs.</summary>
/// <param name="weigh">Weighs each font read, which a file may have every page read again.</param>
internal sealed class ShownFonts(Action<long> weigh)
{
    /// <summary>How many are kept: more than a page uses, but in a file that would have each page read them all.</summary>
    private const int Most = 64;

    /// <summary>The fonts, by their object, or by their dictionary where it is written in what names it.</summary>
    private readonly Dictionary<(PdfObjectId Id, PdfDictionary? Written), ShownFont> _read = [];

    /// <summary>Gives the font <paramref name="raw"/> is or names; null where it is none.</summary>
    public ShownFont? Of(PdfObject? raw)
    {
        var key = raw is PdfReference { Id: var id } ? (id, null) : (default(PdfObjectId), raw as PdfDictionary);

        if (!_read.TryGetValue(key, out var font) && raw.AsDictionary() is { } dictionary)
        {
            if (_read.Count == Most)
            {
                _read.Clear();
            }

            font = ShownFont.Of(dictionary);
            weigh(font.Weight);
            _read.Add(key, font);
        }

        return font;
    }
}
