namespace AdCodicem.Pdf.Content;

/// <summary>How the letters of a text are painted (<see cref="PdfTextStyle.Painting"/>).</summary>
public enum PdfTextPainting
{
    /// <summary>Filled with the text's color.</summary>
    Filled,

    /// <summary>Their outlines alone, in the text's color, a thirtieth of its size wide.</summary>
    Outlined,

    /// <summary>Not painted, and still found and copied, as the text laid under a scan is.</summary>
    Invisible,
}
