namespace AdCodicem.Pdf.Cli;

/// <summary>What the caller's own options refuse; it ends the run with <see cref="ToolExitCode.Refused"/>.</summary>
internal sealed class ToolRefusedException(string message, Exception? innerException = null) : Exception(message, innerException);
