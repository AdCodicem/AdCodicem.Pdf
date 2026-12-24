namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfSplitOptions"/> a call at a time, from its defaults (<see cref="PdfSplitOptions.CreateBuilder"/>)
/// or from an instance (<see cref="PdfSplitOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfSplitOptionsBuilder
{
    private PdfSplitOptions _options;

    internal PdfSplitOptionsBuilder(PdfSplitOptions options) => _options = options;

    /// <summary>
    /// Sets <see cref="PdfSplitOptions.Strategy"/> to a <see cref="PdfRangeSplitStrategy"/>: a part of each selection, in order.
    /// </summary>
    /// <param name="selections">The pages of each part, as <see cref="PdfPageSelection.Parse"/> reads them, one part at least.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="selections"/> is empty.</exception>
    /// <exception cref="ArgumentNullException">A selection is null.</exception>
    /// <exception cref="PdfPageSelectionException">A text is no selection: the exception says why, and where.</exception>
    public PdfSplitOptionsBuilder SplitByRanges(params ReadOnlySpan<string> selections)
    {
        var parsed = new PdfPageSelection[selections.Length];

        for (var i = 0; i < parsed.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(selections[i], nameof(selections));
            parsed[i] = PdfPageSelection.Parse(selections[i]);
        }

        return SplitByRanges(parsed.AsSpan());
    }

    /// <summary>
    /// Sets <see cref="PdfSplitOptions.Strategy"/> to a <see cref="PdfRangeSplitStrategy"/>: a part of each selection, in order.
    /// </summary>
    /// <param name="selections">The pages of each part, one part at least.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="selections"/> is empty.</exception>
    /// <exception cref="ArgumentNullException">A selection is null.</exception>
    public PdfSplitOptionsBuilder SplitByRanges(params ReadOnlySpan<PdfPageSelection> selections)
    {
        _options = _options with { Strategy = PdfSplitStrategy.ByRanges(selections) };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfSplitOptions.Strategy"/> to a <see cref="PdfPageCountSplitStrategy"/>: a part every so many pages.
    /// </summary>
    /// <param name="pagesPerPart">How many pages each part has; the last may be shorter.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pagesPerPart"/> is less than 1.</exception>
    public PdfSplitOptionsBuilder SplitByPageCount(int pagesPerPart)
    {
        _options = _options with { Strategy = PdfSplitStrategy.ByPageCount(pagesPerPart) };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfSplitOptions.Strategy"/> to a <see cref="PdfLabelSplitStrategy"/>: a part where the page labels change.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder SplitByLabels()
    {
        _options = _options with { Strategy = PdfSplitStrategy.ByLabels() };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfSplitOptions.Strategy"/> to a <see cref="PdfSizeSplitStrategy"/>: parts of so many bytes at most.
    /// </summary>
    /// <param name="maxPartLength">How many bytes each part's file has at most, unless it is of one page.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPartLength"/> is less than 1.</exception>
    public PdfSplitOptionsBuilder SplitBySize(long maxPartLength)
    {
        _options = _options with { Strategy = PdfSplitStrategy.BySize(maxPartLength) };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfSplitOptions.Strategy"/> to a <see cref="PdfOutlineSplitStrategy"/>: a part at each page a bookmark
    /// of <paramref name="level"/> leads to.
    /// </summary>
    /// <param name="level">The level of the bookmarks, counted from 1, the top one, the default.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is less than 1.</exception>
    public PdfSplitOptionsBuilder SplitByOutline(int level = 1)
    {
        _options = _options with { Strategy = PdfSplitStrategy.ByOutline(level) };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.FrontMatter"/> to <see cref="PdfSplitFrontMatter.OwnPart"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder KeepFrontMatterApart()
    {
        _options = _options with { FrontMatter = PdfSplitFrontMatter.OwnPart };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.FrontMatter"/> to <see cref="PdfSplitFrontMatter.FirstPart"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder JoinFrontMatter()
    {
        _options = _options with { FrontMatter = PdfSplitFrontMatter.FirstPart };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.CrossPartLinks"/> to <see cref="PdfCrossPartLinks.Remote"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder LinkAcrossParts()
    {
        _options = _options with { CrossPartLinks = PdfCrossPartLinks.Remote };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.CrossPartLinks"/> to <see cref="PdfCrossPartLinks.Drop"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder DropCrossPartLinks()
    {
        _options = _options with { CrossPartLinks = PdfCrossPartLinks.Drop };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfSplitOptions.Strategy"/> to a <see cref="PdfSeparatorSplitStrategy"/>: a part after each blank page.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder SplitBySeparator()
    {
        _options = _options with { Strategy = PdfSplitStrategy.BySeparator() };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfSplitOptions.Strategy"/> to a <see cref="PdfSeparatorSplitStrategy"/>: a part after each page
    /// <paramref name="isSeparator"/> takes for a separator.
    /// </summary>
    /// <param name="isSeparator">Gives whether a page is a separator, as <see cref="PdfSplitStrategy.BySeparator(Func{PdfPage, bool})"/> says.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isSeparator"/> is null.</exception>
    public PdfSplitOptionsBuilder SplitBySeparator(Func<PdfPage, bool> isSeparator)
    {
        _options = _options with { Strategy = PdfSplitStrategy.BySeparator(isSeparator) };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.Separators"/> to <see cref="PdfSplitSeparators.Drop"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder DropSeparators()
    {
        _options = _options with { Separators = PdfSplitSeparators.Drop };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.Separators"/> to <see cref="PdfSplitSeparators.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder KeepSeparators()
    {
        _options = _options with { Separators = PdfSplitSeparators.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.FileNames"/>.</summary>
    /// <param name="pattern">The pattern the parts' files are named by, without their extension.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfSplitOptions.FileNames"/> refuses the pattern.</exception>
    public PdfSplitOptionsBuilder NameFiles(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        _options = _options with { FileNames = pattern };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.Attachments"/> to <see cref="PdfSplitAttachments.FirstPart"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder AttachFilesToFirstPart()
    {
        _options = _options with { Attachments = PdfSplitAttachments.FirstPart };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.Attachments"/> to <see cref="PdfSplitAttachments.EveryPart"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder AttachFilesToEveryPart()
    {
        _options = _options with { Attachments = PdfSplitAttachments.EveryPart };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.Attachments"/> to <see cref="PdfSplitAttachments.None"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder LeaveFilesOut()
    {
        _options = _options with { Attachments = PdfSplitAttachments.None };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.PageLabels"/> to <see cref="PdfPageLabelPlan.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder KeepPageLabels()
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.PageLabels"/> to <see cref="PdfPageLabelPlan.Continuous"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder NumberContinuously()
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Continuous };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.PageLabels"/> to <see cref="PdfPageLabelPlan.PerPart"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder NumberEachPart()
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.PerPart };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.PageLabels"/> to an <see cref="PdfPageLabelPlan.Explicit"/> plan.</summary>
    /// <param name="labels">The labels, by the pages of each part.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="labels"/> is null.</exception>
    public PdfSplitOptionsBuilder LabelPages(PdfPageLabels labels)
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Explicit(labels) };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.Structure"/> to <see cref="PdfStructurePolicy.Nest"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder NestStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Nest };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.Structure"/> to <see cref="PdfStructurePolicy.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder KeepStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.Structure"/> to <see cref="PdfStructurePolicy.Drop"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder DropStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Drop };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.CarryUnsigned"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder CarryPartsUnsigned()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.CarryUnsigned };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.AttachOriginal"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder AttachSignedOriginals()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.AttachOriginal };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.Refuse"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder RefuseSignedParts()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.Refuse };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.CertifiedParts"/> to <see cref="PdfCertifiedPartPolicy.Refuse"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder RefuseCertifiedParts()
    {
        _options = _options with { CertifiedParts = PdfCertifiedPartPolicy.Refuse };
        return this;
    }

    /// <summary>Sets <see cref="PdfSplitOptions.CertifiedParts"/> to <see cref="PdfCertifiedPartPolicy.Insist"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder TakeCertifiedParts()
    {
        _options = _options with { CertifiedParts = PdfCertifiedPartPolicy.Insist };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfSaveOptions.PruneResources"/> of <see cref="PdfSplitOptions.SaveOptions"/> to true: each part leaves
    /// behind the fonts, images and other resources its pages do not use.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder PruneResources() => SaveWith(static save => save.PruneResources());

    /// <summary>
    /// Sets <see cref="PdfSaveOptions.PruneResources"/> of <see cref="PdfSplitOptions.SaveOptions"/> to false: each part carries every
    /// resource its pages were given.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSplitOptionsBuilder KeepUnusedResources() => SaveWith(static save => save.KeepUnusedResources());

    /// <summary>Changes <see cref="PdfSplitOptions.SaveOptions"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the save options to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfSplitOptions.SaveOptions"/> refuses the options set.</exception>
    public PdfSplitOptionsBuilder SaveWith(Action<PdfSaveOptionsBuilder> configure)
    {
        var saveOptions = PdfSaveOptionsBuilder.Apply(_options.SaveOptions, configure);
        _options = _options with { SaveOptions = saveOptions };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfSplitOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfSplitOptions Apply(PdfSplitOptions options, Action<PdfSplitOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfSplitOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
