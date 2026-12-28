using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Fonts.Embedding;

/// <summary>What opens the programs of the faces a document draws with.</summary>
internal interface IFontProgramSource
{
    /// <summary>Opens the program of <paramref name="face"/> for one document, which keeps it until it finishes: a program serves one thread.</summary>
    /// <param name="face">A face the source gave.</param>
    /// <param name="diagnostics">Where what is wrong with the program is reported.</param>
    /// <exception cref="ArgumentException">The face is not one of the source's.</exception>
    PdfFontProgram Open(PdfFontFace face, PdfDiagnostics diagnostics);
}
