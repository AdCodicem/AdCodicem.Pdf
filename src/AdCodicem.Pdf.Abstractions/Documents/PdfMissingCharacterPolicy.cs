namespace AdCodicem.Pdf.Documents;

/// <summary>What becomes of a character no font given has a glyph for (<see cref="PdfGenerationOptions.MissingCharacters"/>).</summary>
public enum PdfMissingCharacterPolicy
{
    /// <summary>
    /// What the font has for such a character is drawn in its place, a box in most and nothing in some, the character still found and copied, and reported
    /// (<see cref="Diagnostics.PdfDiagnosticCode.TextCodePointNotCovered"/>).
    /// </summary>
    Draw,

    /// <summary>The call that would draw it is refused, and draws nothing.</summary>
    Refuse,
}
