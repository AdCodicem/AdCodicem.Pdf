using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What the parts of a split share, which makes many copies of pages of one document unchanged between them
/// (<see cref="AssemblySettings.Reads"/>): what a copy reads of every page, and of the outline, the named
/// destinations, the form's fields, the structure and the metadata, read once for them all; and how much of the document they
/// read, each part reading the rest of its catalog whole, which <see cref="PdfReaderLimits.MaxSplitCatalogEntries"/> bounds.
/// </summary>
/// <remarks>
/// The work is counted where every read of an object passes, the document's <see cref="PdfDocument.GetObject(PdfObjectId)"/>,
/// rather than in each walk, so that a structure no one thought of counts as well: an object is weighed once a part by the
/// values it holds, whatever walks them, and each time it is read again by a share of them and by the text it holds, which a merge may decode again.
/// The weights follow the time each kind of work takes, so that a bound on the entries bounds the time.
/// What no read of an object shows — an object parsed again, data decoded, hashed or copied — is counted by its length, and what a
/// part goes over of what they share, by the entry.
/// </remarks>
internal sealed class DocumentReads
{
    /// <summary>What an entry of <see cref="PdfReaderLimits.MaxSplitCatalogEntries"/> weighs.</summary>
    internal const int EntryWeight = 16;

    /// <summary>The most entries a part's report lists of each code that says what of the document's catalog the part does not hold.</summary>
    internal const int MaxListed = 10;

    /// <summary>What an object weighs the first time a part reads it, and what a dictionary or an array written in it weighs.</summary>
    private const int ObjectWeight = 8;

    /// <summary>What an object read again by the same part weighs, besides its text.</summary>
    private const int AgainWeight = 4;

    /// <summary>What share of the values an object holds weighs when the same part reads it again: they may be walked again, no more.</summary>
    private const int AgainShare = 16;

    /// <summary>What the values written in an object weigh together before they count: more than a structure element's or a field's do.</summary>
    private const int FreeWeight = 128;

    /// <summary>How many entries of a dictionary weigh as an array's items do.</summary>
    private const int FewKeys = 16;

    /// <summary>What each entry of a dictionary weighs past the first few: a merge keys it, and may rename and report it.</summary>
    private const int KeyWeight = 16;

    /// <summary>What each item of an array weighs.</summary>
    private const int ItemWeight = 2;

    /// <summary>
    /// What a signature a part's pages alone hold weighs, a thousand entries: the plan keeps it for each part that shows it,
    /// where a document has a few.
    /// </summary>
    private const int SignatureWeight = 1000 * EntryWeight;

    /// <summary>What an item of a list the parts share — a field of the form's tree, an element of a parent tree's array — weighs each time a part goes over it.</summary>
    private const int NodeWeight = 4;

    /// <summary>The bytes of objects parsed, or of an object's text, that weigh 1.</summary>
    private const int TextPerWeight = 16;

    /// <summary>The bytes of metadata parsed as XML that weigh 1.</summary>
    private const int MetadataPerWeight = 4;

    /// <summary>The bytes of page content read token by token that weigh 1.</summary>
    private const int ContentPerWeight = 4;

    /// <summary>The bytes of data decoded, hashed or copied that weigh 1.</summary>
    private const int DataPerWeight = 64;

    /// <summary>The weight of each object read, by its number, and the last part that read it.</summary>
    private readonly Dictionary<int, (int Part, long Values, long Text)> _objects = new(SeededComparer.Instance);

    /// <summary>What each value a page inherits weighs, by the value itself: as many as the page tree has nodes, at most four each.</summary>
    private readonly Dictionary<PdfObject, long> _inherited = new(ReferenceEqualityComparer.Instance);

    private int _part;
    private long _weight;
    private (DocumentReads? Counting, long Text, long Data) _before;

    /// <summary>Gets or sets the pages, which a copy does not follow into, and the page tree's nodes and catalog, which it never copies.</summary>
    public (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural)? Sets { get; set; }

    /// <summary>Gets or sets what the form's merge reads of the document: what is no field, and where the annotations lie.</summary>
    public AcroFormMerge.Shared? Form { get; set; }

    /// <summary>Gets or sets each page's index, which a destination is looked up by.</summary>
    public Dictionary<PdfObjectId, int>? Indexes { get; set; }

    /// <summary>
    /// Gets or sets what the parts so far spent finding the resources their pages use, which one
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> bounds for them all (<see cref="PdfResourceUsage"/>).
    /// </summary>
    public long Searched { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a part held more to find the resources its pages use than
    /// <see cref="PdfReaderLimits.MaxResourceSearchMemory"/> lets it, which is reported once for them all.
    /// </summary>
    public bool SearchFilled { get; set; }

    /// <summary>
    /// Gets or sets how far the pages of the part being written leave unused resources behind, as when it was measured; null
    /// where the search finds how far it goes. A part pruned further than when it was measured may be longer:
    /// each page pruned is written with resources of its own.
    /// </summary>
    public PruneExtent? PruneUntil { get; set; }

    /// <summary>
    /// Gets or sets how far the pages of the last part left unused resources behind, where something ended it: the bound of
    /// <see cref="Searched"/> spent, or more than <see cref="PdfReaderLimits.MaxResourceSearchMemory"/> held; null where nothing did.
    /// </summary>
    public PruneExtent? PrunedUntil { get; set; }

    /// <summary>
    /// Gets or sets what the structure tree holds, in numbers only: as many elements as the document's objects write, whose
    /// number <see cref="PdfReaderLimits.MaxIndexEntries"/> bounds, and each one's length <see cref="PdfReaderLimits.MaxObjectLength"/>.
    /// </summary>
    public StructureIndex? Structure { get; set; }

    /// <summary>Gets or sets the named destinations, by the page each leads to.</summary>
    public DestinationIndex? Destinations { get; set; }

    /// <summary>Gets or sets the outline's items, by the page each leads to; null for a split whose parts are each given their own.</summary>
    public OutlineIndex? Outline { get; set; }

    /// <summary>
    /// Gets how many entries of each code the part's report has besides those it lists, of what the document's catalog holds and
    /// the part does not: a merge lists <see cref="MaxListed"/> of a code, and counts the others without reading what they say.
    /// </summary>
    public Dictionary<PdfOperationCode, int> Unlisted { get; } = [];

    /// <summary>
    /// Gets or sets the catalog's metadata as it reads: its bytes and its text, which
    /// <see cref="PdfReaderLimits.MaxDecodedStreamLength"/> bounds, and which each part held as it read them.
    /// </summary>
    public MetadataMerge.Read? Metadata { get; set; }

    /// <summary>Gets how many entries the parts read so far.</summary>
    internal long Entries => _weight / EntryWeight;

    /// <summary>Starts a part of <paramref name="document"/>, whose reads count until <see cref="End"/>: each object it reads weighs whole again.</summary>
    public void Start(PdfDocument document)
    {
        _part++;
        Unlisted.Clear();
        _before = (document.SplitReads, document.Reader.TextRead, document.Reader.Guard.Decoded);
        document.SplitReads = this;
    }

    /// <summary>Ends the part <see cref="Start"/> started, the reads of <paramref name="document"/> counted again by what counted them before.</summary>
    public void End(PdfDocument document)
    {
        CountParsed(document.Reader.TextRead - _before.Text);
        CountData(document.Reader.Guard.Decoded - _before.Data);
        document.SplitReads = _before.Counting;
    }

    /// <summary>Counts <paramref name="count"/> entries of <paramref name="code"/> the part's report has besides those it lists.</summary>
    public void CountUnlisted(PdfOperationCode code, int count)
    {
        if (count > 0)
        {
            Unlisted[code] = count;
        }
    }

    /// <summary>Counts <paramref name="count"/> signatures a part's pages hold that the form does not.</summary>
    public void CountSignatures(int count) => _weight += (long)count * SignatureWeight;

    /// <summary>Counts a read of object <paramref name="number"/>, which gave <paramref name="value"/>.</summary>
    public void CountObject(int number, PdfObject value)
    {
        if (!_objects.TryGetValue(number, out var known))
        {
            (known.Values, known.Text) = Weigh(value);
        }

        _weight += (known.Part == _part ? AgainWeight + (known.Values / AgainShare) : ObjectWeight + known.Values) + (known.Text / TextPerWeight);
        _objects[number] = known with { Part = _part };
    }

    /// <summary>
    /// Counts <paramref name="value"/>, which a node of the page tree holds, looked at or written for a page that inherits it:
    /// written in the node, it is written again in each page; one an object holds counts as that object's.
    /// </summary>
    public void CountInherited(PdfObject value)
    {
        if (!_inherited.TryGetValue(value, out var weight))
        {
            var (values, text) = Weigh(value);
            weight = values + (text / TextPerWeight);
            _inherited[value] = weight;
        }

        _weight += weight;
    }

    /// <summary>Counts <paramref name="count"/> items of a list the parts share, which a part goes over without reading them again.</summary>
    public void CountNodes(int count) => _weight += (long)count * NodeWeight;

    /// <summary>
    /// Counts a named destination of those the parts share, whose key and value hold <paramref name="text"/> bytes, as a part takes
    /// it in: it keys it, writes it or reports it, without reading it again.
    /// </summary>
    public void CountDestination(long text) => _weight += KeyWeight + (text / TextPerWeight);

    /// <summary>Counts <paramref name="length"/> bytes of objects parsed.</summary>
    public void CountParsed(long length) => _weight += length / TextPerWeight;

    /// <summary>Counts <paramref name="length"/> bytes of metadata parsed.</summary>
    public void CountMetadata(long length) => _weight += length / MetadataPerWeight;

    /// <summary>Counts <paramref name="length"/> bytes of page content read token by token, and a fixed cost for the stream.</summary>
    public void CountContent(long length) => _weight += ObjectWeight + (length / ContentPerWeight);

    /// <summary>Counts <paramref name="length"/> bytes of data decoded, hashed or copied.</summary>
    public void CountData(long length) => _weight += length / DataPerWeight;

    /// <summary>Refuses the split once its parts read more than the bound of <paramref name="guard"/>.</summary>
    /// <exception cref="PdfLimitExceededException">The parts read more than the bound.</exception>
    public void ThrowIfPast(PdfLimitGuard guard)
    {
        var bound = guard.Bound(PdfLimit.SplitCatalog);

        if (bound != int.MaxValue && Entries > bound)
        {
            throw guard.Refusal(PdfLimit.SplitCatalog, $"The parts of a split read more than {CountText.Of(bound, "entry", "entries")} of the document: the content of its pages, or the lists its catalog holds, which each part goes over.");
        }
    }

    /// <summary>Gives what the values written in <paramref name="value"/> weigh, and how many bytes of text, a name's or a string's, they hold.</summary>
    internal static (long Values, long Text) Weigh(PdfObject value)
    {
        long values = 0;
        long text = 0;
        var pending = new Stack<PdfObject>();
        Add(value);

        while (pending.TryPop(out var container))
        {
            switch (container)
            {
                case PdfDictionary dictionary:
                    values += ObjectWeight + ((long)Math.Min(dictionary.Count, FewKeys) * ItemWeight) + (Math.Max(0L, dictionary.Count - FewKeys) * KeyWeight);

                    foreach (var (key, entry) in dictionary)
                    {
                        text += key.Value.Length;
                        Add(entry);
                    }

                    break;
                case PdfArray array:
                    values += ObjectWeight + ((long)array.Count * ItemWeight);

                    foreach (var item in array)
                    {
                        Add(item);
                    }

                    break;
            }
        }

        return (Math.Max(0, values - FreeWeight), text);

        void Add(PdfObject held)
        {
            switch (held)
            {
                case PdfString written:
                    text += written.Bytes.Length;
                    break;
                case PdfName name:
                    text += name.Value.Length;
                    break;
                case PdfStream stream:
                    pending.Push(stream.Dictionary);
                    break;
                case PdfDictionary or PdfArray:
                    pending.Push(held);
                    break;
            }
        }
    }
}
