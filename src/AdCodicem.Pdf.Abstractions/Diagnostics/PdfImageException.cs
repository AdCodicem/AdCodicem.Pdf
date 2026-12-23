namespace AdCodicem.Pdf.Diagnostics;

/// <summary>Thrown when an image file cannot become a page.</summary>
/// <remarks>
/// Only the file's headers are read: an image whose data is damaged past them becomes a page all the same, which a viewer shows
/// as far as it decodes.
/// </remarks>
public sealed class PdfImageException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="fault">Why the file cannot become a page.</param>
    /// <param name="message">What the file holds, and what the library reads.</param>
    public PdfImageException(PdfImageFault fault, string message)
        : base(message) => Fault = fault;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="fault">Why the file cannot become a page.</param>
    /// <param name="message">What the file holds, and what the library reads.</param>
    /// <param name="innerException">The cause.</param>
    public PdfImageException(PdfImageFault fault, string message, Exception innerException)
        : base(message, innerException) => Fault = fault;

    /// <summary>Gets why the file cannot become a page.</summary>
    public PdfImageFault Fault { get; }
}
