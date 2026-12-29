using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfBatesNumbering"/> a call at a time, from the default (<see cref="PdfBatesNumbering.CreateBuilder"/>) or from an
/// instance (<see cref="PdfBatesNumbering.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfBatesNumberingBuilder : PdfPlacedMarkBuilder<PdfBatesNumberingBuilder>
{
    /// <summary>What the numbering holds but what every mark, and every placed one, holds.</summary>
    private PdfBatesNumbering _numbering;

    internal PdfBatesNumberingBuilder(PdfBatesNumbering numbering)
        : base(numbering, numbering.Place) => _numbering = numbering;

    /// <summary>Sets <see cref="PdfBatesNumbering.Prefix"/>.</summary>
    /// <param name="prefix">The text before each number; empty for none.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> holds a control character, or a lone surrogate.</exception>
    public PdfBatesNumberingBuilder Prefixed(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        _numbering = _numbering with { Prefix = prefix };
        return this;
    }

    /// <summary>Sets <see cref="PdfBatesNumbering.Suffix"/>.</summary>
    /// <param name="suffix">The text after each number; empty for none.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="suffix"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="suffix"/> holds a control character, or a lone surrogate.</exception>
    public PdfBatesNumberingBuilder Suffixed(string suffix)
    {
        ArgumentNullException.ThrowIfNull(suffix);
        _numbering = _numbering with { Suffix = suffix };
        return this;
    }

    /// <summary>Sets <see cref="PdfBatesNumbering.Digits"/>.</summary>
    /// <param name="digits">How many digits a number is written with, zeros before it: 1 to 19.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="digits"/> is under 1, or over 19.</exception>
    public PdfBatesNumberingBuilder PaddedTo(int digits)
    {
        _numbering = _numbering with { Digits = digits };
        return this;
    }

    /// <summary>Sets <see cref="PdfBatesNumbering.Overflow"/> to <see cref="PdfBatesOverflow.Widen"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfBatesNumberingBuilder WidenOnOverflow()
    {
        _numbering = _numbering with { Overflow = PdfBatesOverflow.Widen };
        return this;
    }

    /// <summary>Sets <see cref="PdfBatesNumbering.Overflow"/> to <see cref="PdfBatesOverflow.Refuse"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfBatesNumberingBuilder RefuseOverflow()
    {
        _numbering = _numbering with { Overflow = PdfBatesOverflow.Refuse };
        return this;
    }

    /// <summary>Sets <see cref="PdfBatesNumbering.PageLabels"/> to <see cref="PdfBatesPageLabels.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfBatesNumberingBuilder KeepPageLabels()
    {
        _numbering = _numbering with { PageLabels = PdfBatesPageLabels.Keep };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfBatesNumbering.PageLabels"/> to <see cref="PdfBatesPageLabels.Mirror"/>, which says what a suffix costs.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfBatesNumberingBuilder MirrorInPageLabels()
    {
        _numbering = _numbering with { PageLabels = PdfBatesPageLabels.Mirror };
        return this;
    }

    /// <summary>Sets <see cref="PdfBatesNumbering.Style"/>.</summary>
    /// <param name="style">How the numbers look.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    public PdfBatesNumberingBuilder StyledAs(PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        _numbering = _numbering with { Style = style };
        return this;
    }

    /// <summary>Changes <see cref="PdfBatesNumbering.Style"/>.</summary>
    /// <param name="configure">Sets how the numbers look, from what is set already.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfBatesNumberingBuilder StyledAs(Action<PdfTextStyleBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = _numbering.Style.ToBuilder();
        configure(builder);
        return StyledAs(builder.Build());
    }

    /// <summary>Numbers every page: <see cref="PdfBatesNumbering.Pages"/> is <see cref="PdfPageSelection.EveryPage"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfBatesNumberingBuilder OnEveryPage()
    {
        _numbering = _numbering with { Pages = PdfPageSelection.EveryPage };
        return this;
    }

    /// <summary>Sets <see cref="PdfBatesNumbering.Pages"/>.</summary>
    /// <param name="pages">The pages: <c>OnPages(1..)</c>, or <c>OnPages(PdfPageSelection.Parse("1-3,6,z"))</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="pages"/> holds no item.</exception>
    public PdfBatesNumberingBuilder OnPages(params PdfPageSelection pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        _numbering = _numbering with { Pages = pages };
        return this;
    }

    /// <summary>Gives the numbering as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfBatesNumbering Build() => _numbering with { Id = Id, Depth = Depth, Opacity = Opacity, Place = Place };
}
