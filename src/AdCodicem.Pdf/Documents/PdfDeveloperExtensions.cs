using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The developer extensions a catalog's <c>/Extensions</c> names (ISO 32000-2, 7.12): the model the version a save writes is
/// worked out from, and that the union of two documents' extensions is computed in, for a merge (M06).
/// </summary>
/// <remarks>
/// <para>
/// Each entry of <c>/Extensions</c> but <c>/Type</c> names a prefix, and holds a developer extensions dictionary or, since
/// PDF 2.0, an array of them. A dictionary is an extension when its <c>/BaseVersion</c> is a name written as a version is —
/// one digit, a period and one digit — and its <c>/ExtensionLevel</c> an integer; any other is no extension the model
/// holds, and a full rewrite writes it as read all the same, since the rewrite copies the catalog's <c>/Extensions</c>
/// untouched.
/// </para>
/// <para>
/// Everything is read from a file, hence hostile: the model holds one entry for each dictionary the parser already read,
/// resolving each reference once, and recurses nowhere.
/// </para>
/// </remarks>
internal sealed class PdfDeveloperExtensions
{
    private static readonly PdfName BaseVersionKey = PdfName.Get("BaseVersion");
    private static readonly PdfName ExtensionLevelKey = PdfName.Get("ExtensionLevel");

    private PdfDeveloperExtensions(List<PdfDeveloperExtension> extensions) => Extensions = extensions;

    /// <summary>Gets the model of no extension.</summary>
    public static PdfDeveloperExtensions Empty { get; } = new([]);

    /// <summary>
    /// Gets the extensions, in the order <c>/Extensions</c> names their prefixes and, within an array, in the array's order;
    /// ordered by prefix and level once <see cref="Combine"/> made them.
    /// </summary>
    public IReadOnlyList<PdfDeveloperExtension> Extensions { get; }

    /// <summary>Gives the model of <paramref name="extensions"/>, in their order.</summary>
    public static PdfDeveloperExtensions Of(List<PdfDeveloperExtension> extensions) =>
        extensions.Count == 0 ? Empty : new PdfDeveloperExtensions(extensions);

    /// <summary>Reads the developer extensions <paramref name="extensions"/> names: a catalog's <c>/Extensions</c>, or null.</summary>
    public static PdfDeveloperExtensions Read(PdfDictionary? extensions)
    {
        if (extensions is null || extensions.Count == 0)
        {
            return Empty;
        }

        var read = new List<PdfDeveloperExtension>(extensions.Count);

        foreach (var (prefix, value) in extensions)
        {
            if (prefix == PdfName.Type)
            {
                continue;
            }

            switch (value.Resolved())
            {
                case PdfDictionary dictionary:
                    Add(read, prefix, dictionary, inArray: false);
                    break;
                case PdfArray array:
                    for (var i = 0; i < array.Count; i++)
                    {
                        if (array.Resolved(i) is PdfDictionary item)
                        {
                            Add(read, prefix, item, inArray: true);
                        }
                    }

                    break;
            }
        }

        return read.Count == 0 ? Empty : new PdfDeveloperExtensions(read);
    }

    /// <summary>
    /// The union of two documents' extensions, as a merge writes it: for each prefix, the extension of the highest level —
    /// the first's at equal levels —, or, where either names the prefix in the array form, each level once, the first met
    /// kept, in the order of the levels; the prefixes in the ordinal order of their bytes.
    /// </summary>
    public static PdfDeveloperExtensions Combine(PdfDeveloperExtensions first, PdfDeveloperExtensions second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        // A stable sort, by prefix then level: of two extensions of one prefix and one level, the first's comes first.
        var ordered = first.Extensions.Concat(second.Extensions)
            .OrderBy(static extension => extension.Prefix.Value, StringComparer.Ordinal)
            .ThenBy(static extension => extension.Level)
            .ToList();

        var union = new List<PdfDeveloperExtension>(ordered.Count);

        for (var start = 0; start < ordered.Count;)
        {
            var prefix = ordered[start].Prefix;
            var end = start;
            var inArray = false;

            while (end < ordered.Count && ordered[end].Prefix == prefix)
            {
                inArray |= ordered[end].InArray;
                end++;
            }

            if (inArray)
            {
                for (var i = start; i < end; i++)
                {
                    if (i == start || ordered[i].Level != ordered[i - 1].Level)
                    {
                        union.Add(ordered[i] with { InArray = true });
                    }
                }
            }
            else
            {
                // The highest level, the first's where both name it: the first of the run at the last run's level.
                var highest = end - 1;

                while (highest > start && ordered[highest - 1].Level == ordered[end - 1].Level)
                {
                    highest--;
                }

                union.Add(ordered[highest]);
            }

            start = end;
        }

        return new PdfDeveloperExtensions(union);
    }

    /// <summary>
    /// Builds the <c>/Extensions</c> dictionary that names these extensions: under each prefix, the dictionary of its
    /// extension, or an array of the dictionaries where the prefix was read in the array form.
    /// </summary>
    public PdfDictionary ToCatalogEntry()
    {
        var dictionary = new PdfDictionary();

        for (var start = 0; start < Extensions.Count;)
        {
            var prefix = Extensions[start].Prefix;
            var end = start;
            var inArray = false;

            while (end < Extensions.Count && Extensions[end].Prefix == prefix)
            {
                inArray |= Extensions[end].InArray;
                end++;
            }

            if (inArray || end - start > 1)
            {
                var array = new PdfArray(end - start);

                for (var i = start; i < end; i++)
                {
                    array.Add(Extensions[i].Dictionary);
                }

                dictionary.Set(prefix, array);
            }
            else
            {
                dictionary.Set(prefix, Extensions[start].Dictionary);
            }

            start = end;
        }

        return dictionary;
    }

    private static void Add(List<PdfDeveloperExtension> read, PdfName prefix, PdfDictionary dictionary, bool inArray)
    {
        if (dictionary.GetName(BaseVersionKey)?.Value is [>= '0' and <= '9', '.', >= '0' and <= '9'] baseVersion
            && dictionary.GetInteger(ExtensionLevelKey) is { } level)
        {
            read.Add(new PdfDeveloperExtension(prefix, baseVersion, level, inArray, dictionary));
        }
    }
}
