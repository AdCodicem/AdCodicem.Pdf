using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the builders of every annotation have (<see cref="PdfAnnotationSpec"/>).</summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it. A builder is not safe to share between threads; the annotation it builds is.
/// </remarks>
/// <typeparam name="TBuilder">The builder, which each call gives back.</typeparam>
public abstract class PdfAnnotationBuilder<TBuilder>
    where TBuilder : PdfAnnotationBuilder<TBuilder>
{
    private protected PdfAnnotationBuilder(PdfAnnotationSpec spec) => Spec = spec;

    /// <summary>The annotation as the calls made it so far, of the type the builder builds: a verb replaces it by a copy.</summary>
    private protected PdfAnnotationSpec Spec { get; set; }

    private protected TBuilder Self => (TBuilder)this;

    /// <summary>Sets <see cref="PdfAnnotationSpec.Name"/>.</summary>
    /// <param name="name">What the annotation is known by among those of its page.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ValueObjectException"><paramref name="name"/> is empty, or holds a control character or a lone surrogate.</exception>
    public TBuilder KnownAs(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Spec = Spec with { Name = PdfAnnotationName.Create(name) };
        return Self;
    }

    /// <summary>Sets <see cref="PdfAnnotationSpec.Name"/> to null: the annotator derives one.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder WithoutName()
    {
        Spec = Spec with { Name = null };
        return Self;
    }

    /// <summary>Sets <see cref="PdfAnnotationSpec.Contents"/>.</summary>
    /// <param name="text">What the annotation says.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> has a lone surrogate.</exception>
    public TBuilder Saying(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Spec = Spec with { Contents = text };
        return Self;
    }

    /// <summary>Sets <see cref="PdfAnnotationSpec.Contents"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder WithoutContents()
    {
        Spec = Spec with { Contents = null };
        return Self;
    }

    /// <summary>Sets <see cref="PdfAnnotationSpec.Date"/>.</summary>
    /// <param name="date">When the annotation was made.</param>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder At(DateTimeOffset date)
    {
        Spec = Spec with { Date = date };
        return Self;
    }

    /// <summary>Sets <see cref="PdfAnnotationSpec.Date"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder WithoutDate()
    {
        Spec = Spec with { Date = null };
        return Self;
    }

    /// <summary>Lets viewers move, change and delete the annotation, the default (<see cref="PdfAnnotationSpec.IsLocked"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder Unlocked()
    {
        Spec = Spec with { IsLocked = false };
        return Self;
    }

    /// <summary>Has viewers keep the annotation from being moved, changed or deleted (<see cref="PdfAnnotationSpec.IsLocked"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder Locked()
    {
        Spec = Spec with { IsLocked = true };
        return Self;
    }

    /// <summary>Sets <see cref="PdfAnnotationSpec.Layer"/>.</summary>
    /// <param name="name">The layer's name.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ValueObjectException"><paramref name="name"/> is empty, or has a lone surrogate.</exception>
    public TBuilder InLayer(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Spec = Spec with { Layer = PdfLayerName.Create(name) };
        return Self;
    }

    /// <summary>Sets <see cref="PdfAnnotationSpec.Layer"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder WithoutLayer()
    {
        Spec = Spec with { Layer = null };
        return Self;
    }

    /// <summary>Shows the annotation on the screen and on paper, the default (<see cref="PdfAnnotationSpec.Visibility"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder EverywhereAlike()
    {
        Spec = Spec with { Visibility = PdfVisibility.EverywhereAlike };
        return Self;
    }

    /// <summary>Shows the annotation on paper alone (<see cref="PdfAnnotationSpec.Visibility"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder OnlyWhenPrinted()
    {
        Spec = Spec with { Visibility = PdfVisibility.OnlyWhenPrinted };
        return Self;
    }

    /// <summary>Shows the annotation on the screen alone (<see cref="PdfAnnotationSpec.Visibility"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder OnlyOnScreen()
    {
        Spec = Spec with { Visibility = PdfVisibility.OnlyOnScreen };
        return Self;
    }
}
