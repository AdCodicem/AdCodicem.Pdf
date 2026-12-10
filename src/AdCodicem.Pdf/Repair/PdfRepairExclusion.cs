using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>A finding a repair leaves alone, and why.</summary>
public sealed class PdfRepairExclusion
{
    internal PdfRepairExclusion(PdfValidationFinding finding, PdfRepairExclusionReason reason, PdfRepairRemedy? remedy = null)
    {
        Finding = finding;
        Reason = reason;
        Remedy = remedy;
    }

    /// <summary>Gets the finding left alone.</summary>
    public PdfValidationFinding Finding { get; }

    /// <summary>Gets why it is left alone.</summary>
    public PdfRepairExclusionReason Reason { get; }

    /// <summary>
    /// Gets the remedy that would have answered the finding, when there is one — a remedy the caller removed, or one only a
    /// rebuild applies —; null when no remedy answers it.
    /// </summary>
    public PdfRepairRemedy? Remedy { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Finding.RuleId} at {Finding.Location} left alone: {Reason}";
}
