using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Builds a <see cref="SwissQrBillLayout"/> a call at a time, from its defaults (<see cref="SwissQrBillLayout.CreateBuilder"/>) or from an instance
/// (<see cref="SwissQrBillLayout.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class SwissQrBillLayoutBuilder
{
    private SwissQrBillLayout _layout;

    internal SwissQrBillLayoutBuilder(SwissQrBillLayout layout) => _layout = layout;

    /// <summary>Draws lines to cut along, scissors on them, as a layout does by default: <see cref="SwissQrBillLayout.Scissors"/> is <see langword="true"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillLayoutBuilder WithScissors()
    {
        _layout = _layout with { Scissors = true };
        return this;
    }

    /// <summary>Draws no line, for paper whose perforation takes its place: <see cref="SwissQrBillLayout.Scissors"/> is <see langword="false"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillLayoutBuilder OnPerforatedPaper()
    {
        _layout = _layout with { Scissors = false };
        return this;
    }

    /// <summary>Sets <see cref="SwissQrBillLayout.X"/> and <see cref="SwissQrBillLayout.Y"/>.</summary>
    /// <param name="x">The left edge of the slip, in points.</param>
    /// <param name="y">The bottom edge of the slip, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="x"/> or <paramref name="y"/> is no finite number a reader holds.</exception>
    public SwissQrBillLayoutBuilder At(double x, double y)
    {
        _layout = _layout with { X = Measures.Coordinate(x, nameof(x)), Y = Measures.Coordinate(y, nameof(y)) };
        return this;
    }

    /// <summary>Gives the layout as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public SwissQrBillLayout Build() => _layout;

    /// <summary>Gives what <paramref name="configure"/> makes of the defaults.</summary>
    /// <param name="configure">Sets the layout.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static SwissQrBillLayout Apply(Action<SwissQrBillLayoutBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = SwissQrBillLayout.CreateBuilder();
        configure(builder);
        return builder.Build();
    }
}
