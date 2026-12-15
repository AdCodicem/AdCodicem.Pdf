using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The catalog of a document made of parts (M06, *Catalog structures: one written policy per key*): each part's catalog
/// carried, merged or dropped key by key, each family of keys by its <see cref="CatalogMerge"/>.
/// </summary>
/// <remarks>
/// The last row of the milestone's table is this class's own: a key of a part's catalog, or of its <c>/Names</c>, that no
/// merge owns is left out of the output and reported, under <see cref="PdfOperationCode.CatalogEntryDropped"/>, so that no
/// key leaves a part without an entry naming it.
/// </remarks>
internal sealed class CatalogAssembly(CatalogOutput output, CatalogMerge[] merges)
{
    /// <summary>
    /// Builds the merges of the milestone's table for one write under <paramref name="settings"/>: one for each family of
    /// keys, in the table's order.
    /// </summary>
    public static CatalogMerge[] Table(AssemblySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var layers = new OptionalContentMerge();
        var intents = new OutputIntentsMerge();

        // The structure goes first: its walk, before any page, maps each element of the tree to its number or to nothing,
        // so that no other family's copy climbs an element's /P into the tree.
        return
        [
            new StructureMerge(settings.Structure),
            new ExtensionsMerge(),
            new PageLabelsMerge(settings.PageLabels, settings.PageLabelPrefixes),
            new AcroFormMerge(settings),
            layers,
            intents,
            new ViewerPreferencesMerge(),
            new DocumentActionsMerge(),
            new ThreadsMerge(),
            new PermsMerge(),
            new RequirementsMerge(),
            new AttachmentsMerge(),
            new MetadataMerge(intents, layers),
            new DestinationsMerge(),
            new NamesMerge(),
            new MediaAnnotationsReport(),
            new SignatureMaterialMerge(),
            new UriMerge(),
            new RemainingKeysMerge(),
        ];
    }

    /// <summary>Lets every merge read <paramref name="part"/> before any page is copied.</summary>
    public void Analyze(in CatalogSource part)
    {
        foreach (var merge in merges)
        {
            merge.Analyze(part, output);
        }
    }

    /// <summary>Lets every merge ready the copy of <paramref name="part"/>'s pages, its copier built.</summary>
    public void Prepare(in CatalogPart part)
    {
        foreach (var merge in merges)
        {
            merge.Prepare(part, output);
        }
    }

    /// <summary>
    /// Lets every merge carry what it keeps of <paramref name="part"/>, then complete it, then reports each key of its catalog
    /// that none owns.
    /// </summary>
    public void Collect(in CatalogPart part)
    {
        foreach (var merge in merges)
        {
            merge.Collect(part, output);
        }

        foreach (var merge in merges)
        {
            merge.Complete(part, output);
        }

        var source = part.Source;

        foreach (var (key, value) in source.Catalog)
        {
            // A part's /Version is honored by the version the output is written at (PdfVersionRequirements), which the save
            // reports where it raises it: the key itself is never carried, nor left out (#962).
            if (key == PdfName.Type || key == PdfName.Pages || key == PdfName.Version)
            {
                continue;
            }

            if (key == PdfName.Names && value.Resolve() is PdfDictionary names)
            {
                foreach (var (name, _) in names)
                {
                    if (!OwnsName(name))
                    {
                        Drop($"/Names {name}", source.Reported);
                    }
                }
            }
            else if (!Owns(key))
            {
                Drop(key.ToString(), source.Reported);
            }
        }
    }

    /// <summary>Lets every merge let go of what it held of <paramref name="part"/>, once its copier wrote its last object.</summary>
    public void Release(in CatalogPart part)
    {
        foreach (var merge in merges)
        {
            merge.Release(part);
        }
    }

    /// <summary>Lets every merge set its keys on the output's catalog, then sets <c>/Names</c> where a merge gave it an entry.</summary>
    /// <returns>The output's catalog, its type and its pages still to set.</returns>
    public PdfDictionary Write()
    {
        foreach (var merge in merges)
        {
            merge.Write(output);
        }

        foreach (var merge in merges)
        {
            merge.Finish(output);
        }

        if (output.Names.Count > 0)
        {
            output.Catalog.Set(PdfName.Names, output.Names);
        }

        return output.Catalog;
    }

    private bool Owns(PdfName key)
    {
        foreach (var merge in merges)
        {
            if (merge.Owns(key))
            {
                return true;
            }
        }

        return false;
    }

    private bool OwnsName(PdfName key)
    {
        foreach (var merge in merges)
        {
            if (merge.OwnsName(key))
            {
                return true;
            }
        }

        return false;
    }

    private void Drop(string key, int? part) =>
        output.Report(PdfOperationCode.CatalogEntryDropped, $"The catalog's {key} is not carried by a copy of pages: it was left out.", part);
}
