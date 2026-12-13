namespace AdCodicem.Pdf.Cli;

/// <summary>A command line the tool cannot act on; it ends the run with <see cref="ToolExitCode.Usage"/>.</summary>
internal sealed class ToolUsageException(string message) : Exception(message);
