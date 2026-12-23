using System.Collections;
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
/// field's <c>/DA</c> names is kept so too: readers that fill the field take it from the appearance where <c>/DR</c> lacks it. So are
/// <c>DefaultGray</c>, <c>DefaultRGB</c> and <c>DefaultCMYK</c>, which apply without being named (ISO 32000-1, 8.6.5.6). Only the seven categories a name selects from are
/// pruned; any other entry of <c>/Resources</c> is written as it is.
/// </para>
/// <para>
/// <b>When it does not know, it keeps.</b> A page whose content the reader does not decode whole keeps every resource it was given,
/// and is reported (<see cref="PdfOperationCode.ResourcesKept"/>); any other content it does not decode, whose names may reach
/// further, the <see cref="PdfReaderLimits.MaxContentCheckLength"/> spent, more names that reach further than
/// <see cref="MaxSpread"/> holds, or more holders on a page than <see cref="MaxHeld"/> does, stop the pruning of the part there.
/// </para>
/// <para>
/// <b>What it costs.</b> Everything done as often as the file says is weighed as it is done (<see cref="Weigh"/>): content read
/// and decoded, an object parsed again, a decoder set up, an entry listed, looked up or written again. What many holders share is listed and followed once.
/// </para>
/// </remarks>
internal sealed class PdfResourceUsage(PdfObjectCopier copier, PdfObject form, PdfLimitGuard guard, List<PdfOperationEntry> entries, int? part = null)
{
    /// <summary>
    /// The most <see cref="_spread"/> holds, a name counted as its length and <see cref="NameCost"/>. Real content holds a few
    /// dozen such names, a structure's tags most. It bounds no reading: past it, the part's resources are kept, and reported.
    /// </summary>
    internal const int MaxSpread = 64 * 1024;

    /// <summary>
    /// The most a page's holders take at once, the categories they list among them, by what <see cref="HolderCost"/>,
    /// <see cref="HeldCategoryCost"/> and <see cref="HeldEntryCost"/> say: some thirty thousand forms one page leads to, or half
    /// a million resources. It bounds no reading either: past it, the part's resources are kept, and reported.
    /// </summary>
    internal const int MaxHeld = 64 * 1024 * 1024;

    private const int NameCost = 16;

    /// <summary>What a value listed, followed or written weighs against the bound, beside its length.</summary>
    private const int EntryCost = 16;

    /// <summary>
    /// What a holder weighs, and each category it gives, held until the page's holders are written: about the memory of its
    /// records and of the dictionaries it is written with.
    /// </summary>
    private const int HolderCost = 1024;

    private const int HeldCategoryCost = 512;

    /// <summary>What an entry of a category listed takes, in bytes, about: its places here, and in the dictionary listed.</summary>
    private const int HeldEntryCost = 128;

    /// <summary>How many times what they weigh the values written direct in a resource take in memory, about.</summary>
    private const int HeldFactor = 2;

    /// <summary>What decoding a stream weighs beside its data, for it and for each of its filters: a decoder is set up for each.</summary>
    private const int DecodingCost = 1024;

    /// <summary>The longest a real number is written, expanded: the smallest double's.</summary>
    private const int MaxRealLength = 350;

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
    private static readonly PdfName N = PdfName.Get("N");
    private static readonly PdfName Off = PdfName.Get("Off");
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
    private static readonly PdfName[] CategoryNames = [ExtGState, ColorSpace, Pattern, Shading, PdfName.XObject, PdfName.Font, Properties];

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
    /// The categories the page being pruned listed, and those the page before it did: holders that share one, as the pages that
    /// inherit it do, list it once, and what is held follows the pages at hand rather than the document.
    /// </summary>
    private Dictionary<(PdfName Name, PdfObjectId Id, PdfDictionary? Direct), Category> _listed = [];

    private Dictionary<(PdfName Name, PdfObjectId Id, PdfDictionary? Direct), Category> _listedBefore = [];

    /// <summary>What the scan read, decoded and listed, against <see cref="PdfReaderLimits.MaxContentCheckLength"/>.</summary>
    private long _weighed;

    /// <summary>
    /// What loading objects again had taken when it was last weighed. What the copy itself loads between two pages counts too:
    /// the scan may have put it out of the cache.
    /// </summary>
    private long _reloading = copier.ReloadingCost;

    private readonly long _bound = guard.Bound(PdfLimit.ContentCheck) is var bound and < int.MaxValue ? bound : long.MaxValue;

    /// <summary>The direct values left to weigh of a resource.</summary>
    private readonly Stack<PdfObject> _direct = new();

    /// <summary>Where the last content scanned lies.</summary>
    private long _position;

    private bool _stopped;

    /// <summary>What a default appearance is read under: it gives no resource, so that every name it holds reaches further.</summary>
    private readonly Holder _nowhere = new(default, new PdfDictionary(), []);

    /// <summary>What the holders of the page being pruned take (<see cref="MaxHeld"/>).</summary>
    private long _held;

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
        _held = 0;

        (_listed, _listedBefore) = (_listedBefore, _listed);
        _listed.Clear();
        _holders.Clear();
        _queue.Clear();
        var root = Hold(default, page);
        Contents(root, Raw(page, PdfName.Contents));
        Space(Load(Raw(page, Group), out _) is PdfDictionary group ? Raw(group, CS) : PdfNull.Instance);
        Annotations(Raw(page, PdfName.Annots));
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
                Weigh(EntryCost);
                more |= KeepSpread(holder);

                if (_stopped)
                {
                    break;
                }
            }
        }
    }

    /// <summary>Keeps the resources of <paramref name="holder"/> whose name reaches further, for the names met since it was last asked.</summary>
    private bool KeepSpread(Holder holder)
    {
        var kept = false;
        var from = holder.Spread;
        holder.Spread = _spread.Count;

        foreach (var category in holder.Categories)
        {
            // Whichever is fewer is looked up in the other.
            if (category.Count < _spread.Count - from)
            {
                Weigh((category.Count + 1L) * EntryCost);

                for (var at = 0; at < category.Count && !_stopped; at++)
                {
                    kept |= _spreadSet.Contains(category[at].Name.Value) && Keep(holder, category, at);
                }
            }
            else
            {
                Weigh((_spread.Count - from + 1L) * EntryCost);

                for (var i = from; i < _spread.Count && !_stopped; i++)
                {
                    kept |= category.IndexOf(_spread[i]) is >= 0 and var at && Keep(holder, category, at);
                }
            }
        }

        return kept;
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
            Space(Raw(dictionary, ColorSpace));
        }
        else if (loaded is PdfStream content && (category == PdfName.XObject || category == Pattern))
        {
            if (Enter(id, dictionary) is { } holder)
            {
                Scan(holder, content);
                Space(Load(Raw(dictionary, Group), out _) is PdfDictionary group ? Raw(group, CS) : PdfNull.Instance);
            }
        }
        else if (category == Pattern)
        {
            Kept(ExtGState, Raw(dictionary, ExtGState));
            Kept(Shading, Raw(dictionary, Shading));
        }
        else if (category == ExtGState)
        {
            Kept(PdfName.XObject, Load(Raw(dictionary, SMask), out _) is PdfDictionary mask ? Raw(mask, G) : PdfNull.Instance);
            Kept(PdfName.Font, Load(Raw(dictionary, PdfName.Font), out _) is PdfArray { Count: > 0 } font ? font[0] : PdfNull.Instance);
        }
        else if (category == PdfName.Font && Load(Raw(dictionary, CharProcs), out _) is PdfDictionary glyphs && Enter(id, dictionary) is { } type3)
        {
            Weigh(glyphs.Count * (long)EntryCost);

            foreach (var (_, glyph) in glyphs)
            {
                if (_stopped)
                {
                    break;
                }

                Contents(type3, glyph);
            }
        }
    }

    private void Kept(PdfName category, PdfObject value)
    {
        if (value is not PdfNull)
        {
            _queue.Enqueue((category, value));
        }
    }

    /// <summary>Has the appearances of the annotations of a page followed: each a form, or a dictionary of them by state.</summary>
    private void Annotations(PdfObject value)
    {
        if (Load(value, out _, once: PdfName.Annots) is not PdfArray annotations)
        {
            return;
        }

        Weigh(annotations.Count * (long)EntryCost);

        for (var i = 0; i < annotations.Count && !_stopped; i++)
        {
            if (Load(annotations[i], out _, once: AP) is not PdfDictionary annotation || Raw(annotation, AP) is var given && given is PdfNull)
            {
                continue;
            }

            DefaultAppearance(annotation);

            // Followed once however many annotations give them: what they lead to is kept for the whole part.
            if (Load(given, out _, once: N) is PdfDictionary appearances)
            {
                Appearances(appearances, states: false);
            }
        }
    }

    /// <summary>Has each of <paramref name="appearances"/> followed: a form, or, but where they are <paramref name="states"/> already, a dictionary of forms by state.</summary>
    private void Appearances(PdfDictionary appearances, bool states)
    {
        Weigh(appearances.Count * (long)EntryCost);

        foreach (var (_, appearance) in appearances)
        {
            if (_stopped)
            {
                return;
            }

            if (!states && Load(appearance, out _, once: Off) is PdfDictionary byState)
            {
                Appearances(byState, states: true);
            }
            else
            {
                Kept(PdfName.XObject, appearance);
            }
        }
    }

    /// <summary>
    /// Has the names of the default appearance of an annotation kept wherever they are met: its own, or the one it inherits,
    /// from a field above it or from the form.
    /// </summary>
    private void DefaultAppearance(PdfDictionary annotation)
    {
        for (var field = annotation; field is not null; field = Load(Raw(field, PdfName.Parent), out _, once: DA) as PdfDictionary)
        {
            if (Load(Raw(field, DA), out _) is PdfString own)
            {
                Appearance(own);
                return;
            }
        }

        if (Load(form, out _, once: DA) is PdfDictionary fields && Load(Raw(fields, DA), out _) is PdfString shared)
        {
            Appearance(shared);
        }
    }

    private void Appearance(PdfString value)
    {
        Weigh(value.Length);
        _ = Names(_nowhere, value.Bytes.Span);
    }

    /// <summary>Has the names a color space names another by kept wherever they are met: an image's, or one of the resources'.</summary>
    private void Space(PdfObject value)
    {
        for (var depth = 0; depth < MaxSpaceDepth; depth++)
        {
            switch (Load(value, out _))
            {
                case PdfName name:
                    Reaching(name.Value);
                    return;
                case PdfArray { Count: > 1 } array when Load(array[0], out _) is PdfName family:
                    value = family == Indexed || family == I || family == Pattern ? array[1]
                        : (family == Separation || family == DeviceN) && array.Count > 2 ? array[2]
                        : family == IccBased && Load(array[1], out _) is PdfStream profile ? Raw(profile.Dictionary, Alternate)
                        : PdfNull.Instance;
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>Gives the holder of content object <paramref name="id"/> is, or null where the part met it already.</summary>
    private Holder? Enter(PdfObjectId id, PdfDictionary dictionary) =>
        id.Number > 0 && !_met.Add(id) ? null : Hold(id, dictionary);

    /// <summary>
    /// Lists the resources of <paramref name="holder"/>'s dictionary, a category it shares with another holder of the page or of
    /// the page before listed once, and weighs what writing it again takes whatever it keeps.
    /// </summary>
    private Holder Hold(PdfObjectId id, PdfDictionary holder)
    {
        var resources = Load(Raw(holder, PdfName.Resources), out _) as PdfDictionary ?? new PdfDictionary();
        var categories = new List<Category>(CategoryNames.Length);
        Weigh(HolderCost);
        _held += HolderCost;

        foreach (var (key, value) in resources)
        {
            if (_stopped)
            {
                break;
            }

            if (Array.IndexOf(CategoryNames, key) >= 0 && List(key, value) is { } category)
            {
                // A bit each, and what is written of it as it is kept.
                Weigh(HeldCategoryCost + category.Count);
                _held += HeldCategoryCost + (category.Count / 8);
                categories.Add(category);

                if (category.Page != _page)
                {
                    category.Page = _page;
                    _held += category.Held;
                }
            }
            else
            {
                // Written with the holder, which keeps it until then.
                var weight = WeightOf(key, value);
                Weigh(weight);
                _held += HeldFactor * weight;
            }
        }

        if (_held > MaxHeld)
        {
            Stop("the page leads to more forms, patterns and fonts than are held at once");
        }

        var held = new Holder(id, resources, _stopped ? [] : [.. categories]);
        _holders.Add(held);
        return held;
    }

    /// <summary>Gives the entries of a category of resources; null where <paramref name="value"/> gives no dictionary.</summary>
    private Category? List(PdfName name, PdfObject value)
    {
        // By the number it is named by, so that it is not read again, or, written direct, by the dictionary itself.
        (PdfName, PdfObjectId, PdfDictionary?) key;

        switch (value)
        {
            case PdfReference reference when copier.OfSource(reference):
                key = (name, reference.Id, null);
                break;
            case PdfDictionary direct:
                key = (name, default, direct);
                break;
            default:
                return null;
        }

        if (_listed.TryGetValue(key, out var category))
        {
            return category;
        }

        if (!_listedBefore.TryGetValue(key, out category))
        {
            if (Load(value, out _) is not PdfDictionary entries)
            {
                return null;
            }

            Weigh(entries.Count * (long)EntryCost);
            category = new Category(name, entries) { Held = entries.Count * (long)HeldEntryCost };

            foreach (var (entryName, entry) in entries)
            {
                if (entry is PdfArray or PdfDictionary && !_stopped)
                {
                    // Written direct, it is held with the dictionary.
                    var weight = WeightOf(entryName, entry);
                    Weigh(weight);
                    category.Held += HeldFactor * weight;
                }
            }
        }

        _listed.Add(key, category);
        return category;
    }

    /// <summary>Scans the content <paramref name="value"/> gives <paramref name="holder"/>: a stream, or an array of them read as one.</summary>
    private void Contents(Holder holder, PdfObject value)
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
        Weigh(stream.Data.Length + (DecodingCost * (1L + (Load(Raw(stream.Dictionary, PdfName.Filter), out _) is PdfArray filters ? filters.Count : 1))));

        // Weighed before it is decoded: a stream begun within the bound is decoded whole.
        if (_stopped)
        {
            return false;
        }

        var whole = PdfFilterPipeline.TryDecodeWhole(stream, out var decoded, out var cost);
        Weigh(cost);

        if (_stopped)
        {
            return false;
        }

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
    /// <param name="holder">What the content is read under.</param>
    /// <param name="data">The content.</param>
    /// <returns>Whether the data ends in a name.</returns>
    private bool Names(Holder holder, ReadOnlySpan<byte> data)
    {
        // A name longer than any resource's selects none of them: only where it may reach further is it read whole.
        Span<byte> bytes = stackalloc byte[128];
        Span<char> characters = stackalloc char[128];

        while (!_stopped)
        {
            var solidus = data.IndexOf((byte)'/');

            if (solidus < 0)
            {
                return false;
            }

            Weigh(NameCost);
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

        return false;
    }

    /// <summary>Keeps the resources <paramref name="name"/> selects: a page's are its own; any other holder's may lie further.</summary>
    private void Named(Holder holder, ReadOnlySpan<char> name)
    {
        if (!Keep(holder, name) && !ReferenceEquals(holder, _holders[0]) && !holder.Holds(name))
        {
            Reaching(name);
        }
    }

    /// <summary>Keeps the resources of <paramref name="holder"/> of this name, in every category.</summary>
    /// <returns>Whether one was not kept before.</returns>
    private bool Keep(Holder holder, ReadOnlySpan<char> name)
    {
        var kept = false;

        foreach (var category in holder.Categories)
        {
            kept |= category.IndexOf(name) is >= 0 and var at && Keep(holder, category, at);
        }

        return kept;
    }

    private bool Keep(Holder holder, Category category, int at)
    {
        if (!holder.Keep(category, at))
        {
            return false;
        }

        // What the holder writes of it, its dictionary being written again.
        var entry = category[at];
        Weigh(WeightOf(entry.Name, entry.Value));

        // Followed once however many holders share the category.
        if (category.Follow(at))
        {
            _queue.Enqueue((category.Name, entry.Value));
        }

        return true;
    }

    private void KeepAll(Holder holder)
    {
        if (holder.Whole)
        {
            return;
        }

        holder.Whole = true;

        foreach (var category in holder.Categories)
        {
            for (var at = 0; at < category.Count && !_stopped; at++)
            {
                _ = Keep(holder, category, at);
            }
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
        else if (!_reported && holder.Categories.Any(category => category.Count > 0))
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
        copier.EndCountingReloads();
        Report($"The resources no content uses are left out no further: {why}. This page and the pages after it from the same part keep every resource they had, used or not, but what an earlier page led to was already written without.", id);
    }

    /// <summary>
    /// Counts <paramref name="weight"/> against the bound, with what loading objects again took since the last time — whatever asked
    /// for them, a filter's parameters included: one many pages share is parsed again wherever the cache let it go —, and ends the pruning of the part where that spends it, the guard
    /// reported at the content last read.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The document asked to throw at a guard.</exception>
    private void Weigh(long weight)
    {
        var reloading = copier.ReloadingCost;
        _weighed += weight + reloading - _reloading;
        _reloading = reloading;

        if (_stopped || _weighed < _bound)
        {
            return;
        }

        Stop($"finding the resources the pages name read, decoded and listed {CountText.Bytes(_weighed)}, as much as PdfReaderLimits.MaxContentCheckLength lets it");
        guard.Reach(PdfLimit.ContentCheck, diagnostics: null, "The content of the pages copied was not all read for the resources it names: the pages left keep every resource they had.", _position);
    }

    private void Report(string message, PdfObjectId? id = null) =>
        entries.Add(new PdfOperationEntry(PdfOperationCode.ResourcesKept, message, (PdfPageIndex)_page, id, part));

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
                    // Each byte escaped, at worst.
                    weight += 3L * text.Value.Length;
                    break;
                case PdfString text:
                    weight += 4L * text.Length;
                    break;
                case PdfReal real when Math.Abs(real.Value) is not (0 or (> 1e-9 and < 1e15)):
                    weight += MaxRealLength;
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
    private PdfObject Load(PdfObject value, out PdfObjectId id, PdfName? once = null)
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
            Weigh(EntryCost);
        }

        return value;
    }

    /// <summary>Gives an entry as it is written, a missing one as the null it reads as.</summary>
    private static PdfObject Raw(PdfDictionary dictionary, PdfName key) => dictionary.GetRaw(key) ?? PdfNull.Instance;

    /// <summary>What content is read under, and which of its resources it keeps.</summary>
    private sealed class Holder(PdfObjectId id, PdfDictionary resources, Category[] categories)
    {
        private readonly BitArray[] _kept = [.. categories.Select(category => new BitArray(category.Count))];
        private readonly int[] _counts = new int[categories.Length];

        public PdfObjectId Id => id;

        /// <summary>Gets the categories of its resources that are dictionaries; none where it gives none.</summary>
        public Category[] Categories => categories;

        /// <summary>Gets or sets a value indicating whether every resource was kept, which is done once however often it is asked.</summary>
        public bool Whole { get; set; }

        /// <summary>Gets or sets how many of the names that reach further it was given.</summary>
        public int Spread { get; set; }

        /// <summary>Tells whether it gives a resource of this name, in any category.</summary>
        public bool Holds(ReadOnlySpan<char> name)
        {
            foreach (var category in categories)
            {
                if (category.IndexOf(name) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public bool Keep(Category category, int at)
        {
            var index = Array.IndexOf(categories, category);

            if (_kept[index][at])
            {
                return false;
            }

            _kept[index][at] = true;
            _counts[index]++;
            return true;
        }

        /// <summary>
        /// Gives its resources without those it does not keep, a category kept whole as it is written and one left empty left
        /// out; null where it keeps them all.
        /// </summary>
        public PdfDictionary? Pruned()
        {
            if (!Lacks())
            {
                return null;
            }

            var written = new PdfDictionary(resources.Count);

            foreach (var (key, value) in resources)
            {
                var index = Array.FindIndex(categories, category => category.Name == key);

                if (index < 0 || _counts[index] == categories[index].Count)
                {
                    written.Set(key, value);
                }
                else if (_counts[index] > 0)
                {
                    written.Set(key, Some(categories[index], _kept[index], _counts[index]));
                }
            }

            return written;
        }

        private bool Lacks()
        {
            for (var index = 0; index < categories.Length; index++)
            {
                if (_counts[index] < categories[index].Count)
                {
                    return true;
                }
            }

            return false;
        }

        private static PdfDictionary Some(Category category, BitArray kept, int count)
        {
            var some = new PdfDictionary(count);

            for (var at = 0; at < kept.Length; at++)
            {
                if (kept[at])
                {
                    some.Set(category[at].Name, category[at].Value);
                }
            }

            return some;
        }
    }

    /// <summary>The entries of one category of resources, as its dictionary holds them, each found by its name.</summary>
    private sealed class Category
    {
        private readonly (PdfName Name, PdfObject Value)[] _entries;
        private readonly Dictionary<string, int> _places;
        private readonly BitArray _followed;

        public Category(PdfName name, PdfDictionary source)
        {
            Name = name;
            _entries = new (PdfName, PdfObject)[source.Count];
            _places = new Dictionary<string, int>(source.Count, StringComparer.Ordinal);
            _followed = new BitArray(source.Count);
            var at = 0;

            foreach (var (key, value) in source)
            {
                _entries[at] = (key, value);
                _places.Add(key.Value, at++);
            }
        }

        public PdfName Name { get; }

        /// <summary>Gets or sets what it takes in memory, in bytes, about.</summary>
        public long Held { get; set; }

        /// <summary>Gets or sets the last page whose holders it was counted among.</summary>
        public int Page { get; set; } = -1;

        public int Count => _entries.Length;

        public (PdfName Name, PdfObject Value) this[int at] => _entries[at];

        /// <summary>Gives the place of the entry of this name; negative for none.</summary>
        public int IndexOf(ReadOnlySpan<char> name) =>
            _places.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var at) ? at : -1;

        /// <summary>Records that entry <paramref name="at"/> is followed; false where it was already.</summary>
        public bool Follow(int at)
        {
            var first = !_followed[at];
            _followed[at] = true;
            return first;
        }
    }
}
