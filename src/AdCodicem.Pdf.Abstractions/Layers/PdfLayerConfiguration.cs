using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Layers;

/// <summary>One way of presenting a document's layers (ISO 32000-1, 8.11.4.3): which are shown, which are locked, and how a viewer lists them.</summary>
/// <remarks>
/// Its lists are read when they are asked for, and kept until those of the configurations asked since hold 100,000 entries: past that, hold in a variable a list that is gone
/// back to between two configurations. Once the document has changed, ask <see cref="IPdfLayerCollection"/> for the configuration again: a list this one reads then may mix
/// what the document held with what it holds.
/// A list names only layers the document declares: any other object is passed over, which validation reports (<see cref="Validation.PdfValidationRuleId.LayerConfigurationUnknownGroup"/>).
/// </remarks>
public sealed class PdfLayerConfiguration
{
    private readonly ILayerConfigurationSource _source;

    // What a caller gave: what a document has is asked of its reader, which keeps it.
    private readonly IReadOnlyList<PdfLayer>? _shown;
    private readonly IReadOnlyList<PdfLayer>? _locked;
    private readonly IReadOnlyList<IReadOnlyList<PdfLayer>>? _radioGroups;
    private readonly IReadOnlyList<PdfLayerPanelItem>? _panel;

    /// <summary>Initializes a configuration that shows, locks and lists nothing, for what stands in for <see cref="IPdfLayerCollection"/> in a test.</summary>
    public PdfLayerConfiguration()
        : this(NoLayerConfigurationSource.Instance)
    {
    }

    internal PdfLayerConfiguration(ILayerConfigurationSource source) => _source = source;

    /// <summary>Gets the configuration's name; null for none.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the application or the feature that made the configuration; null where the file does not say.</summary>
    public string? Creator { get; init; }

    /// <summary>
    /// Gets the layers shown before what the document is opened for is taken into account, in the document's order:
    /// <see cref="IPdfLayerCollection.VisibilityFor"/> takes it into account.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The configuration is a document's, which was disposed.</exception>
    /// <exception cref="InvalidOperationException">The configuration is a document's, of which a <c>SaveAsync</c> has not completed.</exception>
    /// <exception cref="PdfLimitExceededException">The list has to be read, and <see cref="IPdfLayerCollection"/> says why it cannot be.</exception>
    /// <exception cref="ArgumentNullException">The value given is null.</exception>
    public IReadOnlyList<PdfLayer> Shown
    {
        get => _shown ?? _source.ReadShown();
        init => _shown = PdfLayer.Kept(value);
    }

    /// <summary>Gets the layers a viewer does not let its user show or hide.</summary>
    /// <exception cref="ObjectDisposedException">The configuration is a document's, which was disposed.</exception>
    /// <exception cref="InvalidOperationException">The configuration is a document's, of which a <c>SaveAsync</c> has not completed.</exception>
    /// <exception cref="PdfLimitExceededException">The list has to be read, and <see cref="IPdfLayerCollection"/> says why it cannot be.</exception>
    /// <exception cref="ArgumentNullException">The value given is null.</exception>
    public IReadOnlyList<PdfLayer> Locked
    {
        get => _locked ?? _source.ReadLocked();
        init => _locked = PdfLayer.Kept(value);
    }

    /// <summary>Gets the sets of layers of which a viewer shows one at a time: showing one hides the others of its set.</summary>
    /// <exception cref="ObjectDisposedException">The configuration is a document's, which was disposed.</exception>
    /// <exception cref="InvalidOperationException">The configuration is a document's, of which a <c>SaveAsync</c> has not completed.</exception>
    /// <exception cref="PdfLimitExceededException">The list has to be read, and <see cref="IPdfLayerCollection"/> says why it cannot be.</exception>
    /// <exception cref="ArgumentNullException">The value given is null.</exception>
    public IReadOnlyList<IReadOnlyList<PdfLayer>> RadioGroups
    {
        get => _radioGroups ?? _source.ReadRadioGroups();
        init => _radioGroups = PdfLayer.Kept(value?.Select(static group => (IReadOnlyList<PdfLayer>)PdfLayer.Kept(group))!);
    }

    /// <summary>
    /// Gets the lines of the panel a viewer lists the layers in, from the first to the last, each with its level. A layer that has no line is not listed, but
    /// for some viewers, which list every layer where the file orders none. A file may ask that a viewer list only the layers of the pages it shows
    /// (<c>/ListMode</c>): that is not said here.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The configuration is a document's, which was disposed.</exception>
    /// <exception cref="InvalidOperationException">The configuration is a document's, of which a <c>SaveAsync</c> has not completed.</exception>
    /// <exception cref="PdfLimitExceededException">The list has to be read, and <see cref="IPdfLayerCollection"/> says why it cannot be.</exception>
    /// <exception cref="ArgumentNullException">The value given is null.</exception>
    public IReadOnlyList<PdfLayerPanelItem> Panel
    {
        get => _panel ?? _source.ReadPanel();
        init => _panel = PdfLayer.Kept(value);
    }

    /// <summary>Gets what reads the configuration.</summary>
    internal ILayerConfigurationSource Source => _source;

    /// <inheritdoc/>
    public override string ToString() => Name ?? "Unnamed configuration";
}
