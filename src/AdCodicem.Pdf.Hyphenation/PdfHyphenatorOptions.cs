namespace AdCodicem.Pdf.Hyphenation;

/// <summary>What a <see cref="PdfHyphenator"/> knows beside the languages it ships with. Immutable, and safe to share.</summary>
public sealed record PdfHyphenatorOptions
{
    /// <summary>Gets the options a hyphenator takes when given none.</summary>
    public static PdfHyphenatorOptions Default { get; } = new();

    /// <summary>
    /// Gets the patterns the application gives; none by default. Those of a language take the place of the ones the hyphenator ships with, exceptions included, and
    /// of those of the same language before them in the list.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">One of the patterns is null.</exception>
    public IReadOnlyList<PdfHyphenationPatterns> Patterns
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Patterns));
            PdfHyphenationPatterns[] patterns = [.. value];
            field = Array.TrueForAll(patterns, given => given is not null)
                ? Array.AsReadOnly(patterns)
                : throw new ArgumentException("One of the patterns is null.", nameof(Patterns));
        }
    } = [];

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfHyphenatorOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfHyphenatorOptionsBuilder ToBuilder() => new(this);
}
