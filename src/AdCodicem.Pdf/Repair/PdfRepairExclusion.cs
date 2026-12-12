using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>A finding a repair leaves alone, and why.</summary>
public sealed class PdfRepairExclusion
{
    /// <summary>
    /// Initializes a finding left alone, as a plan or a report lists one: a caller's test builds with it the result a
    /// substitute of <see cref="IPdfRepairer"/> returns (ADR 64).
    /// </summary>
    /// <param name="finding">The finding left alone.</param>
    /// <param name="reason">Why it is left alone.</param>
    /// <param name="remedy">The remedy that would have answered it, or null when none does.</param>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reason"/> is not one of <see cref="PdfRepairExclusionReason"/>.</exception>
    public PdfRepairExclusion(PdfValidationFinding finding, PdfRepairExclusionReason reason, PdfRepairRemedy? remedy = null)
    {
        ArgumentNullException.ThrowIfNull(finding);

        if (reason is < PdfRepairExclusionReason.OutOfScope or > PdfRepairExclusionReason.RemovedByCaller)
        {
            throw new ArgumentOutOfRangeException(nameof(reason), reason, "The reason is not one of PdfRepairExclusionReason.");
        }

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
