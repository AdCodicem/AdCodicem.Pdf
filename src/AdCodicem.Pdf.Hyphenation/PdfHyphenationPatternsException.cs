using System.Globalization;

namespace AdCodicem.Pdf.Hyphenation;

/// <summary>Thrown when a text is not hyphenation patterns in TeX's format (<see cref="PdfHyphenationPatterns"/>).</summary>
public sealed class PdfHyphenationPatternsException : FormatException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="line">The line of the text, from 1.</param>
    /// <param name="fault">What is wrong with it, a sentence.</param>
    internal PdfHyphenationPatternsException(int line, string fault)
        : base(string.Create(CultureInfo.InvariantCulture, $"The hyphenation patterns are wrong at line {line}: {fault}")) => Line = line;

    /// <summary>Gets the line of the text that is wrong, from 1.</summary>
    public int Line { get; }
}
