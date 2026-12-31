using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the builders of every annotation but a link have (<see cref="PdfMarkupAnnotationSpec"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
/// <typeparam name="TBuilder">The builder, which each call gives back.</typeparam>
public abstract class PdfMarkupAnnotationBuilder<TBuilder> : PdfAnnotationBuilder<TBuilder>
    where TBuilder : PdfMarkupAnnotationBuilder<TBuilder>
{
    private protected PdfMarkupAnnotationBuilder(PdfMarkupAnnotationSpec spec)
        : base(spec)
    {
    }

    private PdfMarkupAnnotationSpec Markup => (PdfMarkupAnnotationSpec)Spec;

    /// <summary>Sets <see cref="PdfMarkupAnnotationSpec.Author"/>.</summary>
    /// <param name="author">Who made the annotation.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> has a lone surrogate.</exception>
    public TBuilder By(string author)
    {
        ArgumentNullException.ThrowIfNull(author);
        Spec = Markup with { Author = author };
        return Self;
    }

    /// <summary>Sets <see cref="PdfMarkupAnnotationSpec.Author"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder WithoutAuthor()
    {
        Spec = Markup with { Author = null };
        return Self;
    }

    /// <summary>Sets <see cref="PdfMarkupAnnotationSpec.Subject"/>.</summary>
    /// <param name="subject">What the annotation is about, in a few words.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="subject"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="subject"/> has a lone surrogate.</exception>
    public TBuilder About(string subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        Spec = Markup with { Subject = subject };
        return Self;
    }

    /// <summary>Sets <see cref="PdfMarkupAnnotationSpec.Subject"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder WithoutSubject()
    {
        Spec = Markup with { Subject = null };
        return Self;
    }

    /// <summary>Sets <see cref="PdfMarkupAnnotationSpec.Opacity"/>.</summary>
    /// <param name="opacity">How much the annotation hides of what is behind it, from 0, nothing, to 1, all of it.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjectException"><paramref name="opacity"/> is not from 0 to 1.</exception>
    public TBuilder Faded(double opacity)
    {
        Spec = Markup with { Opacity = PdfOpacity.Create(opacity) };
        return Self;
    }
}
