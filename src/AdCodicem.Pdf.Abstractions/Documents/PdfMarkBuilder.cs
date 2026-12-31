using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Layers;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What the builders of every kind of mark have: how the mark is known, and how it lies with the page (<see cref="PdfMark"/>).</summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; the mark it builds is.
/// </remarks>
/// <typeparam name="TBuilder">The builder, which each call gives back.</typeparam>
public abstract class PdfMarkBuilder<TBuilder>
    where TBuilder : PdfMarkBuilder<TBuilder>
{
    private protected PdfMarkBuilder(PdfMarkId id) => Id = id;

    private protected PdfMarkBuilder(PdfMark mark) =>
        (Id, Depth, Opacity, Layer, Visibility) = (mark.Id, mark.Depth, mark.Opacity, mark.Layer, mark.Visibility);

    private protected PdfMarkId Id { get; private set; }

    private protected PdfMarkDepth Depth { get; private set; }

    private protected PdfOpacity Opacity { get; private set; } = PdfOpacity.Opaque;

    private protected PdfLayerName? Layer { get; private set; }

    private protected PdfVisibility Visibility { get; private set; }

    private protected TBuilder Self => (TBuilder)this;

    /// <summary>Sets <see cref="PdfMark.Id"/>.</summary>
    /// <param name="id">What the mark is known by: not blank, with no control character.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <exception cref="ValueObjectException"><paramref name="id"/> is blank, or holds a control character.</exception>
    public TBuilder KnownAs(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        Id = PdfMarkId.Create(id);
        return Self;
    }

    /// <summary>Sets <see cref="PdfMark.Depth"/> to <see cref="PdfMarkDepth.Over"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder Over()
    {
        Depth = PdfMarkDepth.Over;
        return Self;
    }

    /// <summary>Sets <see cref="PdfMark.Depth"/> to <see cref="PdfMarkDepth.Under"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder Under()
    {
        Depth = PdfMarkDepth.Under;
        return Self;
    }

    /// <summary>Sets <see cref="PdfMark.Opacity"/>.</summary>
    /// <param name="opacity">How much the mark hides of what is behind it, from 0, nothing, to 1, all of it.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjectException"><paramref name="opacity"/> is not from 0 to 1.</exception>
    public TBuilder Faded(double opacity)
    {
        Opacity = PdfOpacity.Create(opacity);
        return Self;
    }

    /// <summary>Sets <see cref="PdfMark.Layer"/>.</summary>
    /// <param name="name">The layer's name.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ValueObjectException"><paramref name="name"/> is empty, or has a lone surrogate.</exception>
    public TBuilder InLayer(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Layer = PdfLayerName.Create(name);
        return Self;
    }

    /// <summary>Sets <see cref="PdfMark.Layer"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder WithoutLayer()
    {
        Layer = null;
        return Self;
    }

    /// <summary>Sets <see cref="PdfMark.Visibility"/> to <see cref="PdfVisibility.EverywhereAlike"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder EverywhereAlike()
    {
        Visibility = PdfVisibility.EverywhereAlike;
        return Self;
    }

    /// <summary>Sets <see cref="PdfMark.Visibility"/> to <see cref="PdfVisibility.OnlyWhenPrinted"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder OnlyWhenPrinted()
    {
        Visibility = PdfVisibility.OnlyWhenPrinted;
        return Self;
    }

    /// <summary>Sets <see cref="PdfMark.Visibility"/> to <see cref="PdfVisibility.OnlyOnScreen"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder OnlyOnScreen()
    {
        Visibility = PdfVisibility.OnlyOnScreen;
        return Self;
    }
}
