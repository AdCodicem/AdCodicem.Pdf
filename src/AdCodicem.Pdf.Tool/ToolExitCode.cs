namespace AdCodicem.Pdf.Cli;

/// <summary>
/// What <c>adpdf</c> answers the shell: one table for every verb (M06), which a later verb uses and never gives a second
/// meaning. The values are the documented exit codes and never change.
/// </summary>
internal enum ToolExitCode
{
    /// <summary>The verb did what it was asked, and found nothing at error severity.</summary>
    Success = 0,

    /// <summary>The verb ran, and the document holds findings at error severity, or a repair left one.</summary>
    Findings = 1,

    /// <summary>The command line is wrong: an unknown verb or option, a missing argument, a value out of its set.</summary>
    Usage = 2,

    /// <summary>The input could not be read: missing, not a PDF the reader can open, or encrypted.</summary>
    Unreadable = 3,

    /// <summary>
    /// The library refused the operation by policy: an edit or a repair that would void a signature, unless allowed, or an edit
    /// that would break the conformance the document claims; or an image that must be encoded otherwise, against the caller's word.
    /// </summary>
    Refused = 4,

    /// <summary>Nothing failed, and a verdict waits for a person, for missing material or for a check that could not run.</summary>
    Undecided = 5,

    /// <summary>Done at a lower level than asked, as the caller allowed.</summary>
    Degraded = 6,

    /// <summary>The input was read, and the output could not be written.</summary>
    OutputFailed = 7,
}
