namespace AdCodicem.Pdf.Documents;

/// <summary>Why a text is no <see cref="PdfPageSelection"/>, and where.</summary>
/// <param name="Position">Where the text stops being one: an index in it, counted from 0, its length where it ends too soon.</param>
/// <param name="Message">What is wrong there, in words.</param>
public sealed record PdfPageSelectionError(int Position, string Message);
