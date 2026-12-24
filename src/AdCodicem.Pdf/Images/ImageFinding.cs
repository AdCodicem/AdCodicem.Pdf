using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Images;

/// <summary>What a page made of an image could not take from its file, or took otherwise: an entry of the operation's report.</summary>
/// <param name="Frame">The frame of the file the page is made of, counted from 0; null for the file, told at the first page made of it.</param>
/// <param name="Code">The entry's code.</param>
/// <param name="Message">What happened.</param>
internal readonly record struct ImageFinding(int? Frame, PdfOperationCode Code, string Message)
{
    /// <summary>Gives what is said of the whole file, told at the first page made of it.</summary>
    public static ImageFinding OfFile(PdfOperationCode code, string message) => new() { Code = code, Message = message };
}
