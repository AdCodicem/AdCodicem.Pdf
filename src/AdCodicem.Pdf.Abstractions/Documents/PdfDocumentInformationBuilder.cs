namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfDocumentInformation"/> a call at a time, from its defaults
/// (<see cref="PdfDocumentInformation.CreateBuilder"/>) or from an instance
/// (<see cref="PdfDocumentInformation.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfDocumentInformationBuilder
{
    private PdfDocumentInformation _options;

    internal PdfDocumentInformationBuilder(PdfDocumentInformation options) => _options = options;

    /// <summary>Sets <see cref="PdfDocumentInformation.Title"/>.</summary>
    /// <param name="title">The text.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfDocumentInformation.Title"/> refuses the value.</exception>
    public PdfDocumentInformationBuilder Titled(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        _options = _options with { Title = title };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Title"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder WithoutTitle()
    {
        _options = _options with { Title = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Author"/>.</summary>
    /// <param name="author">The text.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfDocumentInformation.Author"/> refuses the value.</exception>
    public PdfDocumentInformationBuilder WrittenBy(string author)
    {
        ArgumentNullException.ThrowIfNull(author);
        _options = _options with { Author = author };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Author"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder WithoutAuthor()
    {
        _options = _options with { Author = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Subject"/>.</summary>
    /// <param name="subject">The text.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="subject"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfDocumentInformation.Subject"/> refuses the value.</exception>
    public PdfDocumentInformationBuilder About(string subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        _options = _options with { Subject = subject };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Subject"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder WithoutSubject()
    {
        _options = _options with { Subject = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Keywords"/>.</summary>
    /// <param name="keywords">The text.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keywords"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfDocumentInformation.Keywords"/> refuses the value.</exception>
    public PdfDocumentInformationBuilder IndexedUnder(string keywords)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        _options = _options with { Keywords = keywords };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Keywords"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder WithoutKeywords()
    {
        _options = _options with { Keywords = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Creator"/>.</summary>
    /// <param name="application">The text.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="application"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfDocumentInformation.Creator"/> refuses the value.</exception>
    public PdfDocumentInformationBuilder CreatedWith(string application)
    {
        ArgumentNullException.ThrowIfNull(application);
        _options = _options with { Creator = application };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Creator"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder WithoutCreator()
    {
        _options = _options with { Creator = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Producer"/>.</summary>
    /// <param name="application">The text.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="application"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfDocumentInformation.Producer"/> refuses the value.</exception>
    public PdfDocumentInformationBuilder ProducedBy(string application)
    {
        ArgumentNullException.ThrowIfNull(application);
        _options = _options with { Producer = application };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.Producer"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder WithoutProducer()
    {
        _options = _options with { Producer = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.CreationDate"/>.</summary>
    /// <param name="date">The date.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder CreatedOn(DateTimeOffset date)
    {
        _options = _options with { CreationDate = date };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.CreationDate"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder WithoutCreationDate()
    {
        _options = _options with { CreationDate = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.ModificationDate"/>.</summary>
    /// <param name="date">The date.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder ModifiedOn(DateTimeOffset date)
    {
        _options = _options with { ModificationDate = date };
        return this;
    }

    /// <summary>Sets <see cref="PdfDocumentInformation.ModificationDate"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfDocumentInformationBuilder WithoutModificationDate()
    {
        _options = _options with { ModificationDate = null };
        return this;
    }

    /// <summary>Gives the information as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfDocumentInformation Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfDocumentInformation Apply(PdfDocumentInformation options, Action<PdfDocumentInformationBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfDocumentInformationBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
