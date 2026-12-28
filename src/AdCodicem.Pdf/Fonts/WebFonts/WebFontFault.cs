namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>Why a web font gives no font.</summary>
/// <param name="Kind">What stopped the decoding.</param>
/// <param name="Message">What the data has, as the end of a sentence about the font.</param>
internal sealed record WebFontFault(WebFontFaultKind Kind, string Message);
