namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>What stops the decoding of a web font.</summary>
internal enum WebFontFaultKind
{
    /// <summary>The data does not follow its format.</summary>
    Malformed,

    /// <summary>The font is, or says it is, longer than the longest the caller takes.</summary>
    TooLong,

    /// <summary>The runtime cannot decompress it.</summary>
    Unsupported,
}
