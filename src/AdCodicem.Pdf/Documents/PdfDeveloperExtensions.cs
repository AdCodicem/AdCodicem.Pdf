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
/// Everything is read from a file, hence hostile: the model holds an entry for each dictionary the parser already read,
/// resolving each reference once, and recurses nowhere. A value references name several times is read again for no
/// more than <see cref="MaxReadAgain"/> dictionaries in all.
/// </para>
/// </remarks>
internal sealed class PdfDeveloperExtensions
{
    private static readonly PdfName BaseVersionKey = PdfName.Get("BaseVersion");
    private static readonly PdfName ExtensionLevelKey = PdfName.Get("ExtensionLevel");

    /// <summary>
    /// How many dictionaries, or items of arrays, are read again in all, under another prefix or at another item of an array;
    /// past it, a value a reference already gave is left out. Shared by thousands of prefixes, or named by an array millions of
    /// times, one makes a file of a few kilobytes hold millions of extensions, and a merge copies each whole, however much it
    /// holds. So few, where a tool that shares equal objects may have two or three prefixes name one. An internal constant, not
    /// a guard (ADR 34): the values of <c>/Extensions</c> are direct objects (ISO 32000-1, 7.12.1), which nothing shares, so no
    /// valid file reaches it.
    /// </summary>
    internal const int MaxReadAgain = 10;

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
        var ends = new ChainEnds();
        var met = new HashSet<PdfObjectId>();
        var again = 0L;

        foreach (var (prefix, value) in extensions)
        {
            if (prefix == PdfName.Type)
            {
                continue;
            }

            var held = value.Resolved();

            if (IsReadEnough(value, held is PdfArray { Count: > 1 } shared ? shared.Count : 1))
            {
                continue;
            }

            switch (held)
            {
                case PdfDictionary dictionary:
                    Add(read, prefix, dictionary, inArray: false);
                    break;
                case PdfArray array:
                    for (var i = 0; i < array.Count; i++)
                    {
                        if (!IsReadEnough(array[i], 1) && array.Resolved(i) is PdfDictionary item)
                        {
                            Add(read, prefix, item, inArray: true);
                        }
                    }

                    break;
            }
        }

        return read.Count == 0 ? Empty : new PdfDeveloperExtensions(read);

        // Whether a value a reference already gave is one too many, once the items it holds count among those read again.
        bool IsReadEnough(PdfObject value, int items) =>
            value is PdfReference named && !met.Add(ends.Of(named)) && (again += items) > MaxReadAgain;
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
