using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Builds a <see cref="PdfTextBlockOptions"/> a call at a time, from its defaults (<see cref="PdfTextBlockOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfTextBlockOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfTextBlockOptionsBuilder
{
    private PdfTextBlockOptions _options;

    internal PdfTextBlockOptionsBuilder(PdfTextBlockOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfTextBlockOptions.Alignment"/> to <see cref="PdfTextAlignment.Left"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextBlockOptionsBuilder AlignLeft()
    {
        _options = _options with { Alignment = PdfTextAlignment.Left };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextBlockOptions.Alignment"/> to <see cref="PdfTextAlignment.Center"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextBlockOptionsBuilder AlignCenter()
    {
        _options = _options with { Alignment = PdfTextAlignment.Center };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextBlockOptions.Alignment"/> to <see cref="PdfTextAlignment.Right"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextBlockOptionsBuilder AlignRight()
    {
        _options = _options with { Alignment = PdfTextAlignment.Right };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextBlockOptions.LineSpacing"/>.</summary>
    /// <param name="multiple">The distance from a line to the next, as a multiple of the text's size.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfTextBlockOptions.LineSpacing"/> refuses the value.</exception>
    public PdfTextBlockOptionsBuilder SpaceLinesBy(double multiple)
    {
        _options = _options with { LineSpacing = multiple };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfTextBlockOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfTextBlockOptions Apply(PdfTextBlockOptions options, Action<PdfTextBlockOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfTextBlockOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
