using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the parts' optional content (<c>/OCProperties</c>; M06, *Catalog structures*): every layer kept as itself, with
/// the visibility its part gave it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Groups.</b> The groups (<c>/OCGs</c>) and membership dictionaries are unioned, never shared: two groups of two parts
/// under one <c>/Name</c> are two layers (<see cref="PdfObjectCopier.Shareable"/>). A group the page content names and the
/// one <c>/OCGs</c> lists are the same object of the output, the part's copier mapping both.
/// </para>
/// <para>
/// <b>The default configuration.</b> In <c>/D</c>, <c>/ON</c>, <c>/OFF</c> and <c>/Locked</c> are unioned; a part whose
/// configuration starts its groups off (<c>/BaseState /OFF</c>) gives <c>/OFF</c> every group it lists but does not turn
/// on, since the output's starts them on. <c>/Order</c> keeps each part's tree: under the part's title where it has one and
/// the output has several parts, its items at the top level otherwise. <c>/RBGroups</c> are concatenated; <c>/AS</c> is
/// merged by event and category, the groups of one usage application unioned; <c>/Intent</c> is the union of the parts'.
/// <c>/Name</c>, <c>/Creator</c> and <c>/ListMode</c> are the base's.
/// </para>
/// <para>
/// <b>Other configurations.</b> <c>/Configs</c> are concatenated, each as its part wrote it.
/// </para>
/// <para>
/// <b>Conformance.</b> PDF/A-2 to PDF/A-4 ask that each configuration have a name of its own and that an <c>/Order</c> list
/// every group of the file (ISO 19005-2, 6.9); PDF/UA-1, that each have a name (ISO 14289-1, 7.10). Where the merge breaks
/// either where every part kept it — the base has no layers, so <c>/D</c> has no name; two parts' configurations share a
/// name; <c>/D</c> orders the groups of some parts and not those of a part that orders none; a configuration of
/// <c>/Configs</c> orders its own part's groups alone, with another part's groups beside them —, <see cref="PdfABreak"/>
/// and <see cref="PdfUABreak"/> tell the conformance claims why.
/// </para>
/// </remarks>
internal sealed class OptionalContentMerge : CatalogMerge
{
    /// <summary>The key of the catalog that lists the layers.</summary>
    internal static readonly PdfName OCProperties = PdfName.Get("OCProperties");

    /// <summary>The key that lists the groups, each a layer.</summary>
    internal static readonly PdfName OCGs = PdfName.Get("OCGs");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName On = PdfName.Get("ON");
    private static readonly PdfName Off = PdfName.Get("OFF");
    private static readonly PdfName Locked = PdfName.Get("Locked");
    private static readonly PdfName Order = PdfName.Get("Order");
    private static readonly PdfName RBGroups = PdfName.Get("RBGroups");
    private static readonly PdfName AS = PdfName.Get("AS");
    private static readonly PdfName Intent = PdfName.Get("Intent");
    private static readonly PdfName BaseState = PdfName.Get("BaseState");
    private static readonly PdfName Configs = PdfName.Get("Configs");
    private static readonly PdfName Name = PdfName.Get("Name");
    private static readonly PdfName Event = PdfName.Get("Event");
    private static readonly PdfName Category = PdfName.Get("Category");
    private static readonly PdfName View = PdfName.Get("View");
    private static readonly PdfName All = PdfName.Get("All");

    private const string UnnamedDefault = "the merged layers' default configuration has no name, the base having no layers";

    /// <summary>The keys of <c>/D</c> taken from the base alone.</summary>
    private static readonly PdfName[] BaseKeys = [Name, PdfName.Get("Creator"), PdfName.Get("ListMode")];

    private readonly References _groups = new();
    private readonly References _on = new();
    private readonly References _off = new();
    private readonly References _locked = new();
    private readonly PdfArray _order = new();
    private readonly PdfArray _radioButtons = new();
    private readonly PdfArray _configs = new();
    private readonly List<PdfName> _intents = [];
    private readonly HashSet<PdfName> _intentSet = [];

    /// <summary>The usage applications, in the order met, and the place of each event and category among them.</summary>
    private readonly List<(PdfDictionary Application, References Groups)> _usage = [];
    private readonly Dictionary<string, int> _usageIndex = new(StringComparer.Ordinal);

    private readonly PdfDictionary _base = new();
    private bool _seen;

    /// <summary>The name of each configuration written, and the part it came from.</summary>
    private readonly Dictionary<string, int> _names = new(StringComparer.Ordinal);

    /// <summary>The parts with an ordered configuration among their <c>/Configs</c>, each once.</summary>
    private readonly List<int> _orderedConfigs = [];

    private bool _baseLayered;
    private bool _sharedName;
    private bool _unordered;
    private int _grouped;
    private int _groupedPart;

    /// <summary>
    /// Gets why the layers written break PDF/A-2 to PDF/A-4's rules on optional content where every part kept them, or null:
    /// set once the layers are written.
    /// </summary>
    public string? PdfABreak { get; private set; }

    /// <summary>Gets why the layers written break PDF/UA-1's rule on optional content where every part kept it, or null.</summary>
    public string? PdfUABreak { get; private set; }

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == OCProperties;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.Catalog.GetDictionary(OCProperties) is not { } properties)
        {
            return;
        }

        _seen = true;
        var index = part.Source.Index;
        var copier = part.Copier;
        var buffer = part.Buffer;
        var groups = new References();
        Add(groups, copier.Carry(properties.GetArray(OCGs) ?? new PdfArray(0), buffer));
        _groups.AddRange(groups);
        var grouped = groups.Count > 0;

        if (grouped)
        {
            _grouped++;
            _groupedPart = index;
        }

        _baseLayered |= part.Source.IsBase;

        if (properties.GetDictionary(D) is { } configuration)
        {
            _unordered |= grouped && configuration.GetArray(Order) is not { Count: > 0 };

            if (part.Source.IsBase && configuration.GetText(Name) is { } name)
            {
                AddName(name, index);
            }

            var on = new References();
            Add(on, copier.Carry(configuration.GetArray(On) ?? new PdfArray(0), buffer));
            _on.AddRange(on);
            Add(_off, copier.Carry(configuration.GetArray(Off) ?? new PdfArray(0), buffer));
            Add(_locked, copier.Carry(configuration.GetArray(Locked) ?? new PdfArray(0), buffer));

            if (configuration.GetName(BaseState) == Off)
            {
                foreach (var group in groups)
                {
                    if (!on.Contains(group))
                    {
                        _off.Add(group);
                    }
                }
            }

            AddOrder(part.Source, output, copier.Carry(configuration.GetArray(Order) ?? new PdfArray(0), buffer));
            AddArrays(_radioButtons, copier.Carry(configuration.GetArray(RBGroups) ?? new PdfArray(0), buffer));
            ref var monitor = ref part.Source.Document.Reader.Monitor;
            AddUsage(copier.Carry(configuration.GetArray(AS) ?? new PdfArray(0), buffer), ref monitor);
            AddIntents(configuration.Get(Intent), ref monitor);

            if (part.Source.IsBase)
            {
                foreach (var key in BaseKeys)
                {
                    if (configuration.GetRaw(key) is { } value)
                    {
                        _base.Set(key, copier.Carry(value, buffer));
                    }
                }
            }
        }
        else
        {
            _unordered |= grouped;
            AddIntent(View);
        }

        if (properties.GetArray(Configs) is { } configurations)
        {
            AddArrays(_configs, copier.Carry(configurations, buffer), flatten: false);
            var ordered = false;

            for (var i = 0; i < configurations.Count; i++)
            {
                if (configurations.Resolved(i) is PdfDictionary other)
                {
                    ordered |= other.GetArray(Order) is { Count: > 0 };

                    if (other.GetText(Name) is { } name)
                    {
                        AddName(name, index);
                    }
                }
            }

            if (ordered)
            {
                _orderedConfigs.Add(index);
            }
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (!_seen)
        {
            return;
        }

        var configuration = new PdfDictionary();

        foreach (var (key, value) in _base)
        {
            configuration.Set(key, value);
        }

        Set(configuration, On, _on.ToArray());
        Set(configuration, Off, _off.ToArray());
        Set(configuration, Locked, _locked.ToArray());
        Set(configuration, Order, _order);
        Set(configuration, RBGroups, _radioButtons);

        if (_usage.Count > 0)
        {
            var usage = new PdfArray(_usage.Count);

            foreach (var (application, groups) in _usage)
            {
                application.Set(OCGs, groups.ToArray());
                usage.Add(application);
            }

            configuration.Set(AS, usage);
        }

        if (_intentSet.Contains(All))
        {
            configuration.Set(Intent, All);
        }
        else if (_intents.Count > 1)
        {
            configuration.Set(Intent, new PdfArray(_intents));
        }
        else if (_intents.Count == 1 && _intents[0] != View)
        {
            configuration.Set(Intent, _intents[0]);
        }

        PdfABreak = !_baseLayered ? UnnamedDefault
            : _sharedName ? "two parts' layer configurations share a name"
            : _order.Count > 0 && _unordered ? "the merged layers' order leaves out those of a part that orders none"
            : OrdersAlone() ? "a part's layer configuration orders its own layers alone"
            : null;
        PdfUABreak = !_baseLayered ? UnnamedDefault : null;

        var properties = new PdfDictionary(3);
        properties.Set(OCGs, _groups.ToArray());
        properties.Set(D, configuration);
        Set(properties, Configs, _configs);
        output.Catalog.Set(OCProperties, properties);
    }

    /// <summary>Whether a configuration of <c>/Configs</c> orders its part's groups while another part's are written too.</summary>
    private bool OrdersAlone()
    {
        foreach (var part in _orderedConfigs)
        {
            if (_grouped > 1 || (_grouped == 1 && _groupedPart != part))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Notes a configuration's name, and whether a configuration of another part has it too.</summary>
    private void AddName(string name, int part)
    {
        if (!_names.TryAdd(name, part))
        {
            _sharedName |= _names[name] != part;
        }
    }

    /// <summary>Adds the references an array carried holds, a group named twice once.</summary>
    private static void Add(References into, PdfObject carried)
    {
        if (carried is not PdfArray array)
        {
            return;
        }

        foreach (var item in array)
        {
            if (item is PdfReference reference)
            {
                into.Add(reference);
            }
        }
    }

    /// <summary>Adds each element of an array carried: each array it holds where <paramref name="flatten"/>, else each element.</summary>
    private static void AddArrays(PdfArray into, PdfObject carried, bool flatten = true)
    {
        if (carried is not PdfArray array)
        {
            return;
        }

        foreach (var item in array)
        {
            if (!flatten || item is PdfArray)
            {
                into.Add(item);
            }
        }
    }

    /// <summary>Adds a part's <c>/Order</c>: under its title where the output has several parts and it has one.</summary>
    private void AddOrder(in CatalogSource part, CatalogOutput output, PdfObject carried)
    {
        if (carried is not PdfArray { Count: > 0 } order)
        {
            return;
        }

        if (part.Reported is not null && part.Title is { Length: > 0 } title)
        {
            var labeled = new PdfArray(order.Count + 1);
            labeled.Add(PdfString.FromText(title));

            foreach (var item in order)
            {
                labeled.Add(item);
            }

            _order.Add(labeled);
            return;
        }

        foreach (var item in order)
        {
            _order.Add(item);
        }
    }

    /// <summary>
    /// Merges a part's usage applications into those met, by event and category: each application's key is built once, in
    /// time linear in its categories, however many a hostile array lists.
    /// </summary>
    private void AddUsage(PdfObject carried, ref OperationMonitor monitor)
    {
        if (carried is not PdfArray applications)
        {
            return;
        }

        foreach (var item in applications)
        {
            if (item is not PdfDictionary application || application.GetName(Event) is not { } @event)
            {
                continue;
            }

            monitor.Check();
            var key = new StringBuilder(@event.Value);

            if (application.GetRaw(Category) is PdfArray categories)
            {
                foreach (var category in categories)
                {
                    _ = key.Append(' ').Append(category is PdfName name ? name.Value : "?");
                }
            }

            var groups = new References();
            Add(groups, application.GetRaw(OCGs) ?? new PdfArray(0));

            var text = key.ToString();

            if (_usageIndex.TryGetValue(text, out var index))
            {
                _usage[index].Groups.AddRange(groups);
            }
            else
            {
                _usageIndex.Add(text, _usage.Count);
                _usage.Add((application, groups));
            }
        }
    }

    /// <summary>Adds the intents of a part's default configuration: <c>/View</c> where it names none.</summary>
    private void AddIntents(PdfObject? intent, ref OperationMonitor monitor)
    {
        switch (intent)
        {
            case PdfName name:
                AddIntent(name);
                break;
            case PdfArray names:
                foreach (var item in names)
                {
                    monitor.Check();

                    if (item.Resolve() is PdfName named)
                    {
                        AddIntent(named);
                    }
                }

                break;
            default:
                AddIntent(View);
                break;
        }
    }

    /// <summary>Adds an intent met for the first time: a set answers, so that a hostile array of names costs linear time.</summary>
    private void AddIntent(PdfName name)
    {
        if (_intentSet.Add(name))
        {
            _intents.Add(name);
        }
    }

    private static void Set(PdfDictionary dictionary, PdfName key, PdfArray value)
    {
        if (value.Count > 0)
        {
            dictionary.Set(key, value);
        }
    }

    /// <summary>References to objects of the output, in the order met, each once.</summary>
    private sealed class References
    {
        private readonly List<PdfReference> _references = [];
        private readonly HashSet<PdfObjectId> _ids = [];

        public void Add(PdfReference reference)
        {
            if (_ids.Add(reference.Id))
            {
                _references.Add(reference);
            }
        }

        public void AddRange(References references)
        {
            foreach (var reference in references._references)
            {
                Add(reference);
            }
        }

        public bool Contains(PdfReference reference) => _ids.Contains(reference.Id);

        public int Count => _references.Count;

        public PdfArray ToArray() => new(_references);

        public List<PdfReference>.Enumerator GetEnumerator() => _references.GetEnumerator();
    }
}
