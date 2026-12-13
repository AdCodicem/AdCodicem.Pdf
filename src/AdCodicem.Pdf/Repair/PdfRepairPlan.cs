using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <inheritdoc cref="IPdfRepairPlan"/>
public sealed class PdfRepairPlan : IPdfRepairPlan
{
    internal PdfRepairPlan(
        PdfDocument document,
        int changeVersion,
        PdfValidationReport validation,
        IReadOnlyList<PdfRepairRemedy> remedies,
        IReadOnlyList<PdfRepairExclusion> leftAlone,
        int? signedRevision)
    {
        Document = document;
        SignedRevision = signedRevision;
        ChangeVersion = changeVersion;
        Validation = validation;
        Remedies = remedies;
        LeftAlone = leftAlone;
    }

    /// <summary>
    /// Gives <paramref name="plan"/> as the plan a <see cref="PdfRepairer"/> made, which only it applies (ADR 64): another
    /// implementation of <see cref="IPdfRepairPlan"/>, a test's substitute for instance, is refused.
    /// </summary>
    /// <param name="plan">The plan the repairer was given.</param>
    /// <param name="parameter">The name of the repairer's parameter, which the exception names.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="plan"/> is not one a <see cref="PdfRepairer"/> made.</exception>
    internal static PdfRepairPlan Of(IPdfRepairPlan plan, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(plan))] string? parameter = null)
    {
        ArgumentNullException.ThrowIfNull(plan, parameter);
        return plan as PdfRepairPlan ?? throw new ArgumentException(
            "The plan is not one PdfRepairer.Analyze made, and only such a plan can be applied.", parameter);
    }

    /// <inheritdoc/>
    public IReadOnlyList<PdfRepairRemedy> Remedies { get; }

    /// <inheritdoc/>
    public IReadOnlyList<PdfRepairExclusion> LeftAlone { get; }

    /// <inheritdoc/>
    public PdfValidationReport Validation { get; }

    /// <inheritdoc/>
    public bool IsEmpty => Remedies.Count == 0;

    /// <summary>The document the plan was made from.</summary>
    internal PdfDocument Document { get; }

    /// <summary>The document's count of changes when the plan was made, which a change since moves.</summary>
    internal int ChangeVersion { get; }

    /// <summary>
    /// The index of the newest revision whose end a signature's byte range reaches, in the history the plan was made with; null
    /// when no signature's does. A conservative repair that writes the index again keeps the chain reaching it.
    /// </summary>
    internal int? SignedRevision { get; }

    /// <inheritdoc cref="IPdfRepairPlan.Without"/>
    public PdfRepairPlan Without(PdfRepairRemedy remedy)
    {
        ArgumentNullException.ThrowIfNull(remedy);
        var found = false;

        foreach (var kept in Remedies)
        {
            found |= ReferenceEquals(kept, remedy);
        }

        if (!found)
        {
            throw new ArgumentException("The remedy is not one of this plan's: take it from the plan's Remedies.", nameof(remedy));
        }

        if (remedy.IsInevitable)
        {
            throw new ArgumentException(
                "A rebuild applies this remedy whatever the plan says: only a conservative repair can leave its finding alone.",
                nameof(remedy));
        }

        var remedies = new List<PdfRepairRemedy>(Remedies.Count);
        var leftAlone = new List<PdfRepairExclusion>(LeftAlone.Count + 1);
        leftAlone.AddRange(LeftAlone);

        foreach (var kept in Remedies)
        {
            if (ReferenceEquals(kept, remedy) || GoesWith(remedy, kept.Kind))
            {
                leftAlone.Add(new PdfRepairExclusion(kept.Finding, PdfRepairExclusionReason.RemovedByCaller, kept));
                continue;
            }

            remedies.Add(kept);
        }

        return new PdfRepairPlan(Document, ChangeVersion, Validation, remedies.AsReadOnly(), leftAlone.AsReadOnly(), SignedRevision);
    }

    IPdfRepairPlan IPdfRepairPlan.Without(PdfRepairRemedy remedy) => Without(remedy);

    /// <summary>Whether a remedy of kind <paramref name="other"/> goes when <paramref name="removed"/> is taken out.</summary>
    private static bool GoesWith(PdfRepairRemedy removed, PdfRepairRemedyKind other) => removed.Kind switch
    {
        PdfRepairRemedyKind.ReattachPage when removed.RequiresRebuild =>
            other is PdfRepairRemedyKind.RederivePageTree or PdfRepairRemedyKind.ReattachPage,
        PdfRepairRemedyKind.RebuildIndex or PdfRepairRemedyKind.RecomputeSize or PdfRepairRemedyKind.AdoptCatalog or PdfRepairRemedyKind.DeriveId =>
            other is PdfRepairRemedyKind.RebuildIndex or PdfRepairRemedyKind.RecomputeSize or PdfRepairRemedyKind.AdoptCatalog or PdfRepairRemedyKind.DeriveId,
        PdfRepairRemedyKind.RederivePageTree => other is PdfRepairRemedyKind.RederivePageTree or PdfRepairRemedyKind.ReattachPage,
        _ => false,
    };
}
