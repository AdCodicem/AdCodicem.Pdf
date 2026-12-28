namespace AdCodicem.Pdf.Fonts;

/// <summary>A stretch of a text drawn from one face, as <see cref="IPdfFontRegistry.Resolve"/> gives it.</summary>
/// <param name="Face">The face, one of <see cref="IPdfFontRegistry.Faces"/>.</param>
/// <param name="Range">The stretch, from its start: <c>text[run.Range]</c> are its characters.</param>
/// <param name="SynthesizesBold">Whether the letters are thickened, for want of a bold face.</param>
/// <param name="SynthesizesOblique">Whether the letters are slanted, for want of a leaning face.</param>
/// <param name="IsMissing">Whether no face registered has the characters: they are drawn as the box <paramref name="Face"/> has for that.</param>
public sealed record PdfFontRun(PdfFontFace Face, Range Range, bool SynthesizesBold = false, bool SynthesizesOblique = false, bool IsMissing = false);
