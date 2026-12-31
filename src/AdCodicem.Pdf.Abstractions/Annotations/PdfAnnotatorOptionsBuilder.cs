using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Builds a <see cref="PdfAnnotatorOptions"/> a call at a time, from its defaults (<see cref="PdfAnnotatorOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfAnnotatorOptions.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class PdfAnnotatorOptionsBuilder
{
    private PdfAnnotatorOptions _options;

    internal PdfAnnotatorOptionsBuilder(PdfAnnotatorOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfAnnotatorOptions.Conformance"/> to <see cref="PdfConformancePolicy.RefuseConformanceLoss"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotatorOptionsBuilder RefuseConformanceLoss()
    {
        _options = _options with { Conformance = PdfConformancePolicy.RefuseConformanceLoss };
        return this;
    }

    /// <summary>Sets <see cref="PdfAnnotatorOptions.Conformance"/> to <see cref="PdfConformancePolicy.RemoveBrokenClaims"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotatorOptionsBuilder RemoveBrokenClaims()
    {
        _options = _options with { Conformance = PdfConformancePolicy.RemoveBrokenClaims };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfAnnotatorOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfAnnotatorOptions Apply(PdfAnnotatorOptions options, Action<PdfAnnotatorOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfAnnotatorOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
