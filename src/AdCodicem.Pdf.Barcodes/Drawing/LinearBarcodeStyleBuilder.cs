using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Builds a <see cref="LinearBarcodeStyle"/> a call at a time, from its defaults (<see cref="LinearBarcodeStyle.CreateBuilder"/>) or from an instance
/// (<see cref="LinearBarcodeStyle.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class LinearBarcodeStyleBuilder
{
    private LinearBarcodeStyle _style;

    internal LinearBarcodeStyleBuilder(LinearBarcodeStyle style) => _style = style;

    /// <summary>Sets <see cref="LinearBarcodeStyle.Color"/>.</summary>
    /// <param name="color">The color of the bars, much darker than what lies under them for a scanner to tell them apart.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public LinearBarcodeStyleBuilder Colored(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        _style = _style with { Color = color };
        return this;
    }

    /// <summary>Paints under the code what its place asks for, as a style does by default: <see cref="LinearBarcodeStyle.Background"/> is a <see cref="BarcodeBackgroundAsNeeded"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public LinearBarcodeStyleBuilder BackgroundAsNeeded()
    {
        _style = _style with { Background = new BarcodeBackgroundAsNeeded() };
        return this;
    }

    /// <summary>Paints nothing under the code, whatever draws it: <see cref="LinearBarcodeStyle.Background"/> is a <see cref="BarcodeNoBackground"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public LinearBarcodeStyleBuilder WithoutBackground()
    {
        _style = _style with { Background = new BarcodeNoBackground() };
        return this;
    }

    /// <summary>Paints a color under the code: <see cref="LinearBarcodeStyle.Background"/> is a <see cref="BarcodeColorBackground"/>.</summary>
    /// <param name="color">The color.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public LinearBarcodeStyleBuilder OnBackground(PdfColor color)
    {
        _style = _style with { Background = new BarcodeColorBackground(color) };
        return this;
    }

    /// <summary>Sets <see cref="LinearBarcodeStyle.Narrowing"/>.</summary>
    /// <param name="fraction">The part of a module each bar is narrowed by, from 0 to 0.5.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjects.ValueObjectException"><paramref name="fraction"/> is not from 0 to 0.5.</exception>
    public LinearBarcodeStyleBuilder NarrowBars(double fraction)
    {
        _style = _style with { Narrowing = BarcodeNarrowing.Create(fraction) };
        return this;
    }

    /// <summary>Prints the code's text under the bars, in the generic family <see cref="PdfFontFamily.SansSerif"/>, as a style does by default.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public LinearBarcodeStyleBuilder ShowText()
    {
        _style = _style with { Text = LinearBarcodeStyle.SansSerif };
        return this;
    }

    /// <summary>Prints nothing under the bars, which take the whole height: <see cref="LinearBarcodeStyle.Text"/> is a <see cref="BarcodeNoText"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public LinearBarcodeStyleBuilder HideText()
    {
        _style = _style with { Text = new BarcodeNoText() };
        return this;
    }

    /// <summary>Prints the code's text under the bars in a font: <see cref="LinearBarcodeStyle.Text"/> is a <see cref="BarcodeShownText"/>.</summary>
    /// <param name="font">The font.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is null.</exception>
    public LinearBarcodeStyleBuilder TextInFont(PdfTextFont font)
    {
        _style = _style with { Text = new BarcodeShownText(font) };
        return this;
    }

    /// <summary>Gives the style as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public LinearBarcodeStyle Build() => _style;

    /// <summary>Gives what <paramref name="configure"/> makes of the defaults.</summary>
    /// <param name="configure">Sets the style.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static LinearBarcodeStyle Apply(Action<LinearBarcodeStyleBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = LinearBarcodeStyle.CreateBuilder();
        configure(builder);
        return builder.Build();
    }
}
