using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Fonts.Embedding;

/// <summary>What opens the programs of the faces a document draws with.</summary>
internal interface IFontProgramSource
{
    /// <summary>Opens the program of <paramref name="face"/> for one document, which disposes of it when it finishes or fails: a program serves one thread.</summary>
    /// <param name="face">A face the source gave.</param>
    /// <exception cref="ArgumentException">The face is not one of the source's.</exception>
    /// <exception cref="PdfFontFormatException">What the face was read from no longer holds it.</exception>
    /// <exception cref="PdfLimitExceededException">What the face was read from has become longer than the guards it is read under allow.</exception>
    /// <exception cref="IOException">What the face was read from can no longer be read.</exception>
    OpenedFont Open(PdfFontFace face);
}
