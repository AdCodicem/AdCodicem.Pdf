using System.Collections;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Everything the search for the resources pages use keeps from one object to the next, and the account of the memory it takes
/// (<see cref="PdfResourceUsage"/>): the collections are private, and each member that adds to one counts what it adds, so that
/// nothing is kept without being counted.
/// </summary>
/// <remarks>
/// <para>
/// One total, under <see cref="PdfReaderLimits.MaxResourceSearchMemory"/>: what is let go with the page (<see cref="Held"/>) and what is kept
/// for the part (<see cref="KeptForPart"/>), the categories the page before listed and the reader's tables with them. Past it, <paramref name="full"/> is told, once, and the
/// caller keeps every resource from there.
/// </para>
/// <para>
/// The figures are the memory of the runtime's own collections and of the object model, about, a table counted at twice its
/// entries for the room it grows by. A direct value is counted with what holds it, since keeping it keeps it alive; an object
/// behind a reference is not, the reader's cache answering for it.
/// </para>
/// </remarks>
/// <param name="bound">The most held, in bytes, about.</param>
/// <param name="tables">Gives how many entries the reader's tables of what was loaded hold, which it keeps for the search (<see cref="PdfObjectCopier.ReloadTables"/>).</param>
/// <param name="full">Told where the total passed the bound.</param>
internal sealed class ResourceHoldings(long bound, Func<int> tables, Action full)
{
    /// <summary>What a name that reaches further takes beside its characters: the string, and its places in a list and in a set.</summary>
    private const int NameCost = 96;

    /// <summary>What a holder takes, its records and the dictionary it is written with.</summary>
    private const int HolderCost = 1024;

    /// <summary>What a category takes for each holder that gives it, beside a bit an entry, and once for the page.</summary>
    private const int CategoryCost = 512;

    /// <summary>What an entry takes in the tables a category is listed in, and in the dictionary listed.</summary>
    private const int EntryCost = 128;

    /// <summary>What an entry takes in the dictionary a holder is written with, or in the queue.</summary>
    private const int PlaceCost = 64;

    /// <summary>What a value written direct takes, beside its bytes.</summary>
    private const int ValueCost = 64;

    /// <summary>What sixty-four numbers in a row take, where one of them was met.</summary>
    private const int BlockCost = 80;

    /// <summary>The longest a real number is written, expanded: the smallest double's.</summary>
    private const int MaxRealLength = 350;

    /// <summary>What a value weighs where it is written or walked, beside its length (<see cref="Size.Weight"/>).</summary>
    private const int WritingCost = 16;

    /// <summary>The room a collection of a page may keep for the next.</summary>
    private const int KeptRoom = 1024;

    private static readonly string[] Implicit = ["DefaultGray", "DefaultRGB", "DefaultCMYK"];

    private readonly List<string> _spread = [.. Implicit];
    private readonly HashSet<string> _spreadSet = new(Implicit, StringComparer.Ordinal);

    /// <summary>What was met, by what it was met as, one of a dozen.</summary>
    private readonly Dictionary<PdfName, Numbers> _met = [];

    private readonly List<Holder> _holders = [];
    private readonly Queue<(PdfName Category, PdfObject Value)> _queue = new();

    /// <summary>
    /// The categories the page at hand listed, and those the page before it did: holders that share one, as the pages that
    /// inherit it do, list it once, and what is held follows the pages at hand rather than the document.
    /// </summary>
    private Dictionary<(PdfName Name, PdfObjectId Id, PdfDictionary? Direct), Category> _listed = [];

    private Dictionary<(PdfName Name, PdfObjectId Id, PdfDictionary? Direct), Category> _listedBefore = [];

    /// <summary>
    /// What the holders the page led to are written with, until the next page is begun: kept once they are written, as an object of the page
    /// that refers to one is compared by what it leads to as written.
    /// </summary>
    private readonly Dictionary<PdfObjectId, PdfDictionary> _pruned = [];

    /// <summary>What the last content stream of the page at hand says the page was before the library marked it, as it is written, until the next page is begun.</summary>
    private (PdfObjectId Stream, PdfDictionary? Value) _record;

    /// <summary>The direct values left to measure.</summary>
    private readonly Stack<PdfObject> _direct = new();

    private bool _told;

    /// <summary>What the categories the page at hand listed take, and those only the page before it did.</summary>
    private long _heldListed;

    private long _heldBefore;

    /// <summary>Gets what is kept for the page at hand, in bytes, about.</summary>
    public long Held { get; private set; }

    /// <summary>Gets what is kept for the part, in bytes, about, the reader's tables aside.</summary>
    public long KeptForPart { get; private set; }

    /// <summary>Gets how many holders the page at hand led to for the first time, itself the first.</summary>
    public int Holders => _holders.Count;

    /// <summary>Gets how many names reach further.</summary>
    public int Spread => _spread.Count;

    /// <summary>Lets go of what the page before kept, what was pruned for it and never written included, but for the categories it listed.</summary>
    public void BeginPage()
    {
        (_listed, _listedBefore) = (_listedBefore, _listed);
        Clear(_listed);
        ClearPage();
        Held = 0;
        (_heldBefore, _heldListed) = (_heldListed, 0);
    }

    /// <summary>Lets go of everything: the search ended.</summary>
    public void Release()
    {
        Clear(_listed);
        Clear(_listedBefore);
        ClearPage();
        _met.Clear();
        _spread.Clear();
        _spread.TrimExcess();
        _spreadSet.Clear();
        _spreadSet.TrimExcess();
        Held = 0;
        _heldListed = 0;
        _heldBefore = 0;
        KeptForPart = 0;
    }

    /// <summary>Gives holder <paramref name="at"/> of the page at hand.</summary>
    public Holder HolderAt(int at) => _holders[at];

    /// <summary>
    /// Records that object <paramref name="id"/> was met as <paramref name="role"/>, for the part; false where it was already.
    /// </summary>
    public bool Meet(PdfName role, PdfObjectId id)
    {
        if (!_met.TryGetValue(role, out var met))
        {
            met = new Numbers();
            _met.Add(role, met);
        }

        var first = met.Add(id, out var block);

        if (block)
        {
            KeptForPart += BlockCost;
            Check();
        }

        return first;
    }

    /// <summary>Tells the caller, once, where what is held, the reader's tables included, passed the bound.</summary>
    public void Check()
    {
        if (!_told && Held + _heldBefore + KeptForPart + ((long)tables() * BlockCost) > bound)
        {
            _told = true;
            full();
        }
    }

    /// <summary>Has <paramref name="name"/> reach further from then on; does nothing for one that does.</summary>
    public void Reach(ReadOnlySpan<char> name)
    {
        if (_spreadSet.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name))
        {
            return;
        }

        KeptForPart += NameCost + (2L * name.Length);
        Check();

        // One name may be as long as a stream decodes to.
        if (_told)
        {
            return;
        }

        var text = name.ToString();
        _ = _spreadSet.Add(text);
        _spread.Add(text);
    }

    /// <summary>Tells whether <paramref name="name"/> reaches further.</summary>
    public bool Reaches(string name) => _spreadSet.Contains(name);

    /// <summary>Gives name <paramref name="at"/> of those that reach further, in the order they were met.</summary>
    public string SpreadAt(int at) => _spread[at];

    /// <summary>Has <paramref name="value"/> followed as <paramref name="category"/>: a value no resource can be is not kept.</summary>
    /// <returns>What walking it weighs.</returns>
    public long Queue(PdfName category, PdfObject value)
    {
        if (value is not (PdfReference or PdfName or PdfArray or PdfDictionary))
        {
            return 0;
        }

        var size = Measure(value);
        HoldMore(PlaceCost + size.Held);
        _queue.Enqueue((category, value));
        return size.Weight;
    }

    /// <summary>Has entry <paramref name="at"/> of <paramref name="category"/> followed, once however many holders share it.</summary>
    public void Queue(Category category, int at)
    {
        if (category.Follow(at))
        {
            // The category holds the value.
            HoldMore(PlaceCost);
            _queue.Enqueue((category.Name, category[at].Value));
        }
    }

    /// <summary>Takes the next resource to follow.</summary>
    public bool TryDequeue(out (PdfName Category, PdfObject Value) next) => _queue.TryDequeue(out next);

    /// <summary>
    /// Finds the category <paramref name="value"/> gives, where the page at hand or the one before listed it, by the number it is
    /// named by or, written direct, by the dictionary itself.
    /// </summary>
    public Category? Listed(PdfName name, PdfObject value)
    {
        var key = KeyOf(name, value);

        if (_listed.TryGetValue(key, out var category))
        {
            return category;
        }

        if (_listedBefore.TryGetValue(key, out category))
        {
            _heldBefore -= category.Size;
            HoldListed(category);
            _listed.Add(key, category);
        }

        return category;
    }

    /// <summary>Lists <paramref name="entries"/>, the category <paramref name="value"/> gives.</summary>
    /// <param name="name">The category's name.</param>
    /// <param name="value">What gives it.</param>
    /// <param name="entries">What it holds.</param>
    /// <param name="weight">What walking the values written direct in it weighs.</param>
    public Category List(PdfName name, PdfObject value, PdfDictionary entries, out long weight)
    {
        var size = Measure(entries);
        weight = size.Weight;
        var category = new Category(name, entries, CategoryCost + (entries.Count * (long)EntryCost) + size.Held);
        HoldListed(category);
        _listed.Add(KeyOf(name, value), category);
        return category;
    }

    /// <summary>
    /// Adds the holder of content object <paramref name="id"/> is to the page's, with the categories listed of its resources.
    /// </summary>
    /// <param name="id">The object's number; none for the page, or for a font written direct.</param>
    /// <param name="resources">Its resources.</param>
    /// <param name="categories">Their categories, each listed.</param>
    /// <param name="weight">What walking the values of no category weighs.</param>
    public Holder Hold(PdfObjectId id, PdfDictionary resources, Category[] categories, out long weight)
    {
        // The dictionary is kept with the holder, and holds what is of no category direct.
        weight = 0;
        long held = HolderCost;

        foreach (var (key, value) in resources)
        {
            if (!Lists(categories, key))
            {
                var size = Measure(value);
                weight += Measure(key).Weight + size.Weight;
                held += PlaceCost + size.Held;
            }
        }

        foreach (var category in categories)
        {
            held += CategoryCost + (category.Count / 8);
        }

        HoldMore(held);
        var holder = new Holder(id, resources, categories);
        _holders.Add(holder);
        return holder;
    }

    /// <summary>
    /// Has <paramref name="holder"/> keep entry <paramref name="at"/> of <paramref name="category"/>; false where it did already.
    /// </summary>
    public bool Keep(Holder holder, Category category, int at)
    {
        if (!holder.Keep(category, at))
        {
            return false;
        }

        // Its place in the dictionary the holder is written with.
        HoldMore(PlaceCost);
        return true;
    }

    /// <summary>Settles what each holder of the page but itself is written with, where that is less than it gives.</summary>
    public void Prune()
    {
        for (var i = 1; i < _holders.Count; i++)
        {
            // A font written direct in its resources has no number to be written under: its own resources stay.
            if (_holders[i] is { Id.Number: > 0 } holder && holder.Pruned() is { } resources)
            {
                _pruned[holder.Id] = resources;
            }
        }
    }

    /// <summary>
    /// Gives what object <paramref name="id"/> of the source is written with in place of its own resources, or null for those
    /// it has: an object pruned for an earlier page and not written then is written whole.
    /// </summary>
    public PdfDictionary? PrunedOf(PdfObjectId id) => _pruned.GetValueOrDefault(id);

    /// <summary>Keeps <paramref name="record"/>, what content stream <paramref name="stream"/> is written with for what it says the page at hand was.</summary>
    /// <returns>What writing it weighs.</returns>
    public long KeepRecord(PdfObjectId stream, PdfDictionary record)
    {
        var size = Measure(record);
        _record = (stream, record);
        HoldMore(size.Held);
        return size.Weight;
    }

    /// <summary>Gives what <see cref="KeepRecord"/> kept for content stream <paramref name="id"/>, or null for any other object.</summary>
    public PdfDictionary? RecordOf(PdfObjectId id) => id == _record.Stream ? _record.Value : null;

    /// <summary>
    /// Gives what writing <paramref name="value"/> weighs and what it takes in memory, what it holds direct included.
    /// </summary>
    public Size Measure(PdfObject value)
    {
        var (weight, held) = (0L, 0L);
        _direct.Push(value);

        while (_direct.TryPop(out var item))
        {
            weight += WritingCost;
            held += ValueCost;

            switch (item)
            {
                case PdfName text:
                    // Each byte escaped, at worst.
                    weight += 3L * text.Value.Length;
                    held += 2L * text.Value.Length;
                    break;
                case PdfString text:
                    weight += 4L * text.Length;
                    held += text.Length;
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

        if (_direct.Capacity > KeptRoom)
        {
            _direct.TrimExcess();
        }

        return new Size(weight, held);
    }

    private static (PdfName Name, PdfObjectId Id, PdfDictionary? Direct) KeyOf(PdfName name, PdfObject value) =>
        value is PdfReference reference ? (name, reference.Id, null) : (name, default, (PdfDictionary)value);

    private static bool Lists(Category[] categories, PdfName name)
    {
        foreach (var category in categories)
        {
            if (category.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    private static void Clear(Dictionary<(PdfName Name, PdfObjectId Id, PdfDictionary? Direct), Category> listed)
    {
        listed.Clear();

        if (listed.Capacity > KeptRoom)
        {
            listed.TrimExcess();
        }
    }

    private void ClearPage()
    {
        _holders.Clear();
        _queue.Clear();
        _pruned.Clear();
        _record = default;

        if (_holders.Capacity > KeptRoom)
        {
            _holders.TrimExcess();
        }

        if (_queue.Capacity > KeptRoom)
        {
            _queue.TrimExcess();
        }

        if (_pruned.Capacity > KeptRoom)
        {
            _pruned.TrimExcess();
        }
    }

    private void HoldListed(Category category)
    {
        _heldListed += category.Size;
        HoldMore(category.Size);
    }

    private void HoldMore(long size)
    {
        Held += size;

        Check();
    }

    /// <summary>What a value weighs where it is written, and what it takes in memory.</summary>
    internal readonly record struct Size(long Weight, long Held);

    /// <summary>Objects met: a bit each, sixty-four numbers in a row, of one generation, to an entry.</summary>
    private sealed class Numbers
    {
        private readonly Dictionary<long, ulong> _bits = new(SeededComparer.Instance);

        /// <summary>Adds object <paramref name="id"/>; false where it was there.</summary>
        /// <param name="id">The object.</param>
        /// <param name="block">Whether an entry was added for it.</param>
        public bool Add(PdfObjectId id, out bool block)
        {
            ref var bits = ref CollectionsMarshal.GetValueRefOrAddDefault(_bits, ((long)id.Generation << 32) | (uint)(id.Number >> 6), out var there);
            var bit = 1UL << (id.Number & 63);
            var first = (bits & bit) == 0;
            bits |= bit;
            block = !there;
            return first;
        }
    }

    /// <summary>What content is read under, and which of its resources it keeps.</summary>
    internal sealed class Holder(PdfObjectId id, PdfDictionary resources, Category[] categories)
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
    internal sealed class Category
    {
        private readonly (PdfName Name, PdfObject Value)[] _entries;
        private readonly Dictionary<string, int> _places;
        private readonly BitArray _followed;

        public Category(PdfName name, PdfDictionary source, long size)
        {
            Name = name;
            Size = size;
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

        /// <summary>Gets what it takes in memory, in bytes, about.</summary>
        public long Size { get; }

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
