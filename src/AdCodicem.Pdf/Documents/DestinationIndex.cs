using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The named destinations of a document split, read once for all its parts (<see cref="DocumentReads.Destinations"/>): what each
/// is and the page it leads to, so that a part keeps its own without reading the others.
/// </summary>
/// <remarks>
/// It holds what one part held as it read them: as many as the walk of a name tree gives, which <see cref="NameTreeReader"/>
/// bounds, and the entries of the catalog's <c>/Dests</c>, one object of <see cref="PdfReaderLimits.MaxObjectLength"/> at most.
/// Where each leads is read through a map of the whole document, each page copied to itself, so that a part decides as the
/// reading of its own would.
/// </remarks>
internal sealed class DestinationIndex
{
    private DestinationIndex(DestinationMap.Document whole, PageEntries pages, List<Entry> entries, HashSet<string> texts)
    {
        Whole = whole;
        Pages = pages;
        Entries = entries;
        Texts = texts;
    }

    /// <summary>Gets the pages of the whole document, each to itself, and where each of its names leads.</summary>
    public DestinationMap.Document Whole { get; }

    /// <summary>Gets the entries of <see cref="Entries"/> each part keeps.</summary>
    public PageEntries Pages { get; }

    /// <summary>Gets the named destinations, the name tree's then the catalog's <c>/Dests</c>.</summary>
    public List<Entry> Entries { get; }

    /// <summary>Gets the text of every key.</summary>
    public HashSet<string> Texts { get; }

    /// <summary>Reads the named destinations of <paramref name="document"/>.</summary>
    /// <param name="document">The document split.</param>
    /// <param name="catalog">Its catalog.</param>
    /// <param name="list">Its pages.</param>
    /// <param name="indexes">The pages' places, where they were worked out already.</param>
    public static DestinationIndex Read(PdfDocument document, PdfDictionary catalog, PageList list, Dictionary<PdfObjectId, int>? indexes)
    {
        var copied = new Dictionary<PdfObjectId, PdfObjectId>(list.Count);
        var whole = new DestinationMap.Document(list, copied, indexes);

        foreach (var page in whole.Indexes.Keys)
        {
            copied.Add(page, page);
        }

        var map = new DestinationMap(document.Reader, list, whole, [], null);
        var index = new DestinationIndex(whole, new PageEntries(whole.Indexes, list.Count), [], new HashSet<string>(StringComparer.Ordinal));
        var looked = new Dictionary<PdfObjectId, (bool Explicitly, Landing Landing)>();

        if (catalog.GetDictionary(PdfName.Names) is { } names && names.GetRaw(PdfName.Dests) is { } tree)
        {
            foreach (var (key, value) in NameTreeReader.Read(document, tree, PdfName.Dests))
            {
                document.Reader.Monitor.Check();
                index.Add(map, new Entry(key, DestinationMap.Key(key), key, value, TextOf(value)), looked);
            }
        }

        if (catalog.GetDictionary(PdfName.Dests) is { } dests)
        {
            foreach (var (key, value) in dests)
            {
                document.Reader.Monitor.Check();
                index.Add(map, new Entry(key, key.Value, new PdfString(Encoding.Latin1.GetBytes(key.Value)), value, TextOf(value)), looked);
            }
        }

        return index;
    }

    private static long TextOf(PdfObject value) => value is PdfReference ? 0 : DocumentReads.Weigh(value).Text;

    private void Add(DestinationMap map, Entry entry, Dictionary<PdfObjectId, (bool Explicitly, Landing Landing)> looked)
    {
        var (_, landing) = map.Look(entry.Value, looked);
        var lands = landing.Fate == DestinationFate.Kept;
        map.Name(entry.Name is PdfName, entry.Key, lands ? entry.Written : null, landing.Page, landing.Target);
        Entries.Add(entry);
        _ = Texts.Add(NameKeys.TextOf(entry.Key));

        if (landing.Target.Number > 0)
        {
            Pages.Add(landing.Target);
        }
        else
        {
            Pages.Add(kept: lands);
        }
    }

    /// <summary>A named destination.</summary>
    /// <param name="Name">The key, a name of <c>/Dests</c> or a string of the name tree.</param>
    /// <param name="Key">The key's bytes, a character each.</param>
    /// <param name="Written">The key as a name tree holds it, a string.</param>
    /// <param name="Value">The value, as the document holds it.</param>
    /// <param name="Text">The bytes of text the value holds, where it is no object of its own.</param>
    internal readonly record struct Entry(PdfObject Name, string Key, PdfString Written, PdfObject Value, long Text);
}
