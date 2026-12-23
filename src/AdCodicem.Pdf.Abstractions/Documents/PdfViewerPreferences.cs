using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How a document asks a viewer to present it, and its print dialog to start (<c>/ViewerPreferences</c>, ISO 32000-1, 12.2):
/// each preference null where none is given, the viewer's own default then applying. Immutable, and safe to share.
/// </summary>
/// <remarks>
/// <para>
/// Read from a document (<see cref="IPdfDocument.ViewerPreferences"/>), a preference the file writes with a value of another
/// kind, or one no value of the property's type holds, reads as null. The keys ISO 32000-2 deprecated — <c>/ViewArea</c>,
/// <c>/ViewClip</c>, <c>/PrintArea</c>, <c>/PrintClip</c> — and any key it does not define are not typed here: a merge keeps
/// them as the base wrote them.
/// </para>
/// <para>
/// Given to a merge, each preference set replaces the base's, which keeps the others.
/// </para>
/// </remarks>
public sealed record PdfViewerPreferences
{
    /// <summary>Gets the preferences of a document that gives none.</summary>
    public static PdfViewerPreferences None { get; } = new();

    /// <summary>Gets whether the viewer hides its toolbars while the document is active.</summary>
    public bool? HideToolbar { get; init; }

    /// <summary>Gets whether the viewer hides its menu bar while the document is active.</summary>
    public bool? HideMenubar { get; init; }

    /// <summary>
    /// Gets whether the viewer hides the elements of its window — scroll bars, navigation controls — leaving the pages alone
    /// (<c>/HideWindowUI</c>).
    /// </summary>
    public bool? HideWindowUI { get; init; }

    /// <summary>Gets whether the viewer resizes its window to the document's first page.</summary>
    public bool? FitWindow { get; init; }

    /// <summary>Gets whether the viewer centers its window on the screen.</summary>
    public bool? CenterWindow { get; init; }

    /// <summary>
    /// Gets whether the window's title bar shows the document's title, from its metadata, rather than its file name (PDF 1.4).
    /// PDF/UA-1 asks for it.
    /// </summary>
    public bool? DisplayDocTitle { get; init; }

    /// <summary>
    /// Gets the page mode the viewer turns to on leaving full screen, where <c>/PageMode</c> is
    /// <see cref="PdfPageMode.FullScreen"/>. ISO 32000 allows <see cref="PdfPageMode.UseNone"/>,
    /// <see cref="PdfPageMode.UseOutlines"/>, <see cref="PdfPageMode.UseThumbs"/> and <see cref="PdfPageMode.UseOC"/>; any
    /// mode is read and written as it is given.
    /// </summary>
    public PdfPageMode? NonFullScreenPageMode { get; init; }

    /// <summary>Gets the reading order of the document's text, which a viewer lays pages side by side in (PDF 1.3).</summary>
    public PdfReadingDirection? Direction { get; init; }

    /// <summary>Gets the page scaling the print dialog starts with (PDF 1.6).</summary>
    public PdfPrintScaling? PrintScaling { get; init; }

    /// <summary>Gets the paper handling the print dialog starts with (PDF 1.7).</summary>
    public PdfDuplex? Duplex { get; init; }

    /// <summary>Gets whether the print dialog picks the paper tray by the pages' size (<c>/PickTrayByPDFSize</c>, PDF 1.7).</summary>
    public bool? PickTrayByPdfSize { get; init; }

    /// <summary>
    /// Gets the pages the print dialog starts with, range after range, counted from 0 (<c>/PrintPageRange</c>, which counts
    /// from 1; PDF 1.7).
    /// </summary>
    /// <remarks>
    /// The ranges are copied when set: changing the collection afterwards changes nothing here. A merge writes them as they
    /// are given: they name the pages of the document written.
    /// </remarks>
    /// <exception cref="ArgumentException">The value holds no range.</exception>
    public IReadOnlyList<PdfPageRange>? PrintPageRange
    {
        get;
        init
        {
            if (value is null)
            {
                field = null;
                return;
            }

            PdfPageRange[] ranges = [.. value];

            if (ranges.Length == 0)
            {
                throw new ArgumentException("No range is given: leave PrintPageRange null for none.", nameof(PrintPageRange));
            }

            field = Array.AsReadOnly(ranges);
        }
    }

    /// <summary>Gets the number of copies the print dialog starts with (PDF 1.7).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int? NumCopies
    {
        get;
        init
        {
            if (value is { } copies)
            {
                ArgumentOutOfRangeException.ThrowIfLessThan(copies, 1, nameof(NumCopies));
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets the preferences a viewer must apply rather than let its user change, each named by its key, such as
    /// <c>PrintScaling</c> (<c>/Enforce</c>, PDF 2.0).
    /// </summary>
    /// <remarks>The names are copied when set: changing the collection afterwards changes nothing here.</remarks>
    /// <exception cref="ArgumentException">
    /// The value holds no name, a null one, or one holding a character past U+00FF, which no byte of a name carries
    /// (<see cref="PdfName.Get"/>).
    /// </exception>
    public IReadOnlyList<PdfName>? Enforce
    {
        get;
        init
        {
            if (value is null)
            {
                field = null;
                return;
            }

            PdfName[] names = [.. value];

            if (names.Length == 0 || Array.Exists(names, static name => name is null || !name.IsBytes))
            {
                throw new ArgumentException(
                    "Enforce names each preference a viewer must apply: give one name at least, none null and each a name's bytes, or leave it null.",
                    nameof(Enforce));
            }

            field = Array.AsReadOnly(names);
        }
    }

    /// <summary>Gives a builder that starts with nothing given.</summary>
    /// <returns>The builder.</returns>
    public static PdfViewerPreferencesBuilder CreateBuilder() => new(new PdfViewerPreferences());

    /// <summary>Gives a builder that starts from these preferences, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfViewerPreferencesBuilder ToBuilder() => new(this);

    /// <summary>Tells whether <paramref name="other"/> gives the same preferences, the page ranges and names compared in order.</summary>
    /// <param name="other">The preferences compared.</param>
    /// <returns>True where every preference is equal.</returns>
    public bool Equals(PdfViewerPreferences? other) =>
        other is not null
        && HideToolbar == other.HideToolbar
        && HideMenubar == other.HideMenubar
        && HideWindowUI == other.HideWindowUI
        && FitWindow == other.FitWindow
        && CenterWindow == other.CenterWindow
        && DisplayDocTitle == other.DisplayDocTitle
        && NonFullScreenPageMode == other.NonFullScreenPageMode
        && Direction == other.Direction
        && PrintScaling == other.PrintScaling
        && Duplex == other.Duplex
        && PickTrayByPdfSize == other.PickTrayByPdfSize
        && NumCopies == other.NumCopies
        && SameItems(PrintPageRange, other.PrintPageRange)
        && SameItems(Enforce, other.Enforce);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(HideToolbar);
        hash.Add(HideMenubar);
        hash.Add(HideWindowUI);
        hash.Add(FitWindow);
        hash.Add(CenterWindow);
        hash.Add(DisplayDocTitle);
        hash.Add(NonFullScreenPageMode);
        hash.Add(Direction);
        hash.Add(PrintScaling);
        hash.Add(Duplex);
        hash.Add(PickTrayByPdfSize);
        hash.Add(NumCopies);
        hash.Add(PrintPageRange?.Count);
        hash.Add(Enforce?.Count);
        return hash.ToHashCode();
    }

    private static bool SameItems<T>(IReadOnlyList<T>? left, IReadOnlyList<T>? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }
}
