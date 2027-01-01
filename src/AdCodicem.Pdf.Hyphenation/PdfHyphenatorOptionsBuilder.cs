using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Hyphenation;

/// <summary>
/// Builds a <see cref="PdfHyphenatorOptions"/> a call at a time, from its defaults (<see cref="PdfHyphenatorOptions.CreateBuilder"/>) or from an instance
/// (<see cref="PdfHyphenatorOptions.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class PdfHyphenatorOptionsBuilder
{
    private PdfHyphenatorOptions _options;

    internal PdfHyphenatorOptionsBuilder(PdfHyphenatorOptions options) => _options = options;

    /// <summary>Adds the patterns of a language to <see cref="PdfHyphenatorOptions.Patterns"/>: they take the place of those the hyphenator ships with, and of those added for it before.</summary>
    /// <param name="language">The BCP 47 tag of the language, such as <c>sv</c>.</param>
    /// <param name="patterns">The patterns, in TeX's format (<see cref="PdfHyphenationPatterns"/>).</param>
    /// <param name="minimumBefore">The fewest letters a word keeps before a cut, 1 or more.</param>
    /// <param name="minimumAfter">The fewest letters a word keeps after a cut, 1 or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> or <paramref name="patterns"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minimumBefore"/> or <paramref name="minimumAfter"/> is below 1.</exception>
    /// <exception cref="AdCodicem.ValueObjects.ValueObjectException"><paramref name="language"/> is no BCP 47 tag.</exception>
    /// <exception cref="PdfHyphenationPatternsException"><paramref name="patterns"/> is not in TeX's format.</exception>
    public PdfHyphenatorOptionsBuilder AddPatterns(string language, string patterns, int minimumBefore = 2, int minimumAfter = 2)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(patterns);
        _options = _options with { Patterns = [.. _options.Patterns, new PdfHyphenationPatterns(PdfLanguage.Create(language), patterns, minimumBefore, minimumAfter)] };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfHyphenatorOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfHyphenatorOptions Apply(
        PdfHyphenatorOptions options, Action<PdfHyphenatorOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfHyphenatorOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
