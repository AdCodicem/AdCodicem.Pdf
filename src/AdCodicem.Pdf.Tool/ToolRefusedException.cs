namespace AdCodicem.Pdf.Cli;

/// <summary>What the caller's own options refuse; it ends the run with <see cref="ToolExitCode.Refused"/>.</summary>
internal sealed class ToolRefusedException(string message, Exception? innerException = null) : Exception(message, innerException)
{
    /// <summary>Gets the option that lets it through, said on a line of its own; null where the message says it, or none does.</summary>
    public string? Remedy { get; init; }
}
