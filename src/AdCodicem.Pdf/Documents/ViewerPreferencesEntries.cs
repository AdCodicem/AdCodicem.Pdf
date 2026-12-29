using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads a catalog's <c>/ViewerPreferences</c> into <see cref="PdfViewerPreferences"/>, and writes those a caller sets over
/// a dictionary (ISO 32000-1, 12.2; ISO 32000-2 for <c>/Enforce</c>).
/// </summary>
/// <remarks>
/// Reading takes each key on its own: a value of another kind, or one no value of the property's type holds, reads as null,
/// and the rest are read all the same. <c>/PrintPageRange</c> is read pair by pair, a pair that names no page — a first page
/// before 1, a last before the first, a number past what a page index holds, a value that is no integer — left out, and an
/// odd last number with it; <c>/Enforce</c> keeps its names. Both arrays are what the parser read, under its bounds.
/// </remarks>
internal static class ViewerPreferencesEntries
{
    /// <summary>The catalog's key of the preferences.</summary>
    public static readonly PdfName Key = PdfName.Get("ViewerPreferences");

    /// <summary>The catalog's key of the page mode.</summary>
    public static readonly PdfName PageModeKey = PdfName.Get("PageMode");

    /// <summary>The catalog's key of the page layout.</summary>
    public static readonly PdfName PageLayoutKey = PdfName.Get("PageLayout");

    /// <summary>The preferences' key of the pages the print dialog starts with.</summary>
    public static readonly PdfName PrintPageRangeKey = PdfName.Get("PrintPageRange");

    private static readonly PdfName HideToolbar = PdfName.Get("HideToolbar");
    private static readonly PdfName HideMenubar = PdfName.Get("HideMenubar");
    private static readonly PdfName HideWindowUI = PdfName.Get("HideWindowUI");
    private static readonly PdfName FitWindow = PdfName.Get("FitWindow");
    private static readonly PdfName CenterWindow = PdfName.Get("CenterWindow");
    private static readonly PdfName DisplayDocTitle = PdfName.Get("DisplayDocTitle");
    private static readonly PdfName NonFullScreenPageMode = PdfName.Get("NonFullScreenPageMode");
    private static readonly PdfName Direction = PdfName.Get("Direction");
    private static readonly PdfName PrintScaling = PdfName.Get("PrintScaling");
    /// <summary><c>/Duplex</c>, how the paper is turned to print on both sides.</summary>
    public static readonly PdfName DuplexKey = PdfName.Get("Duplex");
    private static readonly PdfName PickTrayByPdfSize = PdfName.Get("PickTrayByPDFSize");

    private static readonly PdfName NumCopies = PdfName.Get("NumCopies");
    private static readonly PdfName Enforce = PdfName.Get("Enforce");

    /// <summary>Reads <paramref name="preferences"/>, a catalog's <c>/ViewerPreferences</c>.</summary>
    /// <param name="preferences">The dictionary, or null where the catalog gives none.</param>
    /// <returns>The preferences; <see cref="PdfViewerPreferences.None"/> where it gives none.</returns>
    public static PdfViewerPreferences Read(PdfDictionary? preferences)
    {
        if (preferences is null)
        {
            return PdfViewerPreferences.None;
        }

        return new PdfViewerPreferences
        {
            HideToolbar = preferences.Get(HideToolbar).AsBoolean(),
            HideMenubar = preferences.Get(HideMenubar).AsBoolean(),
            HideWindowUI = preferences.Get(HideWindowUI).AsBoolean(),
            FitWindow = preferences.Get(FitWindow).AsBoolean(),
            CenterWindow = preferences.Get(CenterWindow).AsBoolean(),
            DisplayDocTitle = preferences.Get(DisplayDocTitle).AsBoolean(),
            NonFullScreenPageMode = preferences.GetName(NonFullScreenPageMode) is { } mode && PdfPageMode.TryCreate(mode.Value, out var pageMode) ? pageMode : null,
            Direction = preferences.GetName(Direction) is { } direction && PdfReadingDirection.TryCreate(direction.Value, out var reading) ? reading : null,
            PrintScaling = preferences.GetName(PrintScaling) is { } scaling && PdfPrintScaling.TryCreate(scaling.Value, out var printScaling) ? printScaling : null,
            Duplex = preferences.GetName(DuplexKey) is { } duplex && PdfDuplex.TryCreate(duplex.Value, out var paper) ? paper : null,
            PickTrayByPdfSize = preferences.Get(PickTrayByPdfSize).AsBoolean(),
            PrintPageRange = Ranges(preferences.GetArray(PrintPageRangeKey)),
            NumCopies = preferences.GetInteger(NumCopies) is >= 1 and <= int.MaxValue and var copies ? (int)copies : null,
            Enforce = Names(preferences.GetArray(Enforce)),
        };
    }

    /// <summary>Sets on <paramref name="into"/> each preference <paramref name="preferences"/> gives, the others left as they are.</summary>
    /// <param name="into">The dictionary written, a merge's copy of the base's preferences or a new one.</param>
    /// <param name="preferences">The preferences a caller set.</param>
    public static void Apply(PdfDictionary into, PdfViewerPreferences preferences)
    {
        Set(into, HideToolbar, preferences.HideToolbar);
        Set(into, HideMenubar, preferences.HideMenubar);
        Set(into, HideWindowUI, preferences.HideWindowUI);
        Set(into, FitWindow, preferences.FitWindow);
        Set(into, CenterWindow, preferences.CenterWindow);
        Set(into, DisplayDocTitle, preferences.DisplayDocTitle);
        Set(into, NonFullScreenPageMode, preferences.NonFullScreenPageMode?.Value);
        Set(into, Direction, preferences.Direction?.Value);
        Set(into, PrintScaling, preferences.PrintScaling?.Value);
        Set(into, DuplexKey, preferences.Duplex?.Value);
        Set(into, PickTrayByPdfSize, preferences.PickTrayByPdfSize);

        if (preferences.PrintPageRange is { } ranges)
        {
            var pages = new PdfArray(ranges.Count * 2);

            foreach (var range in ranges)
            {
                pages.Add(PdfInteger.Create((long)range.First + 1));
                pages.Add(PdfInteger.Create((long)range.Last + 1));
            }

            into.Set(PrintPageRangeKey, pages);
        }

        if (preferences.NumCopies is { } copies)
        {
            into.Set(NumCopies, PdfInteger.Create(copies));
        }

        if (preferences.Enforce is { } enforced)
        {
            var names = new PdfArray(enforced.Count);

            foreach (var name in enforced)
            {
                names.Add(name);
            }

            into.Set(Enforce, names);
        }
    }

    private static void Set(PdfDictionary into, PdfName key, bool? value)
    {
        if (value is { } flag)
        {
            into.Set(key, PdfBoolean.Get(flag));
        }
    }

    private static void Set(PdfDictionary into, PdfName key, string? name)
    {
        if (name is not null)
        {
            into.Set(key, PdfName.Get(name));
        }
    }

    /// <summary>Reads the pairs of <c>/PrintPageRange</c> that name pages; null where none does.</summary>
    /// <param name="numbers">The array, as the parser read it; null where the value is no array.</param>
    public static PdfPageRange[]? Ranges(PdfArray? numbers)
    {
        if (numbers is null)
        {
            return null;
        }

        var ranges = new List<PdfPageRange>(numbers.Count / 2);

        for (var i = 0; i + 1 < numbers.Count; i += 2)
        {
            // Counted from 1 in the file, from 0 in a page index, whose last value int.MaxValue - 1 a range may end on.
            if (numbers.Resolved(i).AsInteger() is >= 1 and <= int.MaxValue and var first
                && numbers.Resolved(i + 1).AsInteger() is { } last && last >= first && last <= int.MaxValue)
            {
                ranges.Add(new PdfPageRange((PdfPageIndex)(int)(first - 1), (PdfPageIndex)(int)(last - 1)));
            }
        }

        return ranges.Count > 0 ? [.. ranges] : null;
    }

    /// <summary>Reads the names of <c>/Enforce</c>, what is no name left out; null where none is.</summary>
    private static PdfName[]? Names(PdfArray? values)
    {
        if (values is null)
        {
            return null;
        }

        var names = new List<PdfName>(values.Count);

        for (var i = 0; i < values.Count; i++)
        {
            if (values.Resolved(i) is PdfName name)
            {
                names.Add(name);
            }
        }

        return names.Count > 0 ? [.. names] : null;
    }
}
