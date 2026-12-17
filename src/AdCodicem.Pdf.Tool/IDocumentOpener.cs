using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>Opens the document a verb reads.</summary>
internal interface IDocumentOpener
{
    /// <summary>Opens the file at <paramref name="path"/>, lazily, under the reader's default limits or none.</summary>
    /// <param name="path">The file, as the command line gave it.</param>
    /// <param name="allowEncrypted">Whether an encrypted file opens, for what can be read without decrypting it.</param>
    /// <param name="unbounded">Whether the file is read without the reader's guards, as <c>--no-limits</c> asks.</param>
    /// <exception cref="ToolInputException">The file is missing, cannot be read, is not a PDF, or is encrypted and not allowed.</exception>
    IPdfDocument Open(string path, bool allowEncrypted, bool unbounded);
}
