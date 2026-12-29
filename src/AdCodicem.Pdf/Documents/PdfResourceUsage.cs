using System.Globalization;
using AdCodicem.Pdf.Content;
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
/// <b>Conservative by construction.</b> It takes every name content may be read to hold, whatever holds it (<see cref="PdfContentNames"/>),
/// and keeps the resources of that name in every category: no reader finds a name there it does not. A name kept for nothing
/// costs bytes; one lost would break the page.
/// </para>
/// <para>
/// <b>What holds content.</b> The page; the forms it draws and the appearances of its annotations; tiling patterns, Type 3
/// fonts, and the soft masks of graphics states. Each is pruned by its own content, from its own <c>/Resources</c>, once for the
/// part, from a queue rather than by recursion. Only what is kept is followed.
/// </para>
/// <para>
/// <b>Names that reach further.</b> Content whose holder gives no <c>/Resources</c>, or whose name is not among them, reads
/// its holder's holder's in some readers and the page's in others; a color space may name another. Such a name is kept
/// wherever it is met in the part from then on; a holder written before, for an earlier page, stays as
/// it was. A name the holder gives in one category is not looked for in another: only an invalid file needs either. A font a
/// field's <c>/DA</c> names is kept so too: readers that fill the field take it from the appearance where <c>/DR</c> lacks it. So are
/// <c>DefaultGray</c>, <c>DefaultRGB</c> and <c>DefaultCMYK</c>, which apply without being named (ISO 32000-1, 8.6.5.6). Only the seven categories a name selects from are
/// pruned; any other entry of <c>/Resources</c> is written as it is.
/// </para>
/// <para>
/// <b>When it does not know, it keeps.</b> A page whose content the reader does not decode whole keeps every resource it was given,
/// and is reported (<see cref="PdfOperationCode.ResourcesKept"/>); any other content it does not decode, whose names may reach
/// further, the <see cref="PdfReaderLimits.MaxContentCheckLength"/> spent, or more to keep in memory than
/// <see cref="PdfReaderLimits.MaxResourceSearchMemory"/> lets it (<see cref="ResourceHoldings"/>), stop the pruning of the part there.
/// </para>
/// <para>
/// <b>What it costs.</b> Everything done as often as the file says is weighed as it is done (<see cref="Weigh"/>): content read
/// and decoded, an object parsed again, a decoder set up, an entry listed, looked up or written again. What many holders share is listed and followed once.
/// Everything kept from one object to the next is kept by <see cref="ResourceHoldings"/>, which counts it: this type has no collection of its own.
/// </para>
/// </remarks>
internal sealed class PdfResourceUsage(PdfObjectCopier copier, PdfObject form, PdfLimitGuard guard, List<PdfOperationEntry> entries, int? part = null, DocumentReads? reads = null)
{
    private const int NameCost = 16;

    /// <summary>What a value listed, followed or written weighs against the bound, beside its length.</summary>
    private const int EntryCost = 16;

    /// <summary>What a holder weighs, and each category it gives, its records made and its dictionary written again.</summary>
    private const int HolderCost = 1024;

    private const int CategoryCost = 512;

    /// <summary>What decoding a stream weighs beside its data, for it and for each of its filters: a decoder is set up for each.</summary>
    private const int DecodingCost = 1024;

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

    /// <summary>What the scan read, decoded and listed, against <see cref="PdfReaderLimits.MaxContentCheckLength"/>.</summary>
    private long _weighed = reads?.Searched ?? 0;

    /// <summary>
    /// What loading objects again had taken when it was last weighed. What the copy itself loads between two pages counts too:
    /// the scan may have put it out of the cache.
    /// </summary>
    private long _reloading = copier.ReloadingCost;

    /// <summary>The most weighed (<see cref="Allowed"/>).</summary>
    private readonly long _bound = Allowed(PdfLimit.ContentCheck, guard, reads);

    /// <summary>Where the last content scanned lies.</summary>
    private long _position;

    private bool _stopped;

    private ResourceHoldings? _holdings;

    /// <summary>Whether the content of the page being pruned was reported not read whole.</summary>
    private bool _reported;

    /// <summary>Gets everything the search keeps, which it stops at the bounds of.</summary>
    private ResourceHoldings Kept => _holdings ??= new ResourceHoldings(Allowed(PdfLimit.ResourceSearch, guard, reads), () => copier.ReloadTables, Full);

    private int _page;

    /// <summary>How many pages were pruned.</summary>
    private int _pruned;

    /// <summary>
    /// Gives the resources <paramref name="page"/> is written with in place of its own, or null where it keeps them as they
    /// are; what the holders it leads to are written with is asked for as they are (<see cref="PrunedOf"/>).
    /// </summary>
    /// <param name="page">The page, what it inherits made its own.</param>
    /// <param name="annotations">The annotations the copy writes of the page's: none it leaves out is read.</param>
    /// <param name="index">The page's index in the document written, for the report.</param>
    /// <exception cref="PdfLimitExceededException">
    /// A read was cut by a guard, or the bound was spent and the document asked to throw there.
    /// </exception>
    public PdfDictionary? Prune(PdfDictionary page, PdfObject annotations, int index)
    {
        if (_stopped)
        {
            return null;
        }

        _page = index;
        _reported = false;
        Kept.BeginPage();

        if (reads?.PruneUntil is { } until && _pruned >= until.Pages)
        {
            Stop(until.Why, until.Id);
            Kept.Release();
            return null;
        }

        var root = Hold(default, page);
        var (last, record) = Contents(root, Raw(page, PdfName.Contents));
        Space(Load(Raw(page, Group), out _) is PdfDictionary group ? Raw(group, CS) : PdfNull.Instance);
        Annotations(annotations);
        Follow();

        if (_stopped)
        {
            Kept.Release();
            return null;
        }

        Kept.Prune();
        _pruned++;
        var pruned = root.Pruned();

        if (pruned is not null && Load(record, out _) is PdfDictionary was)
        {
            KeepRecord(last, was, pruned);
        }

        return pruned;
    }

    /// <summary>
    /// Gives what object <paramref name="id"/>, the last content stream of the page last pruned, is written with in place of what it says the page
    /// was before the library added marks to it (<see cref="PageMarks"/>), or null for any other object.
    /// </summary>
    public PdfDictionary? RecordOf(PdfObjectId id) => _holdings?.RecordOf(id);

    /// <summary>
    /// Keeps <paramref name="record"/>, what content stream <paramref name="stream"/> says a page was before the library marked it, without the
    /// resources the page is no longer given, which it would bring along.
    /// </summary>
    private void KeepRecord(PdfObjectId stream, PdfDictionary record, PdfDictionary pruned)
    {
        if (Load(Raw(record, PdfName.Resources), out _) is not PdfDictionary resources)
        {
            return;
        }

        var kept = new PdfDictionary(resources.Count);

        foreach (var (key, value) in resources)
        {
            if (Array.IndexOf(CategoryNames, key) < 0 || Load(value, out _) is not PdfDictionary had)
            {
                kept.Set(key, value);
                continue;
            }

            Weigh(CategoryCost + (had.Count * (long)EntryCost));

            if (_stopped)
            {
                return;
            }

            var given = Load(Raw(pruned, key), out _) as PdfDictionary;
            var some = new PdfDictionary();

            foreach (var (name, entry) in had)
            {
                if (given?.ContainsKey(name) == true)
                {
                    some.Set(name, entry);
                }
            }

            if (some.Count == had.Count)
            {
                kept.Set(key, value);
            }
            else if (some.Count > 0)
            {
                kept.Set(key, some);
            }
        }

        var written = record.Clone();
        written.Set(PdfName.Resources, kept);
        Weigh(Kept.KeepRecord(stream, written));
    }

    /// <summary>
    /// Gives what object <paramref name="id"/>, a form, a pattern or a font the page being written led to first, is written with in
    /// place of its own resources, or null for those it has.
    /// </summary>
    public PdfDictionary? PrunedOf(PdfObjectId id) => _holdings?.PrunedOf(id);

    /// <summary>Follows what is kept until nothing more is: a name that reaches further, met late, keeps entries of holders scanned before.</summary>
    private void Follow()
    {
        var more = true;

        while (more && !_stopped)
        {
            while (!_stopped && Kept.TryDequeue(out var kept))
            {
                copier.Check();
                Reach(kept.Category, kept.Value);
            }

            more = false;

            // Following grows the names that reach further, never the holders while they are given them.
            for (var i = 0; i < Kept.Holders && !_stopped; i++)
            {
                Weigh(EntryCost);
                more |= KeepSpread(Kept.HolderAt(i));
            }
        }
    }

    /// <summary>Keeps the resources of <paramref name="holder"/> whose name reaches further, for the names met since it was last asked.</summary>
    private bool KeepSpread(ResourceHoldings.Holder holder)
    {
        var kept = false;
        var from = holder.Spread;
        holder.Spread = Kept.Spread;

        foreach (var category in holder.Categories)
        {
            // Whichever is fewer is looked up in the other.
            if (category.Count < Kept.Spread - from)
            {
                Weigh(EntryCost);

                for (var at = 0; at < category.Count && !_stopped; at++)
                {
                    var name = category[at].Name.Value;
                    Weigh(EntryCost + name.Length);
                    kept |= Kept.Reaches(name) && Keep(holder, category, at);
                }
            }
            else
            {
                Weigh(EntryCost);

                for (var i = from; i < Kept.Spread && !_stopped; i++)
                {
                    var name = Kept.SpreadAt(i);
                    Weigh(EntryCost + name.Length);
                    kept |= category.IndexOf(name) is >= 0 and var at && Keep(holder, category, at);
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
            Enqueue(ExtGState, Raw(dictionary, ExtGState));
            Enqueue(Shading, Raw(dictionary, Shading));
        }
        else if (category == ExtGState)
        {
            Enqueue(PdfName.XObject, Load(Raw(dictionary, SMask), out _) is PdfDictionary mask ? Raw(mask, G) : PdfNull.Instance);
            Enqueue(PdfName.Font, Load(Raw(dictionary, PdfName.Font), out _) is PdfArray { Count: > 0 } font ? font[0] : PdfNull.Instance);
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

                _ = Contents(type3, glyph);
            }
        }
    }

    private void Enqueue(PdfName category, PdfObject value) => Weigh(Kept.Queue(category, value));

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
                Enqueue(PdfName.XObject, appearance);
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

        // It gives no resource, so that every name it holds reaches further.
        _ = Names(new ResourceHoldings.Holder(default, new PdfDictionary(), []), value.Bytes.Span);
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
    private ResourceHoldings.Holder? Enter(PdfObjectId id, PdfDictionary dictionary) =>
        id.Number > 0 && !Kept.Meet(PdfName.Resources, id) ? null : Hold(id, dictionary);

    /// <summary>
    /// Lists the resources of <paramref name="holder"/>'s dictionary, a category it shares with another holder of the page or of
    /// the page before listed once, and weighs what writing it again takes whatever it keeps.
    /// </summary>
    private ResourceHoldings.Holder Hold(PdfObjectId id, PdfDictionary holder)
    {
        var resources = Load(Raw(holder, PdfName.Resources), out _) as PdfDictionary ?? new PdfDictionary();
        var categories = new List<ResourceHoldings.Category>(CategoryNames.Length);
        Weigh(HolderCost);

        foreach (var name in CategoryNames)
        {
            if (!_stopped && resources.GetRaw(name) is { } value && List(name, value) is { } category)
            {
                // A bit each, and what is written of it as it is kept.
                Weigh(CategoryCost + category.Count);
                categories.Add(category);
            }
        }

        var held = Kept.Hold(id, resources, [.. categories], out var weight);
        Weigh(weight);
        return held;
    }

    /// <summary>Gives the entries of a category of resources; null where <paramref name="value"/> gives no dictionary.</summary>
    private ResourceHoldings.Category? List(PdfName name, PdfObject value)
    {
        if (value is not PdfDictionary && !(value is PdfReference reference && copier.OfSource(reference)))
        {
            return null;
        }

        if (Kept.Listed(name, value) is { } listed)
        {
            return listed;
        }

        if (Load(value, out _) is not PdfDictionary entries)
        {
            return null;
        }

        Weigh(entries.Count * (long)EntryCost);
        var category = Kept.List(name, value, entries, out var weight);
        Weigh(weight);
        return category;
    }

    /// <summary>Scans the content <paramref name="value"/> gives <paramref name="holder"/>: a stream, or an array of them read as one.</summary>
    /// <returns>The last of the array, an object of its own, and what it says the page was before the library marked it (<see cref="PageMarks"/>); null for none.</returns>
    private (PdfObjectId Last, PdfObject Record) Contents(ResourceHoldings.Holder holder, PdfObject value)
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
                (PdfObjectId Last, PdfObject Record) marked = (default, PdfNull.Instance);

                for (var i = 0; i < pieces.Count && !_stopped; i++)
                {
                    switch (Load(pieces[i], out var id))
                    {
                        case PdfNull:
                            break;
                        case PdfStream piece:
                            cut = Scan(holder, piece, cut);
                            marked = i == pieces.Count - 1 && id != default ? (id, Raw(piece.Dictionary, PageMarks.Key)) : marked;
                            break;
                        default:
                            Unread(holder, "holds a value that is no stream");
                            break;
                    }
                }

                return marked;
            default:
                Unread(holder, "is no stream");
                break;
        }

        return (default, PdfNull.Instance);
    }

    /// <summary>
    /// Keeps the resources of <paramref name="holder"/> whose name <paramref name="stream"/> writes.
    /// </summary>
    /// <param name="holder">What the content is read under.</param>
    /// <param name="stream">The content.</param>
    /// <param name="cut">Whether the stream before it ended in a name, which some readers go on reading here.</param>
    /// <returns>Whether the content ends in a name.</returns>
    private bool Scan(ResourceHoldings.Holder holder, PdfStream stream, bool cut = false)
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
    private bool Names(ResourceHoldings.Holder holder, ReadOnlySpan<byte> data)
    {
        var names = new PdfContentNames(data, stackalloc byte[PdfContentNames.Room], stackalloc char[PdfContentNames.Room]);

        while (!_stopped && names.MoveNext())
        {
            Weigh(NameCost);
            Named(holder, names.Current);
        }

        return names.EndsInName;
    }

    /// <summary>Keeps the resources <paramref name="name"/> selects: a page's are its own; any other holder's may lie further.</summary>
    private void Named(ResourceHoldings.Holder holder, ReadOnlySpan<char> name)
    {
        if (!Keep(holder, name) && !ReferenceEquals(holder, Kept.HolderAt(0)) && !holder.Holds(name))
        {
            Reaching(name);
        }
    }

    /// <summary>Keeps the resources of <paramref name="holder"/> of this name, in every category.</summary>
    /// <returns>Whether one was not kept before.</returns>
    private bool Keep(ResourceHoldings.Holder holder, ReadOnlySpan<char> name)
    {
        var kept = false;

        foreach (var category in holder.Categories)
        {
            kept |= category.IndexOf(name) is >= 0 and var at && Keep(holder, category, at);
        }

        return kept;
    }

    private bool Keep(ResourceHoldings.Holder holder, ResourceHoldings.Category category, int at)
    {
        if (!Kept.Keep(holder, category, at))
        {
            return false;
        }

        // What the holder writes of it, its dictionary being written again.
        var entry = category[at];
        Weigh(Kept.Measure(entry.Name).Weight + Kept.Measure(entry.Value).Weight);
        Kept.Queue(category, at);
        return true;
    }

    private void KeepAll(ResourceHoldings.Holder holder)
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

    /// <summary>
    /// Gives what <paramref name="limit"/> allows, and twice that where how far to go is known: a measure searched those pages
    /// within it, and the cache may have let go of more since.
    /// </summary>
    private static long Allowed(PdfLimit limit, PdfLimitGuard guard, DocumentReads? reads) =>
        guard.Bound(limit) is var bound and < int.MaxValue ? bound * (reads?.PruneUntil is null ? 1L : 2L) : long.MaxValue;

    /// <summary>Has <paramref name="name"/> kept wherever the part's resources hold it.</summary>
    private void Reaching(ReadOnlySpan<char> name)
    {
        if (!_stopped)
        {
            Kept.Reach(name);
        }
    }

    /// <summary>
    /// Keeps every resource of the page, whose content is not known whole, and reports it; where the content is another
    /// holder's, a name in it may reach the resources of any other, and the part is pruned no further.
    /// </summary>
    private void Unread(ResourceHoldings.Holder holder, string why)
    {
        if (!ReferenceEquals(holder, Kept.HolderAt(0)))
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

        if (reads is not null)
        {
            reads.PrunedUntil = new PruneExtent(_pruned, why, id);
        }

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
        var spent = _weighed >= _bound;
        _weighed += weight + reloading - _reloading;
        _reloading = reloading;

        if (reads is not null)
        {
            reads.Searched = _weighed;
        }

        if (_stopped || _weighed < _bound)
        {
            return;
        }

        Stop($"finding the resources the pages name read, decoded and listed {CountText.Bytes(_weighed)}, as much as PdfReaderLimits.MaxContentCheckLength lets it");

        // Reported once for the parts of a split, which spend one bound.
        if (!spent)
        {
            guard.Reach(PdfLimit.ContentCheck, "The content of the pages copied was not all read for the resources it names: the pages left keep every resource they had.", _position);
        }
    }

    /// <summary>Ends the pruning of the part where what it holds passes its bound, the guard reported at the content last read.</summary>
    /// <exception cref="PdfLimitExceededException">The document asked to throw at a guard.</exception>
    private void Full()
    {
        if (_stopped)
        {
            return;
        }

        Stop("finding the resources the pages name takes more memory than PdfReaderLimits.MaxResourceSearchMemory lets it");

        // Reported once for the parts of a split, however often each is measured, and once more as they are written.
        if (reads is not { SearchFilled: true })
        {
            reads?.SearchFilled = true;
            guard.Reach(PdfLimit.ResourceSearch, "The resources the content of the pages copied names take more memory to find than is allowed: the pages left keep every resource they had.", _position);
        }
    }

    private void Report(string message, PdfObjectId? id = null) =>
        entries.Add(new PdfOperationEntry(PdfOperationCode.ResourcesKept, message, (PdfPageIndex)_page, id, part));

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
            // What the copy writes as nothing is not read for it, but where a field above the annotation gives its default
            // appearance: the merge of the forms may write that on the annotation itself.
            if (hop == MaxChain || !copier.OfSource(reference) || (once != DA && copier.WritesNothing(reference.Id)) || (once is not null && !Kept.Meet(once, reference.Id)))
            {
                id = default;
                return PdfNull.Instance;
            }

            id = reference.Id;
            value = copier.Read(id);
            Weigh(EntryCost);
            Kept.Check();
        }

        return value;
    }

    /// <summary>Gives an entry as it is written, a missing one as the null it reads as.</summary>
    private static PdfObject Raw(PdfDictionary dictionary, PdfName key) => dictionary.GetRaw(key) ?? PdfNull.Instance;
}
