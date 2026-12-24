using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>Saves a document a verb edited, what stops the save turned into the exit code's exception.</summary>
internal static class DocumentSaver
{
    /// <summary>Saves <paramref name="document"/>, read from <paramref name="input"/>, where <paramref name="file"/> says.</summary>
    /// <exception cref="ToolOutputException">The file cannot be written.</exception>
    /// <exception cref="ToolInputException">An incremental update cannot number an object of its own.</exception>
    public static PdfSaveResult Save(IPdfDocument document, OutputFile file, PdfSaveOptions options, string input, CancellationToken cancellationToken)
    {
        try
        {
            return document.Save(file.WritePath, options, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PdfWriteException)
        {
            throw new ToolOutputException($"{file.Output}: {exception.WithoutParameter()}", exception);
        }
        // An update that must number an object of its own where the input names the last number there is: a full rewrite
        // numbers the objects again. The tool saves from no callback, so no other save or read can be running.
        catch (InvalidOperationException exception)
        {
            throw new ToolInputException($"{input}: {exception.Message} Save without --incremental, which numbers the objects again.", exception);
        }
    }
}
