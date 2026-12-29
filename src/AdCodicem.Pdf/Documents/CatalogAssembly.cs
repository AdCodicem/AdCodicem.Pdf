using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The catalog of a document made of parts (M06, *Catalog structures: one written policy per key*): each part's catalog
/// carried, merged or dropped key by key, each family of keys by its <see cref="CatalogMerge"/>.
/// </summary>
/// <remarks>
/// <para>
/// The last row of the milestone's table is this class's own: a key of a part's catalog, or of its <c>/Names</c>, that no
/// merge owns is left out of the output and reported, under <see cref="PdfOperationCode.CatalogEntryDropped"/>, so that no
/// key leaves a part without an entry naming it.
/// </para>
/// <para>
/// The merges read each part outside its copier, which refuses the save at the first read the walks' guard cuts: after
/// each part's analysis, preparation and collection, a read cut since the part's walk began, by a merge or before it,
/// refuses the save as the copier's would (<see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>), rather than leave a
/// merge to write what it read as null. A merge reads no part once the part is released.
/// </para>
/// </remarks>
internal sealed class CatalogAssembly(CatalogOutput output, CatalogMerge[] merges)
{
    /// <summary>
    /// Builds the merges of the milestone's table for one write under <paramref name="settings"/>: one for each family of
    /// keys, in the table's order.
    /// </summary>
    /// <param name="settings">The assembly's settings.</param>
    public static CatalogMerge[] Table(AssemblySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var layers = new OptionalContentMerge();
        var intents = new OutputIntentsMerge();
        var attachments = new AttachmentsMerge(settings.DocumentAttachments);
        var destinations = new DestinationsMerge();

        // The structure goes first: its walk, before any page, maps each element of the tree to its number or to nothing,
        // so that no other family's copy climbs an element's /P into the tree.
        CatalogMerge[] table =
        [
            new StructureMerge(settings.Structure, imposed: settings.Sheets is not null),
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
            attachments,
            new MetadataMerge(intents, layers, attachments, destinations, settings.Structure),
            destinations,
            new NamesMerge(),
            new MediaAnnotationsReport(),
            new SignatureMaterialMerge(),
            new UriMerge(),
            new RemainingKeysMerge(),
        ];

        // A sheet is no page of the document: its labels, its article threads and its form, whose widgets no sheet holds, are left out.
        return settings.Sheets is null ? table : Array.FindAll(table, static merge => merge is not (PageLabelsMerge or ThreadsMerge or AcroFormMerge));
    }

    /// <summary>Lets every merge read <paramref name="part"/> before any page is copied.</summary>
    /// <exception cref="PdfLimitExceededException">
    /// The walks' guard cut a read of the part since its walk began, or a split's parts read more of the catalog than its bound.
    /// </exception>
    public void Analyze(in CatalogSource part)
    {
        foreach (var merge in merges)
        {
            if (!Repeats(merge, part))
            {
                merge.Analyze(part, output);
            }
        }

        ThrowIfCut(part.Document);
        output.Settings.Reads?.ThrowIfPast(part.Document.Reader.Guard);
    }

    /// <summary>Whether <paramref name="merge"/> carried what the file of <paramref name="part"/> holds with an earlier part, in an unpacking.</summary>
    private bool Repeats(CatalogMerge merge, in CatalogSource part) => output.Settings.Unpacking is not null && merge.Repeats(part);

    /// <summary>Lets every merge ready the copy of <paramref name="part"/>'s pages, its copier built.</summary>
    /// <exception cref="PdfLimitExceededException">
    /// The walks' guard cut a read of the part since its walk began, or a split's parts read more of the catalog than its bound.
    /// </exception>
    public void Prepare(in CatalogPart part)
    {
        foreach (var merge in merges)
        {
            merge.Prepare(part, output);
        }

        ThrowIfCut(part.Source.Document);
        output.Settings.Reads?.ThrowIfPast(part.Source.Document.Reader.Guard);
    }

    /// <summary>
    /// Lets every merge carry what it keeps of <paramref name="part"/>, then complete it, then reports each key of its catalog
    /// that none owns.
    /// </summary>
    /// <returns>
    /// A step after each merge's collection and each object of some size a completion writes, where the caller settles the
    /// copier's streams and, writing asynchronously, flushes the writer: the merges' sync code yields there.
    /// </returns>
    /// <exception cref="PdfLimitExceededException">
    /// The walks' guard cut a read of the part since its walk began, or a split's parts read more of the catalog than its
    /// bound: checked once every key is reported.
    /// </exception>
    public IEnumerable<bool> Collect(CatalogPart part)
    {
        foreach (var merge in merges)
        {
            if (Repeats(merge, part.Source))
            {
                continue;
            }

            foreach (var step in merge.Collecting(part, output))
            {
                yield return step;
            }

            yield return true;
        }

        foreach (var merge in merges)
        {
            foreach (var step in merge.Complete(part, output))
            {
                yield return step;
            }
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
                foreach (var (name, tree) in names)
                {
                    if (OwnsName(name))
                    {
                        continue;
                    }

                    // The document pages are inserted into keeps what it holds, its objects where they are.
                    if (source.InPlace)
                    {
                        output.Names.Set(name, tree);
                    }
                    else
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

        ThrowIfCut(source.Document);
        output.Settings.Reads?.ThrowIfPast(source.Document.Reader.Guard);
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
    /// <returns>
    /// A step after each merge's writing, where the caller writing asynchronously flushes the writer; once done,
    /// <see cref="CatalogOutput.Catalog"/> is the output's catalog, its type and its pages still to set.
    /// </returns>
    public IEnumerable<bool> Write()
    {
        foreach (var merge in merges)
        {
            foreach (var step in merge.Writing(output))
            {
                yield return step;
            }

            yield return true;
        }

        foreach (var merge in merges)
        {
            merge.Finish(output);
        }

        if (output.Names.Count > 0)
        {
            output.Catalog.Set(PdfName.Names, output.Names);
        }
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

    /// <summary>Refuses the save once the walks' guard cut a read of <paramref name="document"/> since its walk began.</summary>
    private static void ThrowIfCut(PdfDocument document) =>
        DocumentRewriter.ThrowIfCut(document.Reader, document.Reader.WalkCutsAtBegin);

    private void Drop(string key, int? part) =>
        output.Report(PdfOperationCode.CatalogEntryDropped, $"The catalog's {key} is not carried by a copy of pages: it was left out.", part);
}
