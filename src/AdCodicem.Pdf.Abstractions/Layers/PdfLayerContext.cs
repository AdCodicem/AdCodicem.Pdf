using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// Who reads a document and how, for the layers that depend on it (<see cref="IPdfLayerCollection.VisibilityFor"/>). Immutable, and safe to share.
/// </summary>
/// <remarks>What is not given, null, changes no layer: those that depend on it stay as the configuration has them.</remarks>
public sealed record PdfLayerContext
{
    /// <summary>Gets the context that gives nothing.</summary>
    public static PdfLayerContext Default { get; } = new();

    /// <summary>Gets the magnification the page is shown at. A layer is shown where its range holds it (<see cref="PdfLayerZoomRange"/>).</summary>
    /// <exception cref="ArgumentException">The value is its type's default, which is no magnification.</exception>
    public PdfMagnification? Zoom
    {
        get;
        init => field = value is { Value: 0 }
            ? throw new ArgumentException("The value is no magnification.", nameof(Zoom))
            : value;
    }

    /// <summary>Gets the reader's language.</summary>
    /// <remarks>
    /// Of the layers a configuration applies the language to together, those in this very language are shown. Where there is none, those in the same language of
    /// another place are, if they are marked for it (<see cref="PdfLayerLanguage.IsPreferred"/>). Every other that states a language is hidden.
    /// </remarks>
    /// <exception cref="ArgumentException">The value is its type's default, which names no language.</exception>
    public PdfLanguage? Language
    {
        get;
        init => field = value is { } language && string.IsNullOrEmpty(language.Value)
            ? throw new ArgumentException("The value names no language.", nameof(Language))
            : value;
    }

    /// <summary>Gets the reader's name.</summary>
    /// <remarks>
    /// As a title or an organization, it is compared with the names a layer gives character for character, case included. A layer meant for others is hidden, and one meant for
    /// a kind of reader the context says nothing of (<see cref="PdfLayerAudienceKind"/>) stays as it is.
    /// </remarks>
    public string? Individual { get; init; }

    /// <summary>Gets the reader's title or position.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the reader's organization.</summary>
    public string? Organization { get; init; }

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfLayerContextBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from this context, which stays as it is.</summary>
    /// <returns>The builder.</returns>
    public PdfLayerContextBuilder ToBuilder() => new(this);
}
