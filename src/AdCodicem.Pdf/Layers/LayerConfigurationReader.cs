using System.Collections.ObjectModel;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>Reads a configuration of a document's layers, and evaluates it.</summary>
/// <param name="reader">What reads the document's layers.</param>
/// <param name="dictionary">The configuration.</param>
/// <param name="standard">The document's default configuration, whose order and radio sets this one has where it gives none; null for that one itself.</param>
internal sealed class LayerConfigurationReader(LayerReader reader, PdfDictionary dictionary, LayerConfigurationReader? standard) : ILayerConfigurationSource
{
    private const string WalkName = "reading of a configuration of the layers";

    private HashSet<PdfObjectId>? _hidden;
    private ReadOnlyCollection<PdfLayer>? _shown;
    private ReadOnlyCollection<PdfLayer>? _locked;
    private IReadOnlyList<IReadOnlyList<PdfLayer>>? _radioGroups;
    private IReadOnlyList<PdfLayerPanelItem>? _panel;
    private bool _isConflictReported;

    /// <summary>The usages a configuration may have applied (ISO 32000-1, 8.11.4.4).</summary>
    [Flags]
    private enum Categories
    {
        None = 0,
        View = 1,
        Print = 2,
        Export = 4,
        Zoom = 8,
        Language = 16,
        User = 32,
    }

    /// <summary>Gets the configuration.</summary>
    public PdfDictionary Dictionary => dictionary;

    /// <summary>Gets what reads the document's layers.</summary>
    public LayerReader Reader => reader;

    /// <summary>Gets how many entries the lists read hold, each list one more.</summary>
    public long Entries { get; private set; }

    /// <summary>Gets a value indicating whether it is the document's default configuration.</summary>
    public bool IsDefault => standard is null;

    /// <inheritdoc/>
    public IReadOnlyList<PdfLayer> ReadShown() => Read(() =>
    {
        if (_shown is null)
        {
            HashSet<PdfObjectId> hidden = [.. Hidden()];
            hidden.ExceptWith(Ignored());
            _shown = reader.Layers.Where(layer => !hidden.Contains(layer.Id)).ToList().AsReadOnly();
            Count(_shown.Count);
        }

        return _shown;
    });

    /// <inheritdoc/>
    public IReadOnlyList<PdfLayer> ReadLocked() =>
        Read(() =>
        {
            if (_locked is null)
            {
                _locked = LayersOf(dictionary.GetArray(LayerKeys.Locked)).Distinct(EqualityComparer<PdfLayer>.Default).ToList().AsReadOnly();
                Count(_locked.Count);
            }

            return _locked;
        });

    /// <inheritdoc/>
    public IReadOnlyList<IReadOnlyList<PdfLayer>> ReadRadioGroups() => Read(RadioGroups);

    /// <inheritdoc/>
    public IReadOnlyList<PdfLayerPanelItem> ReadPanel() => Read(Panel);

    /// <summary>Lets go of what was read of the lists, which is read again if it is asked for.</summary>
    public void Forget() => (_hidden, _shown, _locked, _radioGroups, _panel, Entries) = (null, null, null, null, null, 0);

    /// <summary>Gives what is shown where the document is opened for <paramref name="event"/>.</summary>
    public PdfLayerVisibility VisibilityFor(PdfLayerEvent @event, PdfLayerContext context) => Read(() =>
    {
        var hidden = StartHidden(@event, context);
        var ignored = Ignored();
        hidden.ExceptWith(ignored);
        return new PdfLayerVisibility(hidden, ignored, reader.Owner);
    });

    /// <summary>
    /// Gives the layers shown for <paramref name="event"/> because the configuration has none of their intents, which one that had <paramref name="intents"/> as well would hide.
    /// </summary>
    public IReadOnlyList<PdfLayer> HiddenByIntents(PdfLayerEvent @event, IReadOnlySet<PdfLayerIntent> intents) => Read(() =>
    {
        var ignored = Ignored();
        var hidden = StartHidden(@event, PdfLayerContext.Default);
        return reader.Layers.Where(layer => ignored.Contains(layer.Id) && hidden.Contains(layer.Id) && (intents.Contains(PdfLayerIntent.All) || layer.Intents.Any(intents.Contains))).ToList();
    });

    /// <summary>Gives the layers hidden for <paramref name="event"/>, whatever their intents.</summary>
    private HashSet<PdfObjectId> StartHidden(PdfLayerEvent @event, PdfLayerContext context)
    {
        var hidden = new HashSet<PdfObjectId>(Hidden());

        foreach (var (layer, isShown) in Recommended(@event, context))
        {
            _ = isShown ? hidden.Remove(layer.Id) : hidden.Add(layer.Id);
        }

        return hidden;
    }

    private T Read<T>(Func<T> read)
    {
        var before = Entries;

        try
        {
            return reader.Walk(WalkName, read);
        }
        finally
        {
            reader.Keep(this, Entries - before);
        }
    }

    /// <summary>Counts a list just read, which is kept, and what it holds.</summary>
    private void Count(int entries) => Entries += entries + 1L;

    private IReadOnlyList<IReadOnlyList<PdfLayer>> RadioGroups()
    {
        if (standard is not null && dictionary.GetArray(LayerKeys.RBGroups) is null)
        {
            return standard.RadioGroups();
        }

        if (_radioGroups is not null)
        {
            return _radioGroups;
        }

        var met = new HashSet<PdfObjectId>();
        _radioGroups = (dictionary.GetArray(LayerKeys.RBGroups) ?? [])
            .Select(set => reader.First(set, met))
            .OfType<PdfArray>()
            .Select(IReadOnlyList<PdfLayer> (set) => LayersOf(set).Distinct(EqualityComparer<PdfLayer>.Default).ToList().AsReadOnly())
            .ToList()
            .AsReadOnly();
        Count(_radioGroups.Sum(static set => set.Count + 1));
        return _radioGroups;
    }

    private IReadOnlyList<PdfLayerPanelItem> Panel()
    {
        if (standard is not null && dictionary.GetArray(LayerKeys.Order) is null)
        {
            return standard.Panel();
        }

        if (_panel is not null)
        {
            return _panel;
        }

        var lines = new List<PdfLayerPanelItem>();
        var met = new HashSet<PdfObjectId>();
        var open = new Stack<(PdfArray List, int Next, int Level)>();

        if (dictionary.GetRaw(LayerKeys.Order) is { } order && reader.First(order, met) is PdfArray lists)
        {
            open.Push((lists, 0, 0));
        }

        while (open.TryPop(out var list))
        {
            if (list.Next == list.List.Count)
            {
                continue;
            }

            var item = list.List[list.Next];
            open.Push(list with { Next = list.Next + 1 });

            if (reader.LayerNamedBy(item) is { } layer)
            {
                lines.Add(new PdfLayerPanelLayer(layer, list.Level));
            }
            else if (reader.First(item, met) is PdfArray { Count: > 0 } nested)
            {
                var title = reader.Text(nested[0]);

                if (title is not null)
                {
                    lines.Add(new PdfLayerPanelTitle(title, list.Level));
                }

                open.Push((nested, title is null ? 0 : 1, list.Level + 1));
            }
        }

        Count(lines.Count);
        return _panel = lines.AsReadOnly();
    }

    /// <summary>Gives the layers the configuration starts hidden, whatever their intents.</summary>
    private HashSet<PdfObjectId> Hidden()
    {
        if (_hidden is not null)
        {
            return _hidden;
        }

        var state = dictionary.GetName(LayerKeys.BaseState);
        HashSet<PdfObjectId> hidden = state == LayerKeys.Off ? [.. reader.Layers.Select(static layer => layer.Id)]
            : state == LayerKeys.Unchanged && standard is not null ? [.. standard.Hidden()]
            : [];

        hidden.ExceptWith(LayersOf(dictionary.GetArray(LayerKeys.On)).Select(static layer => layer.Id));
        hidden.UnionWith(LayersOf(dictionary.GetArray(LayerKeys.Off)).Select(static layer => layer.Id));

        if (!_isConflictReported && RadioGroups().Any(set => set.Count(layer => !hidden.Contains(layer.Id)) > 1))
        {
            _isConflictReported = true;
            reader.Report(
                PdfDiagnosticCode.LayerRadioGroupConflict,
                "A configuration of the layers shows two layers of one set, of which a viewer shows one at a time: both are read as shown.");
        }

        Count(hidden.Count);
        return _hidden = hidden;
    }

    /// <summary>Gives the layers whose intents the configuration does not have, which hide nothing.</summary>
    private HashSet<PdfObjectId> Ignored()
    {
        var ignored = new HashSet<PdfObjectId>();
        var intents = new HashSet<PdfLayerIntent>(reader.Intents(dictionary.GetRaw(LayerKeys.Intent)));

        if (intents.Contains(PdfLayerIntent.All))
        {
            return ignored;
        }

        // The intents many layers share are looked at once.
        var considered = new Dictionary<ReadOnlyCollection<PdfLayerIntent>, bool>(ReferenceEqualityComparer.Instance);

        foreach (var layer in reader.Layers)
        {
            // As the reader made each layer's.
            var held = (ReadOnlyCollection<PdfLayerIntent>)layer.Intents;

            if (!considered.TryGetValue(held, out var isConsidered))
            {
                considered.Add(held, isConsidered = held.Any(intents.Contains));
            }

            if (!isConsidered)
            {
                _ = ignored.Add(layer.Id);
            }
        }

        return ignored;
    }

    private IEnumerable<PdfLayer> LayersOf(PdfArray? list) => (list ?? []).Select(reader.LayerNamedBy).OfType<PdfLayer>();

    /// <summary>Gives whether each layer whose usage applies to <paramref name="event"/> is to be shown: where all that applies says so.</summary>
    private Dictionary<PdfLayer, bool> Recommended(PdfLayerEvent @event, PdfLayerContext context)
    {
        var name = PdfName.Get(@event.ToString());
        var recommended = new Dictionary<PdfLayer, bool>();

        // A list many applications share is gone through once, for all they ask of it.
        var lists = new Dictionary<PdfObjectId, (PdfReference List, Categories Asked)>();
        var categories = new Dictionary<PdfObjectId, Categories>();
        var met = new HashSet<PdfObjectId>();
        var audiences = new Audiences(context);

        foreach (var item in dictionary.GetArray(LayerKeys.AS) ?? [])
        {
            if (reader.First(item, met) is not PdfDictionary application || application.GetName(LayerKeys.Event) != name)
            {
                continue;
            }

            var asked = CategoriesOf(application.GetRaw(LayerKeys.Category), categories);

            if (application.GetRaw(LayerKeys.OCGs) is PdfReference shared)
            {
                var holder = reader.HolderOf(shared);
                lists[holder] = (shared, lists.GetValueOrDefault(holder).Asked | asked);
                continue;
            }

            Recommend(application.GetArray(LayerKeys.OCGs), asked, context, audiences, recommended);
        }

        foreach (var (list, asked) in lists.Values)
        {
            Recommend(list.Resolve() as PdfArray, asked, context, audiences, recommended);
        }

        return recommended;
    }

    private Categories CategoriesOf(PdfObject? value, Dictionary<PdfObjectId, Categories> memo)
    {
        PdfObjectId? holder = value is PdfReference reference ? reader.HolderOf(reference) : null;

        if (holder is { } met && memo.TryGetValue(met, out var known))
        {
            return known;
        }

        var categories = value.AsArray()?.Aggregate(Categories.None, static (all, item) => all | CategoryOf(item.AsName())) ?? CategoryOf(value.AsName());

        if (holder is { } id)
        {
            memo.Add(id, categories);
        }

        return categories;
    }

    private static Categories CategoryOf(PdfName? name) => name?.Value switch
    {
        "View" => Categories.View,
        "Print" => Categories.Print,
        "Export" => Categories.Export,
        "Zoom" => Categories.Zoom,
        "Language" => Categories.Language,
        "User" => Categories.User,
        _ => Categories.None,
    };

    private void Recommend(
        PdfArray? list, Categories asked, PdfLayerContext context, Audiences audiences, Dictionary<PdfLayer, bool> recommended)
    {
        if (asked == Categories.None)
        {
            return;
        }

        var layers = LayersOf(list).ToList();
        var hasExactLanguage = asked.HasFlag(Categories.Language) && context.Language is { } language
            && layers.Exists(layer => layer.Usage.Language?.Language == language);

        foreach (var layer in layers)
        {
            var usage = layer.Usage;
            bool? isShown = null;
            Take(Categories.View, usage.IsViewed);
            Take(Categories.Print, usage.IsPrinted);
            Take(Categories.Export, usage.IsExported);
            Take(Categories.Zoom, context.Zoom is { } zoom ? usage.Zoom?.Contains(zoom) : null);
            Take(Categories.Language, context.Language is { } reads && usage.Language is { } written ? Reads(reads, written, hasExactLanguage) : null);
            Take(Categories.User, usage.Audience is { } audience ? audiences.IsFor(audience) : null);

            if (isShown is { } shown)
            {
                recommended[layer] = shown && recommended.GetValueOrDefault(layer, true);
            }

            void Take(Categories category, bool? isAsked)
            {
                if (asked.HasFlag(category) && isAsked is { } says)
                {
                    isShown = says && isShown != false;
                }
            }
        }
    }

    /// <summary>
    /// Tells whether a layer in the language <paramref name="written"/> is for a reader of <paramref name="language"/>: in that one, or, where no layer of the list is,
    /// the preferred one in the same language of another place.
    /// </summary>
    private static bool Reads(PdfLanguage language, PdfLayerLanguage written, bool hasExact) =>
        hasExact
            ? written.Language == language
            : written.IsPreferred && Primary(written.Language).Equals(Primary(language), StringComparison.OrdinalIgnoreCase);

    private static ReadOnlySpan<char> Primary(PdfLanguage language)
    {
        var tag = language.Value.AsSpan();
        return tag.IndexOf('-') is >= 0 and var end ? tag[..end] : tag;
    }

    /// <summary>Tells who the layers are for, looking once through the names many of them share.</summary>
    /// <param name="context">Who reads the document.</param>
    private sealed class Audiences(PdfLayerContext context)
    {
        private readonly Dictionary<ReadOnlyCollection<string>, bool> _individuals = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<ReadOnlyCollection<string>, bool> _titles = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<ReadOnlyCollection<string>, bool> _organizations = new(ReferenceEqualityComparer.Instance);

        /// <summary>Tells whether <paramref name="audience"/> has the reader; null where the context does not say who they are.</summary>
        public bool? IsFor(PdfLayerAudience audience)
        {
            var (reader, known) = audience.Kind switch
            {
                PdfLayerAudienceKind.Individual => (context.Individual, _individuals),
                PdfLayerAudienceKind.Title => (context.Title, _titles),
                _ => (context.Organization, _organizations),
            };

            if (reader is null)
            {
                return null;
            }

            // As the reader made each audience's.
            var names = (ReadOnlyCollection<string>)audience.Names;

            if (!known.TryGetValue(names, out var isFor))
            {
                known.Add(names, isFor = names.Contains(reader, StringComparer.Ordinal));
            }

            return isFor;
        }
    }
}
