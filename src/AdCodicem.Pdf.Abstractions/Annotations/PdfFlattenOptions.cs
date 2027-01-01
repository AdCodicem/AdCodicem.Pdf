namespace AdCodicem.Pdf.Annotations;

/// <summary>What <see cref="IPdfAnnotator.Flatten"/> draws into the pages, and how. Immutable, and safe to share.</summary>
public sealed record PdfFlattenOptions
{
    /// <summary>Gets the options a call given none takes: every annotation seen somewhere, in the layer it is in.</summary>
    public static PdfFlattenOptions Default { get; } = new();

    /// <summary>Gets which annotations are drawn, by where they are seen; <see cref="PdfFlattenMode.Everything"/> by default. The others stay annotations.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no mode.</exception>
    public PdfFlattenMode Mode
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Mode), value, "The value is not a mode of flattening.");
    }

    /// <summary>Gets which annotations are drawn, by what they are; every one but links and the faces of form fields by default. The others stay annotations.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfAnnotationFilter Filter
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = PdfAnnotationFilter.Default;

    /// <summary>
    /// Gets a value indicating whether what is drawn of an annotation in a layer stays in that layer, which goes on deciding whether it is shown; true by
    /// default. When false, the layers decide now, by the document's default configuration: an annotation they show is drawn for good, and one they hide,
    /// itself or its appearance, is taken out and drawn nowhere (<see cref="Documents.PdfOperationCode.FlattenHiddenLayerDropped"/>).
    /// </summary>
    /// <remarks>
    /// They decide for a print where <see cref="Mode"/> is <see cref="PdfFlattenMode.AsPrinted"/>, and for a screen otherwise. An annotation that stays one,
    /// a link for one, stays in its layer.
    /// </remarks>
    public bool KeepsLayers { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether an annotation without an appearance is given one first, as
    /// <see cref="IPdfAnnotator.DrawMissingAppearances"/> draws it; true by default. When false, it stays an annotation.
    /// </summary>
    public bool DrawsMissingAppearances { get; init; } = true;

    /// <summary>Starts options from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfFlattenOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Starts options from these.</summary>
    /// <returns>A builder that holds what these options hold.</returns>
    public PdfFlattenOptionsBuilder ToBuilder() => new(this);
}
