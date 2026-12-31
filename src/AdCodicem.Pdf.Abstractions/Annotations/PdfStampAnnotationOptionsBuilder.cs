using System.Runtime.CompilerServices;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Builds a <see cref="PdfStampAnnotationOptions"/> a call at a time, from its defaults (<see cref="PdfStampAnnotationOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfStampAnnotationOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it. A builder is not safe to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfStampAnnotationOptionsBuilder
{
    private PdfStampAnnotationOptions _options;

    internal PdfStampAnnotationOptionsBuilder(PdfStampAnnotationOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Name"/>.</summary>
    /// <param name="name">What the annotation is known by among those of its page.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ValueObjectException"><paramref name="name"/> is empty, or holds a control character or a lone surrogate.</exception>
    public PdfStampAnnotationOptionsBuilder KnownAs(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _options = _options with { Name = PdfAnnotationName.Create(name) };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Name"/> to null: the annotator derives one.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder WithoutName()
    {
        _options = _options with { Name = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Meaning"/>.</summary>
    /// <param name="name">What a viewer may take the stamp for, such as <see cref="PdfStampName.Approved"/>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is its type's default, which names nothing.</exception>
    public PdfStampAnnotationOptionsBuilder Meaning(PdfStampName name)
    {
        _options = _options with { Meaning = name };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Meaning"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder WithoutMeaning()
    {
        _options = _options with { Meaning = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Contents"/>.</summary>
    /// <param name="text">What the annotation says.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> has a lone surrogate.</exception>
    public PdfStampAnnotationOptionsBuilder Saying(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _options = _options with { Contents = text };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Contents"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder WithoutContents()
    {
        _options = _options with { Contents = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Date"/>.</summary>
    /// <param name="date">When the stamp was put.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder At(DateTimeOffset date)
    {
        _options = _options with { Date = date };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Date"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder WithoutDate()
    {
        _options = _options with { Date = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Author"/>.</summary>
    /// <param name="author">Who put the stamp.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> has a lone surrogate.</exception>
    public PdfStampAnnotationOptionsBuilder By(string author)
    {
        ArgumentNullException.ThrowIfNull(author);
        _options = _options with { Author = author };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Author"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder WithoutAuthor()
    {
        _options = _options with { Author = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Subject"/>.</summary>
    /// <param name="subject">What the stamp is about, in a few words.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="subject"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="subject"/> has a lone surrogate.</exception>
    public PdfStampAnnotationOptionsBuilder About(string subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        _options = _options with { Subject = subject };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampAnnotationOptions.Subject"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder WithoutSubject()
    {
        _options = _options with { Subject = null };
        return this;
    }

    /// <summary>Lets viewers move, change and delete the stamp, the default (<see cref="PdfStampAnnotationOptions.IsLocked"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder Unlocked()
    {
        _options = _options with { IsLocked = false };
        return this;
    }

    /// <summary>Has viewers keep the stamp from being moved, changed or deleted (<see cref="PdfStampAnnotationOptions.IsLocked"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampAnnotationOptionsBuilder Locked()
    {
        _options = _options with { IsLocked = true };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfStampAnnotationOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of the defaults.</summary>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfStampAnnotationOptions Apply(Action<PdfStampAnnotationOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = PdfStampAnnotationOptions.CreateBuilder();
        configure(builder);
        return builder.Build();
    }
}
