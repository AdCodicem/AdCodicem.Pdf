using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Finds the layer an annotation names, or makes it.</summary>
internal static class AnnotationLayers
{
    private static readonly PdfName OCG = PdfName.Get("OCG");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Order = PdfName.Get("Order");

    /// <summary>Gives the first of the document's layers known as <paramref name="name"/>; one added, shown, where there is none.</summary>
    /// <exception cref="InvalidOperationException">There is none, and the trailer names no catalog to list it.</exception>
    public static PdfReference Named(PdfDocument document, string name)
    {
        var listed = document.Catalog?.GetDictionary(OptionalContentMerge.OCProperties);
        var groups = listed?.GetArray(OptionalContentMerge.OCGs);

        for (var i = 0; i < groups?.Count; i++)
        {
            if (groups[i] is PdfReference known && known.AsDictionary().GetText(AnnotationKeys.Name) == name)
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
        configuration.Set(Order, With(configuration.GetArray(Order), added));
        configuration.Set(On, With(configuration.GetArray(On), added));
        properties.Set(D, configuration);

        var changed = catalog.Clone();
        changed.Set(OptionalContentMerge.OCProperties, properties);
        document.SetObject(root.Target(), changed);
        return added;
    }

    private static readonly PdfName On = PdfName.Get("ON");

    private static PdfArray With(PdfArray? groups, PdfReference added)
    {
        var with = groups?.Clone() ?? new PdfArray(1);
        with.Add(added);
        return with;
    }
}
