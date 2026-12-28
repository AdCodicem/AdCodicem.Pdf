namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>Ends the decoding of a web font from wherever its fault is met; <see cref="WebFontDecoder"/> catches it, and nothing outside sees it.</summary>
/// <param name="fault">The fault.</param>
#pragma warning disable CA1032, CA1064 // Never leaves the decoder, which alone makes and catches it.
internal sealed class WebFontException(WebFontFault fault) : Exception(fault.Message)
#pragma warning restore CA1032, CA1064
{
    /// <summary>Gets the fault.</summary>
    public WebFontFault Fault { get; } = fault;

    /// <summary>Makes the exception of data that does not follow its format.</summary>
    /// <param name="message">What the data has, as the end of a sentence about the font.</param>
    public static WebFontException Malformed(string message) => new(new WebFontFault(WebFontFaultKind.Malformed, message));

    /// <summary>Makes the exception of a font longer than <paramref name="maxLength"/> bytes.</summary>
    public static WebFontException TooLong(int maxLength) =>
        new(new WebFontFault(WebFontFaultKind.TooLong, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"decodes to more than {maxLength} bytes")));
}
