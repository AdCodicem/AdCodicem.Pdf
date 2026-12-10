using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// What a repair of a document will change, and what it will leave alone: every finding of the structural profile given
/// one remedy, or the reason it is left alone (ADR 62). Made by <see cref="IPdfRepairer.Analyze"/>; nothing is written until
/// <see cref="IPdfRepairer"/> applies it.
/// </summary>
/// <remarks>
/// A plan is immutable. <see cref="Without"/> narrows it into a new plan; nothing adds a remedy or changes one, so the plan
/// is the whole of what applying it may change. A plan applies to the document it was made from, as it stood then: a change
/// made to the document afterwards — <see cref="PdfDocument.SetObject"/>, <see cref="PdfDocument.AddObject"/>,
/// <see cref="PdfDocument.RemoveObject"/>, <see cref="PdfDocument.SetInfo"/> — makes the plan stale.
/// </remarks>
public sealed class PdfRepairPlan
{
    internal PdfRepairPlan(
        PdfDocument document,
        int changeVersion,
        PdfValidationReport validation,
        IReadOnlyList<PdfRepairRemedy> remedies,
        IReadOnlyList<PdfRepairExclusion> leftAlone)
    {
        Document = document;
        ChangeVersion = changeVersion;
        Validation = validation;
        Remedies = remedies;
        LeftAlone = leftAlone;
    }

    /// <summary>Gets the remedies the plan will apply, in the order of the findings that justify them.</summary>
    public IReadOnlyList<PdfRepairRemedy> Remedies { get; }

    /// <summary>Gets the findings the plan leaves alone, each with its reason, in the order the validation gave them.</summary>
    public IReadOnlyList<PdfRepairExclusion> LeftAlone { get; }

    /// <summary>
    /// Gets the validation of the structural profile the plan was made from. Its findings past
    /// <see cref="PdfValidatorOptions.FindingCapacity"/> are counted in <see cref="PdfValidationReport.SuppressedCount"/>,
    /// not listed; a remedy that acts on the whole document — the index, the page tree — repairs those too.
    /// </summary>
    public PdfValidationReport Validation { get; }

    /// <summary>Gets a value indicating whether the plan holds no remedy: applying it conservatively changes nothing.</summary>
    public bool IsEmpty => Remedies.Count == 0;

    /// <summary>The document the plan was made from.</summary>
    internal PdfDocument Document { get; }

    /// <summary>The document's count of changes when the plan was made, which a change since moves.</summary>
    internal int ChangeVersion { get; }

    /// <summary>Gives a plan without <paramref name="remedy"/>, whose finding it leaves alone at the caller's request.</summary>
    /// <param name="remedy">One of <see cref="Remedies"/>.</param>
    /// <returns>A new plan; this one is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="remedy"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="remedy"/> is not one of this plan's remedies.</exception>
    public PdfRepairPlan Without(PdfRepairRemedy remedy)
    {
        ArgumentNullException.ThrowIfNull(remedy);
        var remedies = new List<PdfRepairRemedy>(Remedies.Count);
        var found = false;

        foreach (var kept in Remedies)
        {
            if (ReferenceEquals(kept, remedy))
            {
                found = true;
                continue;
            }

            remedies.Add(kept);
        }

        if (!found)
        {
            throw new ArgumentException("The remedy is not one of this plan's: take it from the plan's Remedies.", nameof(remedy));
        }

        var leftAlone = new List<PdfRepairExclusion>(LeftAlone.Count + 1);
        leftAlone.AddRange(LeftAlone);
        leftAlone.Add(new PdfRepairExclusion(remedy.Finding, PdfRepairExclusionReason.RemovedByCaller, remedy));
        return new PdfRepairPlan(Document, ChangeVersion, Validation, remedies.AsReadOnly(), leftAlone.AsReadOnly());
    }
}
