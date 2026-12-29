using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfPageFitOptions"/> a call at a time, from its defaults (<see cref="PdfPageFitOptions.CreateBuilder"/>) or from an instance
/// (<see cref="PdfPageFitOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfPageFitOptionsBuilder
{
    private PdfPageFitOptions _options;

    internal PdfPageFitOptionsBuilder(PdfPageFitOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfPageFitOptions.Margin"/>.</summary>
    /// <param name="all">The margin kept on each side of the size, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfPageFitOptions.Margin"/> refuses the value.</exception>
    public PdfPageFitOptionsBuilder KeepMargins(double all)
    {
        _options = _options with { Margin = all };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.Scale"/> to <see cref="PdfPageFitScale.ShrinkOrGrow"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder ShrinkOrGrow()
    {
        _options = _options with { Scale = PdfPageFitScale.ShrinkOrGrow };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.Scale"/> to <see cref="PdfPageFitScale.OnlyShrink"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder OnlyShrink()
    {
        _options = _options with { Scale = PdfPageFitScale.OnlyShrink };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.Scale"/> to <see cref="PdfPageFitScale.FillPage"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder FillPage()
    {
        _options = _options with { Scale = PdfPageFitScale.FillPage };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.HorizontalAlignment"/> to <see cref="PdfHorizontalAlignment.Center"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder AlignCenter()
    {
        _options = _options with { HorizontalAlignment = PdfHorizontalAlignment.Center };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.HorizontalAlignment"/> to <see cref="PdfHorizontalAlignment.Left"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder AlignLeft()
    {
        _options = _options with { HorizontalAlignment = PdfHorizontalAlignment.Left };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.HorizontalAlignment"/> to <see cref="PdfHorizontalAlignment.Right"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder AlignRight()
    {
        _options = _options with { HorizontalAlignment = PdfHorizontalAlignment.Right };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.VerticalAlignment"/> to <see cref="PdfVerticalAlignment.Middle"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder AlignMiddle()
    {
        _options = _options with { VerticalAlignment = PdfVerticalAlignment.Middle };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.VerticalAlignment"/> to <see cref="PdfVerticalAlignment.Top"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder AlignTop()
    {
        _options = _options with { VerticalAlignment = PdfVerticalAlignment.Top };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageFitOptions.VerticalAlignment"/> to <see cref="PdfVerticalAlignment.Bottom"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageFitOptionsBuilder AlignBottom()
    {
        _options = _options with { VerticalAlignment = PdfVerticalAlignment.Bottom };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfPageFitOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfPageFitOptions Apply(PdfPageFitOptions options, Action<PdfPageFitOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfPageFitOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
