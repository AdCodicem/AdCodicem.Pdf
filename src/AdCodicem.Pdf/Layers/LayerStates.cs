using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>Has layers shown or hidden when the document opens, whatever for: what becomes of those that were to go, and that something left as it is still waits on.</summary>
internal static class LayerStates
{
    /// <summary>Writes the states of some layers in the default configuration, which must exist for it, and takes out the usages that would change them.</summary>
    /// <param name="document">The document.</param>
    /// <param name="layers">The layers, and whether each is shown.</param>
    public static void Fix(PdfDocument document, IReadOnlyDictionary<PdfObjectId, bool> layers)
    {
        var root = new ObjectPlace(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Target(), []);
        var raw = document.Catalog!.GetRaw(LayerKeys.OCProperties);
        var place = root.EndBelow(LayerKeys.OCProperties, raw);
        var configuration = raw.AsDictionary().GetDictionary(LayerKeys.D)?.Clone() ?? new PdfDictionary();

        foreach (var (key, isShown) in new[] { (LayerKeys.On, true), (LayerKeys.Off, false) })
        {
            var others = (configuration.GetArray(key) ?? []).Where(value => !IsOneOf(value));
            configuration.Set(key, new PdfArray([.. others, .. layers.Where(layer => layer.Value == isShown).Select(layer => document.ReferenceTo(layer.Key))]));
        }

        if (configuration.GetArray(LayerKeys.AS) is { } applications)
        {
            configuration.Set(LayerKeys.AS, new PdfArray(applications.Select(Without)));
        }

        place.Edit(document, held => held.Set(LayerKeys.D, configuration), keepsCopy: true);

        // Some viewers follow what a layer says of its use though no configuration applies it.
        foreach (var layer in layers.Keys)
        {
            new ObjectPlace(layer, []).Edit(document, static held => held.Remove(LayerKeys.Usage), keepsCopy: true);
        }

        bool IsOneOf(PdfObject value) => value is PdfReference reference && layers.ContainsKey(reference.Target());

        PdfObject Without(PdfObject application)
        {
            if (application.AsDictionary() is not { } usage || usage.GetArray(LayerKeys.OCGs) is not { } groups || !groups.Any(IsOneOf))
            {
                return application;
            }

            var written = usage.Clone();
            written.Set(LayerKeys.OCGs, new PdfArray(groups.Where(value => !IsOneOf(value))));
            return written;
        }
    }
}
