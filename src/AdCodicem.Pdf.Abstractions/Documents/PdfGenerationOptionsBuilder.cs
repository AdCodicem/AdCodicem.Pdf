using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfGenerationOptions"/> a call at a time, from its defaults (<see cref="PdfGenerationOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfGenerationOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfGenerationOptionsBuilder
{
    private PdfGenerationOptions _options;

    internal PdfGenerationOptionsBuilder(PdfGenerationOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfGenerationOptions.Version"/> to <see cref="PdfOutputVersion.Pdf17"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder WritePdf17()
    {
        _options = _options with { Version = PdfOutputVersion.Pdf17 };
        return this;
    }

    /// <summary>Sets <see cref="PdfGenerationOptions.Version"/> to <see cref="PdfOutputVersion.Pdf20"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder WritePdf20()
    {
        _options = _options with { Version = PdfOutputVersion.Pdf20 };
        return this;
    }

    /// <summary>Sets <see cref="PdfGenerationOptions.Information"/> to what a callback builds.</summary>
    /// <param name="configure">Sets what the documents say of themselves, from what they say so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfGenerationOptionsBuilder DescribedBy(Action<PdfDocumentInformationBuilder> configure)
    {
        _options = _options with { Information = PdfDocumentInformationBuilder.Apply(_options.Information ?? new PdfDocumentInformation(), configure) };
        return this;
    }

    /// <summary>Has the documents say nothing of themselves.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder WithoutInformation()
    {
        _options = _options with { Information = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfGenerationOptions.Language"/>.</summary>
    /// <param name="language">The language, <c>(PdfLanguage)"fr-FR"</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value, which is no language.</exception>
    public PdfGenerationOptionsBuilder InLanguage(PdfLanguage language)
    {
        _options = _options with { Language = language };
        return this;
    }

    /// <summary>Leaves <see cref="PdfGenerationOptions.Language"/> not said.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder WithoutLanguage()
    {
        _options = _options with { Language = null };
        return this;
    }

    /// <summary>Changes <see cref="PdfGenerationOptions.ViewerPreferences"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the preferences to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfGenerationOptionsBuilder ViewedWith(Action<PdfViewerPreferencesBuilder> configure)
    {
        _options = _options with { ViewerPreferences = PdfViewerPreferencesBuilder.Apply(_options.ViewerPreferences, configure) };
        return this;
    }

    /// <summary>Has the documents ask nothing of a viewer: <see cref="PdfViewerPreferences.None"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder WithoutViewerPreferences()
    {
        _options = _options with { ViewerPreferences = PdfViewerPreferences.None };
        return this;
    }

    /// <summary>Sets <see cref="PdfGenerationOptions.DocumentId"/>.</summary>
    /// <param name="documentId">The identifier.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="documentId"/> is null.</exception>
    public PdfGenerationOptionsBuilder SetDocumentId(PdfDocumentId documentId)
    {
        _options = _options with { DocumentId = documentId ?? throw new ArgumentNullException(nameof(documentId)) };
        return this;
    }

    /// <summary>Has the identifier computed from the bytes written.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder DeriveDocumentId()
    {
        _options = _options with { DocumentId = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfGenerationOptions.Compress"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder Compress()
    {
        _options = _options with { Compress = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfGenerationOptions.Compress"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder StoreUncompressed()
    {
        _options = _options with { Compress = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfGenerationOptions.MissingCharacters"/> to <see cref="PdfMissingCharacterPolicy.Draw"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder DrawMissingCharacters()
    {
        _options = _options with { MissingCharacters = PdfMissingCharacterPolicy.Draw };
        return this;
    }

    /// <summary>Sets <see cref="PdfGenerationOptions.MissingCharacters"/> to <see cref="PdfMissingCharacterPolicy.Refuse"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfGenerationOptionsBuilder RefuseMissingCharacters()
    {
        _options = _options with { MissingCharacters = PdfMissingCharacterPolicy.Refuse };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfGenerationOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfGenerationOptions Apply(PdfGenerationOptions options, Action<PdfGenerationOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfGenerationOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
