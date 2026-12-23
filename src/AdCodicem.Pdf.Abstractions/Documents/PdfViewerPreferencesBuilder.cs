using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfViewerPreferences"/> a call at a time, from its defaults
/// (<see cref="PdfViewerPreferences.CreateBuilder"/>) or from an instance (<see cref="PdfViewerPreferences.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is. A verb without a parameter gives its preference
/// a value, never null: <see cref="WithoutPreferences"/> takes every preference out.
/// </remarks>
public sealed class PdfViewerPreferencesBuilder
{
    private PdfViewerPreferences _options;

    internal PdfViewerPreferencesBuilder(PdfViewerPreferences options) => _options = options;

    /// <summary>Sets <see cref="PdfViewerPreferences.HideToolbar"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder HideToolbar()
    {
        _options = _options with { HideToolbar = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.HideToolbar"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder ShowToolbar()
    {
        _options = _options with { HideToolbar = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.HideMenubar"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder HideMenubar()
    {
        _options = _options with { HideMenubar = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.HideMenubar"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder ShowMenubar()
    {
        _options = _options with { HideMenubar = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.HideWindowUI"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder HideWindowUI()
    {
        _options = _options with { HideWindowUI = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.HideWindowUI"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder ShowWindowUI()
    {
        _options = _options with { HideWindowUI = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.FitWindow"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder FitWindow()
    {
        _options = _options with { FitWindow = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.FitWindow"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder KeepWindowSize()
    {
        _options = _options with { FitWindow = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.CenterWindow"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder CenterWindow()
    {
        _options = _options with { CenterWindow = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.CenterWindow"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder KeepWindowPlace()
    {
        _options = _options with { CenterWindow = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.DisplayDocTitle"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder ShowDocumentTitle()
    {
        _options = _options with { DisplayDocTitle = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.DisplayDocTitle"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder ShowFileName()
    {
        _options = _options with { DisplayDocTitle = false };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfViewerPreferences.NonFullScreenPageMode"/> to <see cref="PdfPageMode.UseOutlines"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder LeaveFullScreenWithOutlines()
    {
        _options = _options with { NonFullScreenPageMode = PdfPageMode.UseOutlines };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfViewerPreferences.NonFullScreenPageMode"/> to <see cref="PdfPageMode.UseThumbs"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder LeaveFullScreenWithThumbnails()
    {
        _options = _options with { NonFullScreenPageMode = PdfPageMode.UseThumbs };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.NonFullScreenPageMode"/> to <see cref="PdfPageMode.UseOC"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder LeaveFullScreenWithLayers()
    {
        _options = _options with { NonFullScreenPageMode = PdfPageMode.UseOC };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfViewerPreferences.NonFullScreenPageMode"/> to <see cref="PdfPageMode.UseNone"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder LeaveFullScreenWithoutPanel()
    {
        _options = _options with { NonFullScreenPageMode = PdfPageMode.UseNone };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfViewerPreferences.Direction"/> to <see cref="PdfReadingDirection.LeftToRight"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder ReadLeftToRight()
    {
        _options = _options with { Direction = PdfReadingDirection.LeftToRight };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfViewerPreferences.Direction"/> to <see cref="PdfReadingDirection.RightToLeft"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder ReadRightToLeft()
    {
        _options = _options with { Direction = PdfReadingDirection.RightToLeft };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.PrintScaling"/> to <see cref="PdfPrintScaling.None"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder PrintUnscaled()
    {
        _options = _options with { PrintScaling = PdfPrintScaling.None };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.PrintScaling"/> to <see cref="PdfPrintScaling.AppDefault"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder PrintScaled()
    {
        _options = _options with { PrintScaling = PdfPrintScaling.AppDefault };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.Duplex"/> to <see cref="PdfDuplex.Simplex"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder PrintSimplex()
    {
        _options = _options with { Duplex = PdfDuplex.Simplex };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.Duplex"/> to <see cref="PdfDuplex.DuplexFlipLongEdge"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder PrintDuplexLongEdge()
    {
        _options = _options with { Duplex = PdfDuplex.DuplexFlipLongEdge };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.Duplex"/> to <see cref="PdfDuplex.DuplexFlipShortEdge"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder PrintDuplexShortEdge()
    {
        _options = _options with { Duplex = PdfDuplex.DuplexFlipShortEdge };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.PickTrayByPdfSize"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder PickTrayByPdfSize()
    {
        _options = _options with { PickTrayByPdfSize = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.PickTrayByPdfSize"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder KeepTray()
    {
        _options = _options with { PickTrayByPdfSize = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.PrintPageRange"/>.</summary>
    /// <param name="pages">The pages, range after range, counted from 0.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfViewerPreferences.PrintPageRange"/> refuses the value.</exception>
    public PdfViewerPreferencesBuilder PrintPages(params IReadOnlyList<PdfPageRange> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        _options = _options with { PrintPageRange = pages };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.NumCopies"/>.</summary>
    /// <param name="copies">The number of copies, 1 or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfViewerPreferences.NumCopies"/> refuses the value.
    /// </exception>
    public PdfViewerPreferencesBuilder PrintCopies(int copies)
    {
        _options = _options with { NumCopies = copies };
        return this;
    }

    /// <summary>Sets <see cref="PdfViewerPreferences.Enforce"/>.</summary>
    /// <param name="preferences">The preferences' keys.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="preferences"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfViewerPreferences.Enforce"/> refuses the value.</exception>
    public PdfViewerPreferencesBuilder Enforce(params IReadOnlyList<PdfName> preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _options = _options with { Enforce = preferences };
        return this;
    }

    /// <summary>Goes back to <see cref="PdfViewerPreferences.None"/>, each preference given so far taken out.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfViewerPreferencesBuilder WithoutPreferences()
    {
        _options = PdfViewerPreferences.None;
        return this;
    }

    /// <summary>Gives the preferences as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfViewerPreferences Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfViewerPreferences Apply(PdfViewerPreferences options, Action<PdfViewerPreferencesBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfViewerPreferencesBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
