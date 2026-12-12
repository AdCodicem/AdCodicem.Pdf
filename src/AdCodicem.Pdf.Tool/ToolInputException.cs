namespace AdCodicem.Pdf.Cli;

/// <summary>An input the tool cannot read; it ends the run with <see cref="ToolExitCode.Unreadable"/>.</summary>
internal sealed class ToolInputException(string message, Exception? innerException = null) : Exception(message, innerException);
