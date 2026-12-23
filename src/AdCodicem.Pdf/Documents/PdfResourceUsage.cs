using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Finds the resources the content of a page copied can reach, and gives the resource dictionaries the copy writes in place
/// of its source's: the entries whose name no content writes left out (M07, slice 2).
/// </summary>
/// <remarks>
/// <para>
/// <b>Conservative by construction.</b> A name starts at a solidus, whatever holds it, so the scan takes every solidus of a
/// content stream for one — in an operand, a property list, an inline image's dictionary or its data, a string, a comment —,
/// and keeps the resources of that name in every category. It reads no operator and no token: no unknown operator, unbalanced
/// string or inline image whose end readers place differently can hide a name from it. A name kept for nothing costs bytes; one
/// lost would break the page.
/// </para>
/// <para>
/// <b>What holds content.</b> The page; the forms it draws and the appearances of its annotations; tiling patterns, Type 3
/// fonts, and the soft masks of graphics states. Each is pruned by its own content, from its own <c>/Resources</c>, once for the
/// part, from a queue rather than by recursion. Only what is kept is followed.
/// </para>
/// <para>
/// <b>Names that reach further.</b> Content whose holder gives no <c>/Resources</c>, or whose name is not among them, reads
/// its holder's holder's in some readers and the page's in others; a color space may name another. Such a name is kept
/// wherever it is met in the part from then on (<see cref="_spread"/>); a holder written before, for an earlier page, stays as
/// it was. A name the holder gives in one category is not looked for in another: only an invalid file needs either. A font a
/// field's <c>/DA</c> names is kept so too: readers that fill the field take it from the appearance where <c>/DR</c> lacks it. So are <c>DefaultGray</c>, <c>DefaultRGB</c> and
/// <c>DefaultCMYK</c>, which apply without being named (ISO 32000-1, 8.6.5.6). Only the seven categories a name selects from are
/// pruned; any other entry of <c>/Resources</c> is written as it is.
/// </para>
/// <para>
/// <b>When it does not know, it keeps.</b> A page whose content the reader does not decode whole keeps every resource it was given,
/// and is reported (<see cref="PdfOperationCode.ResourcesKept"/>); any other content it does not decode, whose names may reach
/// further, the <see cref="PdfReaderLimits.MaxContentCheckLength"/> spent, or more names that reach further than
/// <see cref="MaxSpread"/> holds, stop the pruning of the part there.
/// </para>
/// </remarks>
internal sealed class PdfResourceUsage(PdfObjectCopier copier, PdfObject? form, PdfLimitGuard guard, List<PdfOperationEntry> entries, int? part)
{
    /// <summary>
    /// The most <see cref="_spread"/> holds, a name counted as its length and <see cref="NameCost"/>. Real content holds a few
    /// dozen such names, a structure's tags most. It bounds no reading: past it, the part's resources are kept, and reported.
    /// </summary>
    internal const int MaxSpread = 64 * 1024;

    private const int NameCost = 16;

    /// <summary>What an entry of a resource dictionary weighs against the bound, about what a page writes for one it keeps.</summary>
    private const int EntryCost = 16;

    /// <summary>
    /// The deepest a color space names another: an indexed space over a separation whose alternate is an ICC profile's is three.
    /// No valid file nests past it, the base of an indexed space being no indexed space and an alternate no special one.
    /// </summary>
    private const int MaxSpaceDepth = 8;

    /// <summary>The objects a reference is followed through, as <see cref="PdfReference.Resolve"/> follows one.</summary>
    private const int MaxChain = 32;

    private static readonly PdfName ExtGState = PdfName.Get("ExtGState");
    private static readonly PdfName ColorSpace = PdfName.Get("ColorSpace");
    private static readonly PdfName Pattern = PdfName.Get("Pattern");
    private static readonly PdfName Shading = PdfName.Get("Shading");
    private static readonly PdfName Properties = PdfName.Get("Properties");
    private static readonly PdfName AP = PdfName.Get("AP");
    private static readonly PdfName DA = PdfName.Get("DA");
    private static readonly PdfName SMask = PdfName.Get("SMask");
    private static readonly PdfName G = PdfName.Get("G");
    private static readonly PdfName Group = PdfName.Get("Group");
    private static readonly PdfName CS = PdfName.Get("CS");
    private static readonly PdfName CharProcs = PdfName.Get("CharProcs");
    private static readonly PdfName Image = PdfName.Get("Image");
    private static readonly PdfName Indexed = PdfName.Get("Indexed");
    private static readonly PdfName I = PdfName.Get("I");
    private static readonly PdfName Separation = PdfName.Get("Separation");
    private static readonly PdfName DeviceN = PdfName.Get("DeviceN");
    private static readonly PdfName IccBased = PdfName.Get("ICCBased");
    private static readonly PdfName Alternate = PdfName.Get("Alternate");

    /// <summary>The categories of <c>/Resources</c> whose entries a name selects (ISO 32000-1, Table 33).</summary>
    private static readonly PdfName[] Categories = [ExtGState, ColorSpace, Pattern, Shading, PdfName.XObject, PdfName.Font, Properties];

    private static readonly string[] Implicit = ["DefaultGray", "DefaultRGB", "DefaultCMYK"];

    /// <summary>The names kept wherever the part's resources hold them, in the order they were met.</summary>
    private readonly List<string> _spread = [.. Implicit];

    private readonly HashSet<string> _spreadSet = new(Implicit, StringComparer.Ordinal);
    private int _spreadLength;

    /// <summary>The holders of content met, each scanned once.</summary>
    private readonly HashSet<PdfObjectId> _met = [];

    /// <summary>
    /// The annotations and the resources followed, by what they were followed as: what one leads to is kept for the whole part,
    /// so that an object every page lists is read once.
    /// </summary>
    private readonly HashSet<(PdfName Role, PdfObjectId Id)> _followed = [];

    /// <summary>The holders the page being pruned led to for the first time, the page first.</summary>
    private readonly List<Holder> _holders = [];

    /// <summary>The resources kept and not yet followed.</summary>
    private readonly Queue<(PdfName Category, PdfObject Value)> _queue = new();

    /// <summary>
    /// The entries of the last page's resources: pages that share one dictionary, as those that inherit it do, list it once.
    /// </summary>
    private Entries? _last;

    /// <summary>What the scan read, decoded and listed, against <see cref="PdfReaderLimits.MaxContentCheckLength"/>.</summary>
    private long _weighed;

    /// <summary>The direct values left to weigh of a resource.</summary>
    private readonly Stack<PdfObject> _direct = new();

    /// <summary>Where the last content scanned lies.</summary>
    private long _position;

    private bool _stopped;

    /// <summary>Whether the content of the page being pruned was reported not read whole.</summary>
    private bool _reported;

    private int _page;

    /// <summary>
    /// Gives the resources <paramref name="page"/> is written with in place of its own, or null where it keeps them as they
    /// are; what the holders it leads to are written with is given to the copier (<see cref="PdfObjectCopier.Prune"/>).
    /// </summary>
    /// <param name="page">The page, what it inherits made its own.</param>
    /// <param name="index">The page's index in the document written, for the report.</param>
    /// <exception cref="PdfLimitExceededException">
    /// A read was cut by a guard, or the bound was spent and the document asked to throw there.
    /// </exception>
    public PdfDictionary? Prune(PdfDictionary page, int index)
    {
        if (_stopped)
        {
            return null;
        }

        _page = index;
        _reported = false;

        if (StopIfSpent())
        {
            return null;
        }

        _holders.Clear();
        _queue.Clear();
        var root = Hold(default, page, share: true);
        Contents(root, page.GetRaw(PdfName.Contents));
        Space(Load(page.GetRaw(Group), out _) is PdfDictionary group ? group.GetRaw(CS) : null);
        Annotations(page.GetRaw(PdfName.Annots));
        Follow();

        if (_stopped)
        {
            return null;
        }

        for (var i = 1; i < _holders.Count; i++)
        {
            var holder = _holders[i];

            // A font written direct in its resources has no number to be written under: its own resources stay.
            if (holder.Id.Number > 0 && holder.Pruned() is { } pruned)
            {
                copier.Prune(holder.Id, pruned);
            }
        }

        return root.Pruned();
    }

    /// <summary>Follows what is kept until nothing more is: a name that reaches further, met late, keeps entries of holders scanned before.</summary>
    private void Follow()
    {
        var more = true;

        while (more && !_stopped)
        {
            while (!_stopped && _queue.TryDequeue(out var kept))
            {
                copier.Check();
                Reach(kept.Category, kept.Value);
            }

            more = false;

            // Following grows the names that reach further, never the holders while they are given them.
            foreach (var holder in _holders)
            {
                for (; holder.Spread < _spread.Count; holder.Spread++)
                {
                    more |= Keep(holder, _spread[holder.Spread]);
                }
            }
        }
    }

    /// <summary>Follows resource <paramref name="value"/> of <paramref name="category"/> to the content and the color spaces it leads to.</summary>
    private void Reach(PdfName category, PdfObject value)
    {
        var loaded = Load(value, out var id, once: category);
        var dictionary = loaded switch
        {
            PdfDictionary direct => direct,
            PdfStream stream => stream.Dictionary,
            _ => null,
        };

        if (category == ColorSpace)
        {
            Space(loaded);
        }
        else if (dictionary is null)
        {
            return;
        }
        else if (category == Shading || (category == PdfName.XObject && dictionary.GetRaw(PdfName.Subtype)?.Resolve() is PdfName subtype && subtype == Image))
        {
            Space(dictionary.GetRaw(ColorSpace));
        }
        else if (loaded is PdfStream content && (category == PdfName.XObject || category == Pattern))
        {
            if (Enter(id, dictionary) is { } holder)
            {
                Scan(holder, content);
                Space(Load(dictionary.GetRaw(Group), out _) is PdfDictionary group ? group.GetRaw(CS) : null);
            }
        }
        else if (category == Pattern)
        {
            Kept(ExtGState, dictionary.GetRaw(ExtGState));
            Kept(Shading, dictionary.GetRaw(Shading));
        }
        else if (category == ExtGState)
        {
            Kept(PdfName.XObject, Load(dictionary.GetRaw(SMask), out _) is PdfDictionary mask ? mask.GetRaw(G) : null);
            Kept(PdfName.Font, Load(dictionary.GetRaw(PdfName.Font), out _) is PdfArray { Count: > 0 } font ? font[0] : null);
        }
        else if (category == PdfName.Font && Load(dictionary.GetRaw(CharProcs), out _) is PdfDictionary glyphs && Enter(id, dictionary) is { } type3)
        {
            Weigh(glyphs.Count * (long)EntryCost);

            foreach (var (_, glyph) in glyphs)
            {
                Contents(type3, glyph);
            }
        }
    }

    private void Kept(PdfName category, PdfObject? value)
    {
        if (value is not null)
        {
            _queue.Enqueue((category, value));
        }
    }

    /// <summary>Has the appearances of the annotations of a page followed: each a form, or a dictionary of them by state.</summary>
    private void Annotations(PdfObject? value)
    {
        if (Load(value, out _, once: PdfName.Annots) is not PdfArray annotations)
        {
            return;
        }

        Weigh(annotations.Count * (long)EntryCost);

        for (var i = 0; i < annotations.Count && !_stopped; i++)
        {
            if (Load(annotations[i], out _, once: AP) is not PdfDictionary annotation || Load(annotation.GetRaw(AP), out _) is not PdfDictionary appearances)
            {
                continue;
            }

            DefaultAppearance(annotation);

            foreach (var (_, appearance) in appearances)
            {
                if (Load(appearance, out _) is PdfDictionary states)
                {
                    Weigh(states.Count * (long)EntryCost);

                    foreach (var (_, state) in states)
                    {
                        Kept(PdfName.XObject, state);
                    }
                }
                else
                {
                    Kept(PdfName.XObject, appearance);
                }
            }
        }
    }

    /// <summary>
    /// Has the names of the default appearance of an annotation kept wherever they are met: its own, or the one it inherits,
    /// from a field above it or from the form.
    /// </summary>
    private void DefaultAppearance(PdfDictionary annotation)
    {
        for (var field = annotation; field is not null; field = Load(field.GetRaw(PdfName.Parent), out _, once: DA) as PdfDictionary)
        {
            if (Load(field.GetRaw(DA), out _) is PdfString own)
            {
                Appearance(own);
                return;
            }
        }

        if (Load(form, out _, once: DA) is PdfDictionary fields && Load(fields.GetRaw(DA), out _) is PdfString shared)
        {
            Appearance(shared);
        }
    }

    private void Appearance(PdfString value)
    {
        Weigh(value.Length);
        _ = Names(null, value.Bytes.Span);
    }

    /// <summary>Has the names a color space names another by kept wherever they are met: an image's, or one of the resources'.</summary>
    private void Space(PdfObject? value)
    {
        for (var depth = 0; depth < MaxSpaceDepth && value is not null; depth++)
        {
            switch (Load(value, out _))
            {
                case PdfName name:
                    Reaching(name.Value);
                    return;
                case PdfArray { Count: > 1 } array when Load(array[0], out _) is PdfName family:
                    value = family == Indexed || family == I || family == Pattern ? array[1]
                        : (family == Separation || family == DeviceN) && array.Count > 2 ? array[2]
                        : family == IccBased && Load(array[1], out _) is PdfStream profile ? profile.Dictionary.GetRaw(Alternate)
                        : null;
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>Gives the holder of content object <paramref name="id"/> is, or null where the part met it already.</summary>
    private Holder? Enter(PdfObjectId id, PdfDictionary dictionary) =>
        id.Number > 0 && !_met.Add(id) ? null : Hold(id, dictionary, share: false);

    /// <summary>Lists the resources of <paramref name="holder"/>'s dictionary, those that apply without being named kept.</summary>
    private Holder Hold(PdfObjectId id, PdfDictionary holder, bool share)
    {
        var raw = holder.GetRaw(PdfName.Resources);
        Entries? listed = null;

        if (Load(raw, out var from) is PdfDictionary resources)
        {
            if (share && _last is { } last && (from.Number > 0 ? last.Id == from : ReferenceEquals(last.Source, resources)))
            {
                listed = last;
            }
            else
            {
                listed = List(from, resources);

                if (share)
                {
                    _last = listed;
                }
            }

            // What a page writes of it is no more, whatever it keeps: the dictionaries written for pages that share one are
            // bounded with the content read.
            Weigh(listed.Weight);
        }

        var held = new Holder(id, listed);
        _holders.Add(held);
        return held;
    }

    private Entries List(PdfObjectId id, PdfDictionary resources)
    {
        var listed = new Entries(id, resources);

        for (var c = 0; c < Categories.Length; c++)
        {
            if (Load(resources.GetRaw(Categories[c]), out _) is PdfDictionary category)
            {
                foreach (var (name, value) in category)
                {
                    listed.Add(c, name, value, WeightOf(name, value));
                }
            }
        }

        return listed;
    }

    /// <summary>Scans the content <paramref name="value"/> gives <paramref name="holder"/>: a stream, or an array of them read as one.</summary>
    private void Contents(Holder holder, PdfObject? value)
    {
        switch (Load(value, out _))
        {
            case PdfNull:
                break;
            case PdfStream stream:
                _ = Scan(holder, stream);
                break;
            case PdfArray pieces:
                Weigh(pieces.Count * (long)EntryCost);
                var cut = false;

                for (var i = 0; i < pieces.Count && !_stopped; i++)
                {
                    switch (Load(pieces[i], out _))
                    {
                        case PdfNull:
                            break;
                        case PdfStream piece:
                            cut = Scan(holder, piece, cut);
                            break;
                        default:
                            Unread(holder, "holds a value that is no stream");
                            break;
                    }
                }

                break;
            default:
                Unread(holder, "is no stream");
                break;
        }
    }

    /// <summary>
    /// Keeps the resources of <paramref name="holder"/> whose name <paramref name="stream"/> writes.
    /// </summary>
    /// <param name="holder">What the content is read under.</param>
    /// <param name="stream">The content.</param>
    /// <param name="cut">Whether the stream before it ended in a name, which some readers go on reading here.</param>
    /// <returns>Whether the content ends in a name.</returns>
    private bool Scan(Holder holder, PdfStream stream, bool cut = false)
    {
        if (_stopped)
        {
            return false;
        }

        copier.Check();
        _position = stream.Data.Position;

        if (StopIfSpent())
        {
            return false;
        }

        Weigh(stream.Data.Length);
        var whole = PdfFilterPipeline.TryDecodeWhole(stream, out var decoded, out var produced);
        Weigh(produced);

        if (!whole)
        {
            Unread(holder, "does not decode whole");
            return false;
        }

        var data = decoded.Span;

        if (data.IsEmpty)
        {
            return cut;
        }

        // Readers that join the streams with no white space between them read one name where others read two.
        if (cut && PdfCharacters.IsRegular(data[0]))
        {
            KeepAll(holder);
        }

        return Names(holder, data);
    }

    /// <summary>Keeps the resources of <paramref name="holder"/> whose name follows a solidus of <paramref name="data"/>.</summary>
    /// <param name="holder">What the content is read under; null for names kept wherever they are met.</param>
    /// <param name="data">The content.</param>
    /// <returns>Whether the data ends in a name.</returns>
    private bool Names(Holder? holder, ReadOnlySpan<byte> data)
    {
        // A name longer than any resource's selects none of them: only where it may reach further is it read whole.
        Span<byte> bytes = stackalloc byte[128];
        Span<char> characters = stackalloc char[128];

        while (true)
        {
            var solidus = data.IndexOf((byte)'/');

            if (solidus < 0)
            {
                return false;
            }

            data = data[(solidus + 1)..];
            var end = 0;

            while (end < data.Length && PdfCharacters.IsRegular(data[end]))
            {
                end++;
            }

            var raw = data[..end];

            if (raw.Length <= bytes.Length)
            {
                var length = PdfStringDecoder.UnescapeName(raw, bytes, out _);
                _ = Encoding.Latin1.GetChars(bytes[..length], characters);
                Named(holder, characters[..length]);
            }
            else
            {
                // No generator writes one: ISO 32000-1 let a name hold 127 bytes at most (Annex C).
                Named(holder, PdfStringDecoder.DecodeName(raw, out _));
            }

            if (end == data.Length)
            {
                return true;
            }

            data = data[end..];
        }
    }

    /// <summary>Keeps the resources <paramref name="name"/> selects: a page's are its own; any other holder's may lie further.</summary>
    private void Named(Holder? holder, ReadOnlySpan<char> name)
    {
        if (holder is null)
        {
            Reaching(name);
        }
        else if (!Keep(holder, name) && !ReferenceEquals(holder, _holders[0]) && holder.Entries?.Holds(name) != true)
        {
            Reaching(name);
        }
    }

    /// <summary>Keeps the resources of <paramref name="holder"/> of this name, in every category.</summary>
    /// <returns>Whether one was not kept before.</returns>
    private bool Keep(Holder holder, ReadOnlySpan<char> name)
    {
        var kept = false;

        if (holder.Entries is { } listed)
        {
            for (var at = listed.First(name); at >= 0; at = listed[at].Next)
            {
                kept |= Keep(holder, listed, at);
            }
        }

        return kept;
    }

    private bool Keep(Holder holder, Entries listed, int at)
    {
        if (!holder.Keep(at))
        {
            return false;
        }

        // Followed once however many pages share the dictionary.
        if (listed.Follow(at))
        {
            _queue.Enqueue((Categories[listed[at].Category], listed[at].Value));
        }

        return true;
    }

    private void KeepAll(Holder holder)
    {
        for (var at = 0; at < (holder.Entries?.Count ?? 0); at++)
        {
            _ = Keep(holder, holder.Entries!, at);
        }
    }

    /// <summary>Has <paramref name="name"/> kept wherever the part's resources hold it.</summary>
    private void Reaching(ReadOnlySpan<char> name)
    {
        if (_stopped || _spreadSet.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name))
        {
            return;
        }

        _spreadLength += name.Length + NameCost;

        if (_spreadLength > MaxSpread)
        {
            Stop("its forms, patterns and fonts name more resources they do not give than are followed");
            return;
        }

        var text = name.ToString();
        _ = _spreadSet.Add(text);
        _spread.Add(text);
    }

    /// <summary>
    /// Keeps every resource of the page, whose content is not known whole, and reports it; where the content is another
    /// holder's, a name in it may reach the resources of any other, and the part is pruned no further.
    /// </summary>
    private void Unread(Holder holder, string why)
    {
        if (!ReferenceEquals(holder, _holders[0]))
        {
            if (holder.Id.Number > 0)
            {
                Stop(string.Create(CultureInfo.InvariantCulture, $"the content of object {holder.Id.Number} {holder.Id.Generation}, which the page leads to, {why}"), holder.Id);
            }
            else
            {
                Stop($"the content of a font the page writes with {why}");
            }
        }
        else if (!_reported && holder.Entries is { Count: > 0 })
        {
            _reported = true;
            KeepAll(holder);
            Report($"The page's content {why}: every resource it was given is kept, used or not.");
        }
    }

    /// <summary>
    /// Ends the pruning of the part, reported once: the page being pruned and those after it keep the resources they had.
    /// </summary>
    /// <param name="why">What ended it, in words.</param>
    /// <param name="id">The object that did, if one.</param>
    private void Stop(string why, PdfObjectId? id = null)
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        Report($"The resources no content uses are left out no further: {why}. This page and the pages after it from the same document keep every resource they had, used or not.", id);
    }

    /// <summary>Ends the pruning of the part where the bound is spent, the guard reported at the content that spent it.</summary>
    /// <exception cref="PdfLimitExceededException">The document asked to throw at a guard.</exception>
    private bool StopIfSpent()
    {
        var bound = guard.Bound(PdfLimit.ContentCheck);

        if (bound == int.MaxValue || _weighed < bound)
        {
            return false;
        }

        Stop($"finding the resources the pages name read, decoded and listed {CountText.Bytes(_weighed)}, as much as PdfReaderLimits.MaxContentCheckLength lets it");
        guard.Reach(PdfLimit.ContentCheck, diagnostics: null, "The content of the pages copied was not all read for the resources it names: the pages left keep every resource they had.", _position);
        return true;
    }

    private void Report(string message, PdfObjectId? id = null) =>
        entries.Add(new PdfOperationEntry(PdfOperationCode.ResourcesKept, message, (PdfPageIndex)_page, id, part));

    private void Weigh(long bytes) => _weighed += bytes;

    /// <summary>Gives what writing resource <paramref name="value"/> under <paramref name="name"/> costs, what it holds direct included.</summary>
    private long WeightOf(PdfName name, PdfObject value)
    {
        var weight = 0L;
        _direct.Push(name);
        _direct.Push(value);

        while (_direct.TryPop(out var item))
        {
            weight += EntryCost;

            switch (item)
            {
                case PdfName text:
                    weight += text.Value.Length;
                    break;
                case PdfString text:
                    weight += text.Length;
                    break;
                case PdfArray array:
                    foreach (var element in array)
                    {
                        _direct.Push(element);
                    }

                    break;
                case PdfDictionary dictionary:
                    foreach (var (key, entry) in dictionary)
                    {
                        _direct.Push(key);
                        _direct.Push(entry);
                    }

                    break;
            }
        }

        return weight;
    }

    /// <summary>
    /// Gives what <paramref name="value"/> reaches, read through the copier, and the object that holds it: null, and no object,
    /// for a reference of the caller's or one whose chain is cut.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="id">The object that holds what it reaches.</param>
    /// <param name="once">
    /// What the value is followed as, where following it twice finds nothing more: null then for one that passes through an
    /// object followed so already, which is not read again.
    /// </param>
    private PdfObject Load(PdfObject? value, out PdfObjectId id, PdfName? once = null)
    {
        id = default;

        for (var hop = 0; value is PdfReference reference; hop++)
        {
            if (hop == MaxChain || !copier.OfSource(reference) || (once is not null && !_followed.Add((once, reference.Id))))
            {
                id = default;
                return PdfNull.Instance;
            }

            id = reference.Id;
            value = copier.Read(id);
        }

        return value ?? PdfNull.Instance;
    }

    /// <summary>What content is read under, and which of its resources it keeps.</summary>
    private sealed class Holder(PdfObjectId id, Entries? entries)
    {
        private readonly bool[] _kept = new bool[entries?.Count ?? 0];
        private int _count;

        public PdfObjectId Id => id;

        /// <summary>Gets its resources; null where it gives none, or no dictionary.</summary>
        public Entries? Entries => entries;

        /// <summary>Gets or sets how many of the names that reach further it was given.</summary>
        public int Spread { get; set; }

        public bool Keep(int at)
        {
            if (_kept[at])
            {
                return false;
            }

            _kept[at] = true;
            _count++;
            return true;
        }

        /// <summary>Gives its resources without those it does not keep; null where it keeps them all.</summary>
        public PdfDictionary? Pruned() => entries is null || _count == entries.Count ? null : entries.Without(_kept);
    }

    /// <summary>The entries of one resource dictionary, by category then as it holds them, each found by its name.</summary>
    private sealed class Entries(PdfObjectId id, PdfDictionary source)
    {
        private readonly List<Entry> _entries = [];
        private readonly Dictionary<string, int> _first = new(StringComparer.Ordinal);
        private bool[] _followed = [];

        public PdfObjectId Id => id;

        public PdfDictionary Source => source;

        public int Count => _entries.Count;

        /// <summary>Gets what writing every entry costs.</summary>
        public long Weight { get; private set; }

        public Entry this[int at] => _entries[at];

        public void Add(int category, PdfName name, PdfObject value, long weight)
        {
            Weight += weight;
            var next = _first.TryGetValue(name.Value, out var first) ? first : -1;
            _first[name.Value] = _entries.Count;
            _entries.Add(new Entry(category, name, value, next));
        }

        /// <summary>Gives the first entry of this name, the others behind it (<see cref="Entry.Next"/>); negative for none.</summary>
        public int First(ReadOnlySpan<char> name) =>
            _first.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var first) ? first : -1;

        public bool Holds(ReadOnlySpan<char> name) => First(name) >= 0;

        /// <summary>Records that entry <paramref name="at"/> is followed; false where it was already.</summary>
        public bool Follow(int at)
        {
            if (_followed.Length == 0)
            {
                _followed = new bool[_entries.Count];
            }

            var first = !_followed[at];
            _followed[at] = true;
            return first;
        }

        /// <summary>Gives the dictionary without the entries <paramref name="kept"/> does not hold: a category kept whole as it is written, one left empty left out.</summary>
        public PdfDictionary Without(bool[] kept)
        {
            var categories = new PdfDictionary?[Categories.Length];
            var whole = new bool[Categories.Length];
            var listed = new bool[Categories.Length];
            Array.Fill(whole, true);

            for (var at = 0; at < kept.Length; at++)
            {
                var entry = _entries[at];
                listed[entry.Category] = true;

                if (kept[at])
                {
                    (categories[entry.Category] ??= new PdfDictionary(4)).Set(entry.Name, entry.Value);
                }
                else
                {
                    whole[entry.Category] = false;
                }
            }

            var written = new PdfDictionary(source.Count);

            foreach (var (key, value) in source)
            {
                var category = Array.IndexOf(Categories, key);

                if (category < 0 || !listed[category] || whole[category])
                {
                    written.Set(key, value);
                }
                else if (categories[category] is { } some)
                {
                    written.Set(key, some);
                }
            }

            return written;
        }
    }

    /// <summary>A resource: its category, by its place in <see cref="Categories"/>, its name, its value, and the next entry of its name.</summary>
    private readonly record struct Entry(int Category, PdfName Name, PdfObject Value, int Next);
}
