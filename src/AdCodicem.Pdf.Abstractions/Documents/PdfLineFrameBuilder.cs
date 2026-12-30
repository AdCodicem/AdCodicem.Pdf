using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfLineFrame"/> a call at a time, from its defaults (<see cref="PdfLineFrame.CreateBuilder"/>) or from an
/// instance (<see cref="PdfLineFrame.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfLineFrameBuilder
{
    private PdfLineFrame _frame;

    internal PdfLineFrameBuilder(PdfLineFrame frame) => _frame = frame;

    /// <summary>Sets <see cref="PdfLineFrame.Corners"/> to <see cref="PdfFrameCorners.Squared"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLineFrameBuilder Squared()
    {
        _frame = _frame with { Corners = PdfFrameCorners.Squared };
        return this;
    }

    /// <summary>Sets <see cref="PdfLineFrame.Corners"/> to <see cref="PdfFrameCorners.Rounded"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLineFrameBuilder Rounded()
    {
        _frame = _frame with { Corners = PdfFrameCorners.Rounded };
        return this;
    }

    /// <summary>Sets <see cref="PdfLineFrame.Lines"/> to <see cref="PdfFrameLines.One"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLineFrameBuilder SingleLined()
    {
        _frame = _frame with { Lines = PdfFrameLines.One };
        return this;
    }

    /// <summary>Sets <see cref="PdfLineFrame.Lines"/> to <see cref="PdfFrameLines.Two"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLineFrameBuilder DoubleLined()
    {
        _frame = _frame with { Lines = PdfFrameLines.Two };
        return this;
    }

    /// <summary>Sets <see cref="PdfLineFrame.Color"/>.</summary>
    /// <param name="color">The color of the lines.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public PdfLineFrameBuilder Colored(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        _frame = _frame with { Color = color };
        return this;
    }

    /// <summary>Paints nothing within the frame: <see cref="PdfLineFrame.Fill"/> is null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLineFrameBuilder Unfilled()
    {
        _frame = _frame with { Fill = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfLineFrame.Fill"/>.</summary>
    /// <param name="color">The color painted behind the stamp.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public PdfLineFrameBuilder Filled(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        _frame = _frame with { Fill = color };
        return this;
    }

    /// <summary>Sets <see cref="PdfLineFrame.Padding"/>.</summary>
    /// <param name="points">The room between the lines and what the stamp holds, in points, 0 or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is negative, or no finite number a reader holds.</exception>
    public PdfLineFrameBuilder Padded(double points)
    {
        _frame = _frame with { Padding = points };
        return this;
    }

    /// <summary>Gives the frame as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfLineFrame Build() => _frame;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="frame"/>.</summary>
    /// <param name="frame">The frame it starts from.</param>
    /// <param name="configure">Sets the frame.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfLineFrame Apply(PdfLineFrame frame, Action<PdfLineFrameBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfLineFrameBuilder(frame);
        configure(builder);
        return builder.Build();
    }
}
