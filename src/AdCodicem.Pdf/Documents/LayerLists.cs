using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Takes layers out of the lists of a document's <c>/OCProperties</c>.</summary>
/// <remarks>
/// A list, a configuration or a usage application that is an object of its own is changed there, once however many name it: written in each that does, one
/// of a few kilobytes would become gigabytes. What is gone through is weighed.
/// </remarks>
/// <param name="document">The document.</param>
/// <param name="layers">The layers to take out.</param>
/// <param name="weigh">Weighs what is gone through.</param>
internal sealed class LayerLists(PdfDocument document, HashSet<PdfObjectId> layers, Action<long> weigh)
{
    private const int EntryCost = 16;

    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName AS = PdfName.Get("AS");
    private static readonly PdfName Order = PdfName.Get("Order");
    private static readonly PdfName Configs = PdfName.Get("Configs");

    /// <summary>The entries of a configuration that name layers, but for its usage applications.</summary>
    private static readonly PdfName[] Lists = [PdfName.Get("ON"), PdfName.Get("OFF"), PdfName.Get("Locked"), Order, PdfName.Get("RBGroups")];

    /// <summary>Whether each object gone through, by number, stays: false for one that named the layers alone.</summary>
    private readonly Dictionary<int, bool> _stays = new(SeededComparer.Instance);

    /// <summary>The layers the document lists, which are no list themselves.</summary>
    private readonly HashSet<PdfObjectId> _listed = [];

    /// <summary>Gives <paramref name="listed"/>, the value of <c>/OCProperties</c>, without the layers: null where that leaves none.</summary>
    public PdfObject? Without(PdfObject listed)
    {
        if (listed.Resolve() is not PdfDictionary properties || properties.GetArray(OptionalContentMerge.OCGs) is not { } groups)
        {
            return listed;
        }

        weigh(groups.Count * (long)EntryCost);
        _listed.UnionWith(groups.OfType<PdfReference>().Select(static group => group.Id));

        if (!_listed.Overlaps(layers))
        {
            return listed;
        }

        if (List(properties.GetRaw(OptionalContentMerge.OCGs)!) is not { } left)
        {
            return null;
        }

        var written = properties.Clone();
        written.Set(OptionalContentMerge.OCGs, left);

        // The default configuration is required, even where it names nothing.
        if (properties.GetDictionary(D) is { } configuration)
        {
            written.Set(D, Without(configuration, out _));
        }

        if (properties.GetArray(Configs) is not null)
        {
            Put(written, Configs, Items(properties.GetRaw(Configs)!, Configuration));
        }

        return written;
    }

    private PdfObject? Configuration(PdfObject raw) => Dictionary(raw, held => Without(held, out var isEmptied) is var left && isEmptied ? null : left);

    private PdfObject? Application(PdfObject raw) => Dictionary(raw, usage =>
    {
        if (usage.GetArray(OptionalContentMerge.OCGs) is not { Count: > 0 } || usage.GetRaw(OptionalContentMerge.OCGs) is not { } groups)
        {
            return usage;
        }

        if (List(groups) is not { } left)
        {
            return null;
        }

        return ReferenceEquals(left, groups) ? usage : With(usage, OptionalContentMerge.OCGs, left);
    });

    /// <summary>Gives <paramref name="configuration"/> without the layers, itself where none of what is written in it names one, and whether it named no other.</summary>
    /// <remarks>
    /// An <c>/Order</c> emptied stays, empty: a document that had none before the layers were merged into it is left with one, since the two cannot be told apart
    /// once merged.
    /// </remarks>
    private PdfDictionary Without(PdfDictionary configuration, out bool isEmptied)
    {
        var written = configuration;
        var names = false;

        foreach (var key in Lists)
        {
            if (configuration.GetArray(key) is { Count: > 0 })
            {
                Take(key, List(configuration.GetRaw(key)!));
            }
        }

        if (configuration.GetArray(AS) is { Count: > 0 })
        {
            Take(AS, Items(configuration.GetRaw(AS)!, Application));
        }

        isEmptied = !ReferenceEquals(written, configuration) && !names;
        return written;

        void Take(PdfName key, PdfObject? left)
        {
            names |= left is not null;

            if (!ReferenceEquals(left, configuration.GetRaw(key)))
            {
                written = ReferenceEquals(written, configuration) ? configuration.Clone() : written;
                // A viewer may list every layer where there is no order.
                Put(written, key, left ?? (key == Order ? new PdfArray(0) : null));
            }
        }
    }

    /// <summary>
    /// Gives <paramref name="raw"/>, a list of layers, without those to take out: itself where nothing written in it names one, null where it named no other. A list
    /// in it goes with the last layer it named, its label with it.
    /// </summary>
    private PdfObject? List(PdfObject raw)
    {
        var open = new Stack<Frame>();
        var isKnown = !TryOpen(raw, open, out var stays);

        if (isKnown)
        {
            return stays ? raw : null;
        }

        while (true)
        {
            var frame = open.Peek();

            if (frame.Next < frame.List.Count)
            {
                var item = frame.List[frame.Next++];

                if (item is PdfReference reference && layers.Contains(reference.Id))
                {
                    frame.IsLess = true;
                }
                else if (!TryOpen(item, open, out stays))
                {
                    frame.Take(item, item, stays);
                }

                continue;
            }

            _ = open.Pop();
            var left = Settle(frame.Raw, frame.List, frame.IsLess ? frame.Left : frame.List, frame.IsLess && frame.Left.All(static item => item is PdfString));

            if (!open.TryPeek(out var outer))
            {
                return left;
            }

            outer.Take(frame.Raw, left, left is not null);
        }
    }

    /// <summary>Opens <paramref name="raw"/> where it is a list not gone through yet; otherwise, says whether it stays.</summary>
    private bool TryOpen(PdfObject raw, Stack<Frame> open, out bool stays)
    {
        stays = true;

        if ((raw is PdfReference reference && _listed.Contains(reference.Id)) || !IsNew(raw, out var value, out stays) || value is not PdfArray list)
        {
            return false;
        }

        weigh(list.Count * (long)EntryCost);
        open.Push(new Frame(raw, list));
        return true;
    }

    /// <summary>Gives <paramref name="raw"/>, a list of dictionaries, each as <paramref name="item"/> gives it, but for those it gives null for: null where that leaves none.</summary>
    private PdfObject? Items(PdfObject raw, Func<PdfObject, PdfObject?> item)
    {
        if (!IsNew(raw, out var value, out var stays) || value is not PdfArray list)
        {
            return stays ? raw : null;
        }

        weigh(list.Count * (long)EntryCost);
        var frame = new Frame(raw, list);

        foreach (var held in list)
        {
            var left = item(held);
            frame.Take(held, left, left is not null);
        }

        return Settle(raw, list, frame.IsLess ? frame.Left : list, frame.IsLess && frame.Left.Count == 0);
    }

    private PdfObject? Dictionary(PdfObject raw, Func<PdfDictionary, PdfDictionary?> without)
    {
        if (!IsNew(raw, out var value, out var stays) || value is not PdfDictionary dictionary)
        {
            return stays ? raw : null;
        }

        weigh(dictionary.Count * (long)EntryCost);
        var left = without(dictionary);
        return Settle(raw, dictionary, left ?? dictionary, left is null);
    }

    /// <summary>Whether <paramref name="raw"/> was not gone through yet, and what it is; otherwise, whether it stays. One gone through within itself stays.</summary>
    private bool IsNew(PdfObject raw, out PdfObject value, out bool stays)
    {
        (value, stays) = (raw, true);

        if (raw is not PdfReference reference)
        {
            return true;
        }

        (var last, value) = LayerRemoval.Follow(reference);

        if (_stays.TryGetValue(last.Id.Number, out stays))
        {
            return false;
        }

        _stays.Add(last.Id.Number, stays = true);
        return true;
    }

    /// <summary>
    /// Gives what stands for <paramref name="raw"/>, whose value was <paramref name="before"/> and is now <paramref name="left"/>: null where it goes, and where it
    /// is an object, itself, which is changed.
    /// </summary>
    private PdfObject? Settle(PdfObject raw, PdfObject before, PdfObject left, bool goes)
    {
        if (raw is not PdfReference reference)
        {
            return goes ? null : left;
        }

        var last = LayerRemoval.Follow(reference).Last;

        if (goes)
        {
            _stays[last.Id.Number] = false;
            return null;
        }

        if (!ReferenceEquals(before, left))
        {
            document.SetObject(last.Id, left);
        }

        return raw;
    }

    private static PdfDictionary With(PdfDictionary dictionary, PdfName key, PdfObject value)
    {
        var written = dictionary.Clone();
        written.Set(key, value);
        return written;
    }

    private static void Put(PdfDictionary into, PdfName key, PdfObject? value)
    {
        if (value is null)
        {
            _ = into.Remove(key);
        }
        else
        {
            into.Set(key, value);
        }
    }

    /// <summary>A list being gone through.</summary>
    /// <param name="raw">What names it.</param>
    /// <param name="list">The list.</param>
    private sealed class Frame(PdfObject raw, PdfArray list)
    {
        public PdfObject Raw { get; } = raw;

        public PdfArray List { get; } = list;

        /// <summary>Gets what stays of it.</summary>
        public PdfArray Left { get; } = new(list.Count);

        /// <summary>Gets or sets whether that is not the list as it was.</summary>
        public bool IsLess { get; set; }

        public int Next { get; set; }

        public void Take(PdfObject item, PdfObject? left, bool stays)
        {
            IsLess |= !stays || !ReferenceEquals(item, left);

            if (stays)
            {
                Left.Add(left!);
            }
        }
    }
}
