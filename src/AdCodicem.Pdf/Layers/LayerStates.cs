using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>Has layers shown or hidden when the document opens, whatever for: what becomes of those that were to go, and that something left as it is still waits on.</summary>
internal static class LayerStates
{
    private const int EntryCost = 16;

    /// <summary>Writes the states of some layers in the default configuration, which must exist for it, and takes out the usages that would change them.</summary>
    /// <param name="document">The document.</param>
    /// <param name="layers">The layers, and whether each is shown.</param>
    /// <param name="weigh">Weighs what is gone through.</param>
    /// <remarks>
    /// A usage application, or its list of layers, that is an object of its own is left as it is, for what else may name it, and written once more without the layers, for all that
    /// name it here.
    /// </remarks>
    public static void Fix(PdfDocument document, IReadOnlyDictionary<PdfObjectId, bool> layers, Action<long> weigh)
    {
        // What each was written anew as, null for what stays. Apart: a file may name one object as both, or have an application name itself as its list.
        var usages = new Dictionary<int, PdfObject?>(SeededComparer.Instance);
        var lists = new Dictionary<int, PdfObject?>(SeededComparer.Instance);
        var root = new ObjectPlace(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Target(), []);
        var raw = document.Catalog!.GetRaw(LayerKeys.OCProperties);
        var place = root.EndBelow(LayerKeys.OCProperties, raw);
        var configuration = raw.AsDictionary().GetDictionary(LayerKeys.D)?.Clone() ?? new PdfDictionary();

        foreach (var (key, isShown) in new[] { (LayerKeys.On, true), (LayerKeys.Off, false) })
        {
            var listed = configuration.GetArray(key) ?? [];
            weigh(listed.Count * (long)EntryCost);
            configuration.Set(key, new PdfArray([.. listed.Where(value => !IsOneOf(value)), .. layers.Where(layer => layer.Value == isShown).Select(layer => document.ReferenceTo(layer.Key))]));
        }

        if (configuration.GetArray(LayerKeys.AS) is { } applications)
        {
            weigh(applications.Count * (long)EntryCost);
            configuration.Set(LayerKeys.AS, new PdfArray(applications.Select(application => Once(application, usages, Application))));
        }

        // Read once: each layer written has the document's read again by who asks for them.
        var reader = document.Layers.Reader;

        foreach (var (layer, isShown) in layers)
        {
            new ObjectPlace(layer, []).Edit(
                document,
                held =>
                {
                    // Some viewers follow what a layer says of its use though no configuration applies it.
                    _ = held.Remove(LayerKeys.Usage);

                    if (!isShown)
                    {
                        LayerEditor.HaveConsidered(reader, configuration, held);
                    }
                },
                keepsCopy: true);
        }

        place.Edit(document, held => held.Set(LayerKeys.D, configuration), keepsCopy: true);

        bool IsOneOf(PdfObject value) => value is PdfReference reference && (layers.ContainsKey(reference.Id) || layers.ContainsKey(reference.Target()));

        PdfObject Once(PdfObject value, Dictionary<int, PdfObject?> written, Func<PdfObject, PdfObject> without)
        {
            if (value is not PdfReference reference)
            {
                return without(value);
            }

            var number = reference.Target().Number;

            if (!written.TryGetValue(number, out var left))
            {
                var held = value.Resolve();
                left = without(held);
                written.Add(number, left = ReferenceEquals(held, left) ? null : document.AddObject(left));
            }

            return left ?? value;
        }

        PdfObject Application(PdfObject value)
        {
            if (value is not PdfDictionary application || application.GetRaw(LayerKeys.OCGs) is not { } groups || Once(groups, lists, List) is var left && ReferenceEquals(left, groups))
            {
                return value;
            }

            var changed = application.Clone();
            changed.Set(LayerKeys.OCGs, left);
            return changed;
        }

        PdfObject List(PdfObject value)
        {
            if (value is not PdfArray groups)
            {
                return value;
            }

            weigh(groups.Count * (long)EntryCost);
            return groups.Any(IsOneOf) ? new PdfArray(groups.Where(group => !IsOneOf(group))) : value;
        }
    }
}
