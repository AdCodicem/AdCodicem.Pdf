using System.Globalization;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>Adds layers to a document's (<c>/OCProperties</c>).</summary>
/// <remarks>
/// The catalog is given properties, a default configuration and lists of its own: one that is an object of the file may be named elsewhere, as the list of all layers is
/// by a configuration that shows them all, and is left as it is. PDF/A-2 to PDF/A-4 ask that every configuration have a name of its own, and that each that orders layers
/// order them all (ISO 19005-2 and -3, 6.9; ISO 19005-4, 6.10): every document is kept so.
/// </remarks>
internal static class LayerEditor
{
    /// <summary>The name given to a default configuration that has none.</summary>
    private const string ConfigurationName = "Layers";

    /// <summary>Gives the object of <paramref name="document"/>'s catalog.</summary>
    /// <exception cref="InvalidOperationException">The trailer names none.</exception>
    public static PdfObjectId CatalogOf(PdfDocument document) =>
        document.Trailer.GetRaw(PdfName.Root) is PdfReference root && document.GetObject(root.Id) is PdfDictionary
            ? root.Id
            : throw new InvalidOperationException("The document's trailer names no catalog that could list a layer: repair the document first.");

    /// <summary>Adds a layer.</summary>
    /// <param name="document">The document, whose claims let it through.</param>
    /// <param name="name">Its name.</param>
    /// <param name="options">How it is added.</param>
    /// <param name="mark">What says that it was made for marks, and for which; null for none.</param>
    /// <returns>What names it.</returns>
    /// <exception cref="InvalidOperationException">The document has no catalog that could list it.</exception>
    public static PdfReference Add(PdfDocument document, string name, PdfLayerOptions options, PdfName? mark = null)
    {
        var root = CatalogOf(document);
        var declared = document.Layers.Reader.Layers;
        var catalog = ((PdfDictionary)document.GetObject(root)).Clone();
        var properties = catalog.GetDictionary(LayerKeys.OCProperties)?.Clone() ?? new PdfDictionary(2);

        var configuration = properties.GetDictionary(LayerKeys.D)?.Clone() ?? new PdfDictionary(4);
        var others = properties.GetArray(LayerKeys.Configs);

        // Each object once, and a name many share: a file may name one as many times as it is long.
        var values = new AnnotationValues(document, AnnotationUse.Edited);

        if (string.IsNullOrEmpty(configuration.GetText(LayerKeys.Name)))
        {
            configuration.Set(LayerKeys.Name, PdfString.FromText(NameOf(others, values)));
        }

        var group = new PdfDictionary(5);
        group.Set(PdfName.Type, LayerKeys.OCG);
        group.Set(LayerKeys.Name, PdfString.FromText(name));

        if (!options.IsVisible || options.Visibility != PdfVisibility.EverywhereAlike)
        {
            HaveConsidered(document.Layers.Reader, configuration, group);
        }
        else if (IntentOf(document.Layers.Reader, configuration) is { } intent)
        {
            group.Set(LayerKeys.Intent, intent);
        }

        var isPrintedOnly = options.Visibility == PdfVisibility.OnlyWhenPrinted;

        if (options.Visibility != PdfVisibility.EverywhereAlike)
        {
            var usage = new PdfDictionary(2);
            usage.Set(LayerKeys.View, StateOf(LayerKeys.ViewState, !isPrintedOnly));
            usage.Set(LayerKeys.Print, StateOf(LayerKeys.PrintState, isPrintedOnly));
            group.Set(LayerKeys.Usage, usage);
        }

        if (mark is not null)
        {
            group.Set(LayerKeys.Mark, mark);
        }

        var added = document.AddObject(group);
        Append(properties, LayerKeys.OCGs, added);

        // The one of the two lists that says what the configuration does not start from.
        if (options.IsVisible == (configuration.GetName(LayerKeys.BaseState) == LayerKeys.Off))
        {
            Append(configuration, options.IsVisible ? LayerKeys.On : LayerKeys.Off, added);
        }

        if (configuration.GetArray(LayerKeys.Order) is null)
        {
            // Some viewers list every layer where there is no order.
            configuration.Set(LayerKeys.Order, new PdfArray(declared.Select(PdfObject (layer) => document.ReferenceTo(layer.Id))));
        }

        if (options.IsListedInPanel)
        {
            Append(configuration, LayerKeys.Order, added);

            if (others is not null)
            {
                properties.Set(LayerKeys.Configs, Ordering(document, others, added, values));
            }
        }

        if (options.IsLocked)
        {
            Append(configuration, LayerKeys.Locked, added);
        }

        if (options.Visibility != PdfVisibility.EverywhereAlike)
        {
            Append(configuration, LayerKeys.AS, Applied(LayerKeys.View, added));
            Append(configuration, LayerKeys.AS, Applied(LayerKeys.Print, added));
        }

        properties.Set(LayerKeys.D, configuration);
        catalog.Set(LayerKeys.OCProperties, properties);
        document.SetObject(root, catalog);
        return added;
    }

    /// <summary>Gives the intent a layer needs for <paramref name="configuration"/> to consider it; null where it considers one that says none.</summary>
    private static PdfName? IntentOf(LayerReader reader, PdfDictionary configuration)
    {
        var intents = reader.Intents(configuration.GetRaw(LayerKeys.Intent));
        return intents.Count == 0 || intents.Contains(PdfLayerIntent.View) || intents.Contains(PdfLayerIntent.All) ? null : PdfName.Get(intents[0].Value);
    }

    /// <summary>
    /// Has <paramref name="configuration"/> consider the layer <paramref name="group"/> is, whose state it says to no effect otherwise: by an intent it has, or by one of the library's
    /// where it has none, so that no other layer is considered that was not.
    /// </summary>
    /// <param name="reader">What reads the document's layers.</param>
    /// <param name="configuration">The configuration, to be written.</param>
    /// <param name="group">The layer, to be written.</param>
    public static void HaveConsidered(LayerReader reader, PdfDictionary configuration, PdfDictionary group)
    {
        var intents = reader.Intents(configuration.GetRaw(LayerKeys.Intent));

        if (intents.Contains(PdfLayerIntent.All) || reader.Intents(group.GetRaw(LayerKeys.Intent)).Any(intents.Contains))
        {
            return;
        }

        if (intents.Count == 0)
        {
            configuration.Set(LayerKeys.Intent, LayerKeys.OwnIntent);
            group.Set(LayerKeys.Intent, LayerKeys.OwnIntent);
        }
        else if (IntentOf(reader, configuration) is { } intent)
        {
            group.Set(LayerKeys.Intent, intent);
        }
        else
        {
            _ = group.Remove(LayerKeys.Intent);
        }
    }

    private static PdfDictionary StateOf(PdfName key, bool isOn)
    {
        var state = new PdfDictionary(1);
        state.Set(key, isOn ? LayerKeys.On : LayerKeys.Off);
        return state;
    }

    /// <summary>Gives what has viewers apply the usage named as <paramref name="usage"/>, the event it is for, to <paramref name="layer"/>.</summary>
    private static PdfDictionary Applied(PdfName usage, PdfReference layer)
    {
        var application = new PdfDictionary(3);
        application.Set(LayerKeys.Event, usage);
        application.Set(LayerKeys.Category, new PdfArray([usage]));
        application.Set(LayerKeys.OCGs, new PdfArray([layer]));
        return application;
    }

    private static void Append(PdfDictionary holder, PdfName key, PdfObject item)
    {
        holder.Set(key, With(holder.GetArray(key), item));
    }

    /// <summary>Gives a name none of <paramref name="configurations"/> has.</summary>
    private static string NameOf(PdfArray? configurations, AnnotationValues values)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < configurations?.Count; i++)
        {
            // A longer one is none that is given here.
            _ = (configurations[i] is not PdfReference named || values.IsNew(named.Target(), "configuration's name")) && values.Text(configurations[i].AsDictionary(), LayerKeys.Name) is { Length: <= 32 } name && taken.Add(name);
        }

        var given = ConfigurationName;

        for (var number = 2; taken.Contains(given); number++)
        {
            given = string.Create(CultureInfo.InvariantCulture, $"{ConfigurationName} {number}");
        }

        return given;
    }

    /// <summary>
    /// Gives the configurations, each that orders layers ordering the one added as well: a configuration that is an object is changed once, where it is, and those that name one
    /// order name another, which is written once.
    /// </summary>
    private static PdfArray Ordering(PdfDocument document, PdfArray configurations, PdfReference added, AnnotationValues values)
    {
        var ordering = new PdfArray(configurations.Count);
        var orders = new Dictionary<PdfObjectId, PdfReference>();

        foreach (var held in configurations)
        {
            var kept = held;

            if (held.Resolve() is PdfDictionary configuration && configuration.GetArray(LayerKeys.Order) is { } order
                && (held is not PdfReference shared || values.IsNew(shared.Target(), "configuration")))
            {
                var changed = configuration.Clone();

                // An order that is an object may be another list too: that of the layers shown, for one.
                if (configuration.GetRaw(LayerKeys.Order) is PdfReference listed)
                {
                    if (!orders.TryGetValue(listed.Target(), out var written))
                    {
                        orders.Add(listed.Target(), written = Ordering(document, listed.Target(), With(order, added)));
                    }

                    changed.Set(LayerKeys.Order, written);
                }
                else
                {
                    changed.Set(LayerKeys.Order, With(order, added));
                }

                if (held is PdfReference own)
                {
                    document.SetObject(own.Target(), changed);
                }
                else
                {
                    kept = changed;
                }
            }

            ordering.Add(kept);
        }

        return ordering;
    }

    /// <summary>Writes <paramref name="order"/>, which was <paramref name="held"/>: where that is where a layer added before wrote it, as another object otherwise.</summary>
    private static PdfReference Ordering(PdfDocument document, PdfObjectId held, PdfArray order)
    {
        if (document.Changes?.HasWrittenOrder(held.Number) == true)
        {
            document.SetObject(held, order);
            return document.ReferenceTo(held);
        }

        var written = document.AddObject(order);
        document.Changes!.WroteOrder(written.Id.Number);
        return written;
    }

    private static PdfArray With(PdfArray? list, PdfObject item)
    {
        var with = list?.Clone() ?? new PdfArray(1);
        with.Add(item);
        return with;
    }
}
