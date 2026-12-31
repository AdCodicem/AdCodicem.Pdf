using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Builds a <see cref="MatrixBarcodeStyle"/> a call at a time, from its defaults (<see cref="MatrixBarcodeStyle.CreateBuilder"/>) or from an instance
/// (<see cref="MatrixBarcodeStyle.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class MatrixBarcodeStyleBuilder
{
    private MatrixBarcodeStyle _style;

    internal MatrixBarcodeStyleBuilder(MatrixBarcodeStyle style) => _style = style;

    /// <summary>Sets <see cref="MatrixBarcodeStyle.Color"/>.</summary>
    /// <param name="color">The color of the modules, much darker than what lies under them for a scanner to tell them apart.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public MatrixBarcodeStyleBuilder Colored(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        _style = _style with { Color = color };
        return this;
    }

    /// <summary>Paints under the code what its place asks for, as a style does by default: <see cref="MatrixBarcodeStyle.Background"/> is a <see cref="BarcodeBackgroundAsNeeded"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public MatrixBarcodeStyleBuilder BackgroundAsNeeded()
    {
        _style = _style with { Background = new BarcodeBackgroundAsNeeded() };
        return this;
    }

    /// <summary>Paints nothing under the code, whatever draws it: <see cref="MatrixBarcodeStyle.Background"/> is a <see cref="BarcodeNoBackground"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public MatrixBarcodeStyleBuilder WithoutBackground()
    {
        _style = _style with { Background = new BarcodeNoBackground() };
        return this;
    }

    /// <summary>Paints a color under the code: <see cref="MatrixBarcodeStyle.Background"/> is a <see cref="BarcodeColorBackground"/>.</summary>
    /// <param name="color">The color.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public MatrixBarcodeStyleBuilder OnBackground(PdfColor color)
    {
        _style = _style with { Background = new BarcodeColorBackground(color) };
        return this;
    }

    /// <summary>Sets <see cref="MatrixBarcodeStyle.Narrowing"/>.</summary>
    /// <param name="fraction">The part of a module each dark area is narrowed by, from 0 to 0.5.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjects.ValueObjectException"><paramref name="fraction"/> is not from 0 to 0.5.</exception>
    public MatrixBarcodeStyleBuilder NarrowBars(double fraction)
    {
        _style = _style with { Narrowing = BarcodeNarrowing.Create(fraction) };
        return this;
    }

    /// <summary>Gives the style as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public MatrixBarcodeStyle Build() => _style;

    /// <summary>Gives what <paramref name="configure"/> makes of the defaults.</summary>
    /// <param name="configure">Sets the style.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static MatrixBarcodeStyle Apply(Action<MatrixBarcodeStyleBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = MatrixBarcodeStyle.CreateBuilder();
        configure(builder);
        return builder.Build();
    }
}
