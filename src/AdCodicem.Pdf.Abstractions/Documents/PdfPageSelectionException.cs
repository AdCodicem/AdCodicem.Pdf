using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>Thrown when a text is no <see cref="PdfPageSelection"/> (<see cref="PdfPageSelection.Parse"/>).</summary>
public sealed class PdfPageSelectionException : FormatException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="error">What is wrong with the text, and where.</param>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
    public PdfPageSelectionException(PdfPageSelectionError error)
        : base(string.Create(CultureInfo.InvariantCulture, $"The page selection is wrong at position {(error ?? throw new ArgumentNullException(nameof(error))).Position}: {error.Message}")) =>
        Error = error;

    /// <summary>Gets what is wrong with the text, and where.</summary>
    public PdfPageSelectionError Error { get; }
}
