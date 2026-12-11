using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One dictionary that many pages are put together in, one after the other, as a save writes the pages a repair attaches
/// again (<see cref="PageReattachment"/>): taken empty for each, with no allocation once it has the room the pages need.
/// </summary>
/// <remarks>
/// Emptying a dictionary costs its room, not its entries: a dictionary grown for one page of a million entries would make
/// every page after it cost a million. One whose room is more than four times what the page needs, and some, is let go and a
/// new one taken in its place, so that each page costs what it holds whatever the pages before it held (#852).
/// </remarks>
internal sealed class PageScratch
{
    /// <summary>The room past four times what a page needs that the dictionary is kept with: a page's handful of entries.</summary>
    private const int Slack = 64;

    private PdfDictionary? _dictionary;

    /// <summary>The most entries the dictionary has held, its room.</summary>
    private int _room;

    /// <summary>Gives the dictionary empty, with room for <paramref name="entries"/> entries; valid until the next call.</summary>
    public PdfDictionary Take(int entries)
    {
        if (_dictionary is null || _room > (4L * entries) + Slack)
        {
            _dictionary = new PdfDictionary(entries);
            _room = entries;
            return _dictionary;
        }

        _dictionary.Clear();
        _room = Math.Max(_room, entries);
        return _dictionary;
    }
}
