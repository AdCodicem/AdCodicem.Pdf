using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges how the parts ask a viewer to show them (<c>/ViewerPreferences</c>, <c>/PageMode</c>, <c>/PageLayout</c>; M06,
/// *Catalog structures*): the base's, each typed value the caller gives replacing its key (<see cref="AssemblySettings"/>),
/// every other key of the preferences kept; the other parts', which describe documents the output no longer is, left out.
/// </summary>
/// <remarks>
/// The base's preferences are carried key by key into a dictionary of the catalog's own, so that the caller's values can be
/// set over them, and what they replace is never carried. Preferences the base writes as something other than a dictionary
/// are carried as they are, unless the caller gives preferences. The base's <c>/PrintPageRange</c>, unless the caller gives
/// one, names the pages of the document written that its pages are written as, wherever the parts of its document put them:
/// carried as it is where the pages written of its pages are, as a set, the very pages it names, written anew as runs of pages
/// that follow each other otherwise, and left out, reported (<see cref="PdfOperationCode.CatalogEntryDropped"/>), where none
/// of the pages it names is written.
/// </remarks>
internal sealed class ViewerPreferencesMerge : CatalogMerge
{
    private PdfDictionary? _given;
    private PdfDictionary? _preferences;
    private PdfObject? _other;
    private PdfObject? _mode;
    private PdfObject? _layout;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) =>
        key == ViewerPreferencesEntries.Key || key == ViewerPreferencesEntries.PageModeKey || key == ViewerPreferencesEntries.PageLayoutKey;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (!part.Source.IsBase)
        {
            return;
        }

        var settings = output.Settings;
        var given = Given(settings);

        if (part.Source.Catalog.GetRaw(ViewerPreferencesEntries.Key) is { } value)
        {
            if (value.Resolve() is PdfDictionary preferences)
            {
                _preferences = new PdfDictionary(preferences.Count);

                foreach (var (key, entry) in preferences)
                {
                    // Which edge the paper turns on was chosen for the pages, not for the sheets that hold them.
                    if (given?.ContainsKey(key) == true || (settings.Sheets is not null && key == ViewerPreferencesEntries.DuplexKey))
                    {
                        continue;
                    }

                    if (key == ViewerPreferencesEntries.PrintPageRangeKey && Printed(part.Source, entry, output) is { } printed)
                    {
                        if (printed.Count > 0)
                        {
                            _preferences.Set(key, printed);
                        }
                        else
                        {
                            output.Report(
                                PdfOperationCode.CatalogEntryDropped,
                                "/ViewerPreferences /PrintPageRange names none of the pages of the base written: it was left out.",
                                part.Source.Reported);
                        }
                    }
                    else if (part.Copier.Carry(entry, part.Buffer) is not PdfNull and var carried)
                    {
                        _preferences.Set(key, carried);
                    }
                }
            }
            else if (given is null)
            {
                _other = Carried(part, value);
            }
        }

        if (settings.PageMode is null)
        {
            _mode = Carried(part, part.Source.Catalog.GetRaw(ViewerPreferencesEntries.PageModeKey));
        }

        if (settings.PageLayout is null)
        {
            _layout = Carried(part, part.Source.Catalog.GetRaw(ViewerPreferencesEntries.PageLayoutKey));
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        var settings = output.Settings;

        if (Given(settings) is { } given)
        {
            _preferences ??= new PdfDictionary(given.Count);

            foreach (var (key, value) in given)
            {
                _preferences.Set(key, value);
            }
        }

        if (_preferences is { Count: > 0 })
        {
            output.Catalog.Set(ViewerPreferencesEntries.Key, _preferences);
        }
        else if (_other is not null)
        {
            output.Catalog.Set(ViewerPreferencesEntries.Key, _other);
        }

        Write(output, ViewerPreferencesEntries.PageModeKey, settings.PageMode?.Value, _mode);
        Write(output, ViewerPreferencesEntries.PageLayoutKey, settings.PageLayout?.Value, _layout);
    }

    /// <summary>
    /// Gives the base's <c>/PrintPageRange</c> in the pages of the document written: each place a part of its document writes
    /// a page it names, as runs of pages that follow each other; null where it is carried as it is — none of its pairs names
    /// a page, or the pages written of the pages it names are, as a set, those very pages —, empty where none of the pages it
    /// names is written.
    /// </summary>
    private static PdfArray? Printed(in CatalogSource source, PdfObject value, CatalogOutput output)
    {
        if (ViewerPreferencesEntries.Ranges(value.Resolve() as PdfArray) is not { } ranges)
        {
            return null;
        }

        // The pages named, sorted and joined, so that a page is looked up in as many steps as the pairs' logarithm.
        var named = Joined(ranges);
        var written = new List<int>();

        foreach (var (origin, pages, firstPage) in output.Layout)
        {
            if (origin != source.Origin)
            {
                continue;
            }

            for (var i = 0; i < pages.Length; i++)
            {
                if (Holds(named, pages[i]))
                {
                    written.Add(output.Tree.Position(firstPage + i));
                }
            }
        }

        written.Sort();
        var runs = new List<(int First, int Last)>();

        foreach (var page in written)
        {
            // Two pages an imposition lays on one sheet have the same place.
            if (runs.Count > 0 && runs[^1].Last + 1 >= page)
            {
                runs[^1] = (runs[^1].First, page);
            }
            else
            {
                runs.Add((page, page));
            }
        }

        if (runs.SequenceEqual(named))
        {
            return null;
        }

        var numbers = new PdfArray(runs.Count * 2);

        foreach (var (first, last) in runs)
        {
            numbers.Add(PdfInteger.Create((long)first + 1));
            numbers.Add(PdfInteger.Create((long)last + 1));
        }

        return numbers;
    }

    /// <summary>Sorts <paramref name="ranges"/> by their first page and joins those that overlap or follow each other.</summary>
    private static List<(int First, int Last)> Joined(PdfPageRange[] ranges)
    {
        var sorted = new (int First, int Last)[ranges.Length];

        for (var i = 0; i < ranges.Length; i++)
        {
            sorted[i] = ((int)ranges[i].First, (int)ranges[i].Last);
        }

        Array.Sort(sorted);
        var joined = new List<(int First, int Last)>(sorted.Length);

        foreach (var (first, last) in sorted)
        {
            // A last page is int.MaxValue - 1 at most (PdfPageIndex): the page after it is still an int.
            if (joined.Count > 0 && first <= joined[^1].Last + 1)
            {
                joined[^1] = (joined[^1].First, Math.Max(joined[^1].Last, last));
            }
            else
            {
                joined.Add((first, last));
            }
        }

        return joined;
    }

    /// <summary>Whether one of <paramref name="named"/>, sorted and joined, holds <paramref name="page"/>.</summary>
    private static bool Holds(List<(int First, int Last)> named, int page)
    {
        var low = 0;
        var high = named.Count - 1;

        while (low <= high)
        {
            var middle = low + ((high - low) / 2);

            if (named[middle].Last < page)
            {
                low = middle + 1;
            }
            else if (named[middle].First > page)
            {
                high = middle - 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    private static PdfObject? Carried(in CatalogPart part, PdfObject? value) =>
        value is not null && part.Copier.Carry(value, part.Buffer) is not PdfNull and var carried ? carried : null;

    private static void Write(CatalogOutput output, PdfName key, string? given, PdfObject? kept)
    {
        if (given is not null)
        {
            output.Catalog.Set(key, PdfName.Get(given));
        }
        else if (kept is not null)
        {
            output.Catalog.Set(key, kept);
        }
    }

    /// <summary>The entries the caller's preferences set, built once; null where the caller sets none.</summary>
    private PdfDictionary? Given(AssemblySettings settings)
    {
        if (_given is null && settings.ViewerPreferences is { } preferences)
        {
            _given = new PdfDictionary();
            ViewerPreferencesEntries.Apply(_given, preferences);
        }

        return _given is { Count: > 0 } ? _given : null;
    }
}
