using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Finds the layer an annotation names, or makes it.</summary>
internal static class AnnotationLayers
{
    private static readonly PdfName OCG = PdfName.Get("OCG");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName On = PdfName.Get("ON");
    private static readonly PdfName Configs = PdfName.Get("Configs");
    private static readonly PdfName Order = PdfName.Get("Order");

    /// <summary>Gives the first of the document's layers known as <paramref name="name"/>; one added, shown, where there is none.</summary>
    /// <exception cref="InvalidOperationException">There is none, and the trailer names no catalog to list it.</exception>
    public static PdfReference Named(PdfDocument document, string name)
    {
        var listed = document.Catalog?.GetDictionary(OptionalContentMerge.OCProperties);
        var groups = listed?.GetArray(OptionalContentMerge.OCGs);

        // Each group once, and a name many share: a file may list one group, or one name, as many times as it is long.
        var values = new AnnotationValues(document, AnnotationUse.Edited);

        for (var i = 0; i < groups?.Count; i++)
        {
            if (groups[i] is PdfReference known && values.IsNew(known.Target(), "group") && values.Text(known.AsDictionary(), AnnotationKeys.Name) == name)
            {
                return known;
            }
        }

        if (document.Trailer.GetRaw(PdfName.Root) is not PdfReference root || root.Resolve() is not PdfDictionary catalog)
        {
            throw new InvalidOperationException("The document's trailer gives no catalog object that would list the layer: repair the document first.");
        }

        var group = new PdfDictionary(2);
        group.Set(PdfName.Type, OCG);
        group.Set(AnnotationKeys.Name, PdfString.FromText(name));
        var added = document.AddObject(group);

        // A layer its configuration does not name is as the base state says, on unless the file says otherwise: it is named on.
        var properties = listed?.Clone() ?? new PdfDictionary(2);
        properties.Set(OptionalContentMerge.OCGs, With(properties.GetArray(OptionalContentMerge.OCGs), added));
        var configuration = properties.GetDictionary(D)?.Clone() ?? new PdfDictionary(2);

        // PDF/A-2 to PDF/A-4 ask that a configuration have a name of its own, and that an order list every layer (ISO 19005-2, 6.9).
        var configurations = properties.GetArray(Configs);

        if (string.IsNullOrEmpty(configuration.GetText(AnnotationKeys.Name)))
        {
            configuration.Set(AnnotationKeys.Name, PdfString.FromText(NameOf(configurations, values)));
        }

        // Where nothing orders the layers there are, a viewer lists them as it will, this one as the others.
        if (configuration.GetArray(Order) is { } order)
        {
            configuration.Set(Order, With(order, added));
        }
        else if (groups is not { Count: > 0 })
        {
            configuration.Set(Order, With(null, added));
        }

        configuration.Set(On, With(configuration.GetArray(On), added));
        properties.Set(D, configuration);

        if (configurations is not null)
        {
            properties.Set(Configs, Ordering(document, configurations, added, values));
        }

        var changed = catalog.Clone();
        changed.Set(OptionalContentMerge.OCProperties, properties);
        document.SetObject(root.Target(), changed);
        return added;
    }

    /// <summary>Gives a name none of <paramref name="configurations"/> has.</summary>
    private static string NameOf(PdfArray? configurations, AnnotationValues values)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < configurations?.Count; i++)
        {
            // A longer one is none that is given here.
            _ = (configurations[i] is not PdfReference named || values.IsNew(named.Target(), "configuration's name")) && values.Text(configurations[i].AsDictionary(), AnnotationKeys.Name) is { Length: <= 32 } name && taken.Add(name);
        }

        var given = "Layers";

        for (var number = 2; taken.Contains(given); number++)
        {
            given = string.Create(CultureInfo.InvariantCulture, $"Layers {number}");
        }

        return given;
    }

    /// <summary>
    /// Gives the configurations, each that orders the layers ordering the one added as well: a configuration or an order that is an object is changed once,
    /// where it is, however many name it.
    /// </summary>
    private static PdfArray Ordering(PdfDocument document, PdfArray configurations, PdfReference added, AnnotationValues values)
    {
        var ordering = new PdfArray(configurations.Count);

        foreach (var held in configurations)
        {
            var kept = held;

            if (held.AsDictionary() is { } configuration && configuration.GetArray(Order) is { } order && (held is not PdfReference shared || values.IsNew(shared.Target(), "configuration")))
            {
                if (configuration.GetRaw(Order) is PdfReference listed)
                {
                    if (values.IsNew(listed.Target(), "order"))
                    {
                        document.SetObject(listed.Target(), With(order, added));
                    }
                }
                else
                {
                    var changed = configuration.Clone();
                    changed.Set(Order, With(order, added));

                    if (held is PdfReference own)
                    {
                        document.SetObject(own.Target(), changed);
                    }
                    else
                    {
                        kept = changed;
                    }
                }
            }

            ordering.Add(kept);
        }

        return ordering;
    }

    private static PdfArray With(PdfArray? groups, PdfReference added)
    {
        var with = groups?.Clone() ?? new PdfArray(1);
        with.Add(added);
        return with;
    }
}
