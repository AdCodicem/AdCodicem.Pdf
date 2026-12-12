namespace AdCodicem.Pdf.Cli;

/// <summary>An output the tool cannot write; it ends the run with <see cref="ToolExitCode.OutputFailed"/>.</summary>
internal sealed class ToolOutputException(string message, Exception? innerException = null) : Exception(message, innerException);
