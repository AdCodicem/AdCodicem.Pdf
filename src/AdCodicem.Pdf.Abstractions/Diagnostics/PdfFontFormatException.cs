namespace AdCodicem.Pdf.Diagnostics;

/// <summary>Thrown when what was given as a font is none the library reads, or its file no longer holds it.</summary>
/// <remarks>
/// A font that is damaged is read as far as it goes, and what is wrong with it reported under a <c>font-program.*</c> code of
/// <see cref="PdfDiagnosticCode"/>.
/// </remarks>
public sealed class PdfFontFormatException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">What the source holds in place of a font.</param>
    public PdfFontFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">What the source holds in place of a font.</param>
    /// <param name="innerException">The cause.</param>
    public PdfFontFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
