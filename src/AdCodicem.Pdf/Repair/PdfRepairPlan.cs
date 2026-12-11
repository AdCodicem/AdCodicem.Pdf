using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// What a repair of a document will change, and what it will leave alone: every finding of the structural profile the
/// validation kept given one remedy, or the reason it is left alone, and the remedies that act on the whole document asked
/// for by findings it counted past its cap (ADR 62, <see cref="Validation"/>). Made by <see cref="IPdfRepairer.Analyze"/>; nothing is written until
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

    /// <summary>Gets the remedies the plan will apply, in the order of the findings that justify them (<see cref="Validation"/>).</summary>
    public IReadOnlyList<PdfRepairRemedy> Remedies { get; }

    /// <summary>Gets the findings the plan leaves alone, each with its reason, in the order the validation gave them.</summary>
    public IReadOnlyList<PdfRepairExclusion> LeftAlone { get; }

    /// <summary>
    /// Gets the validation of the structural profile the plan was made from. Its findings past
    /// <see cref="PdfValidatorOptions.FindingCapacity"/> are counted in <see cref="PdfValidationReport.SuppressedCount"/>,
    /// not listed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A remedy that acts on the whole document — <see cref="PdfRepairRemedyKind.RebuildIndex"/>,
    /// <see cref="PdfRepairRemedyKind.RederivePageTree"/> — is planned from the rules the validation counted
    /// (<see cref="PdfValidationReport.Contains"/>), whether it kept their findings or not: where it kept none of a rule that
    /// asks for one, the remedy names a finding of that rule made from the count, which locates nothing and is not among the
    /// validation's findings. Such a remedy repairs the findings past the cap too: the index written again drops every
    /// object the reader found it could not produce, and the page tree derived again attaches every page nothing reaches,
    /// those the validation counted past its cap included, but for one whose remedy the caller took out. A remedy planned
    /// from a count comes after those the kept findings justify. In a document a signature covers a revision of, the index
    /// written again from a count requires a rebuild (<see cref="PdfRepairRemedy.RequiresRebuild"/>): no finding places the
    /// faults it answers, which may lie in the signed revision, whose section an update's index must go on naming.
    /// </para>
    /// <para>
    /// A remedy for one object — a reference nulled, a stream's length, an object reconstructed — needs its finding: one
    /// past the cap is not planned, and is left to a repair of the repaired document, analyzed again, which a
    /// <see cref="PdfValidationReport.SuppressedCount"/> above zero signals. A reference to nothing in the array of content
    /// streams of a page the tree reaches is the exception (#859): where the validation counted references to nothing past
    /// its cap, the repair leaves it out of the array whatever the plan says — in the edit another remedy records, in both
    /// modes, or in the object a rebuild writes again — and reports the page's content lost; one whose finding the
    /// validation kept is left to the plan's remedy, or to the caller who took it out.
    /// </para>
    /// </remarks>
    public PdfValidationReport Validation { get; }

    /// <summary>Gets a value indicating whether the plan holds no remedy: applying it conservatively changes nothing.</summary>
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

    /// <summary>Gives a plan without <paramref name="remedy"/>, whose finding it leaves alone at the caller's request.</summary>
    /// <remarks>
    /// Some remedies act on the whole document, and are taken out together, each reported as left alone at the caller's
    /// request, so that the plan stays the whole of what applying it changes:
    /// <list type="bullet">
    /// <item><description>
    /// <see cref="PdfRepairRemedyKind.RebuildIndex"/>, <see cref="PdfRepairRemedyKind.RecomputeSize"/>,
    /// <see cref="PdfRepairRemedyKind.AdoptCatalog"/> and <see cref="PdfRepairRemedyKind.DeriveId"/>, which are one act: the
    /// index and its trailer written again. Without one, the others go too.
    /// </description></item>
    /// <item><description>
    /// <see cref="PdfRepairRemedyKind.RederivePageTree"/>, which derives the whole tree again: without one, every other goes
    /// too, and every <see cref="PdfRepairRemedyKind.ReattachPage"/>, since a page is attached again only beside a tree derived
    /// again. A <see cref="PdfRepairRemedyKind.ReattachPage"/> taken out alone leaves only its page where it was — but where
    /// the page tree's root is lost, whose new root gathers every page the file holds (the remedies then
    /// <see cref="PdfRepairRemedy.RequiresRebuild"/>), it takes the tree's remedies out with it.
    /// </description></item>
    /// </list>
    /// <para>
    /// In a plan a <see cref="PdfRepairMode.Rebuild"/> repairer made, only the page tree's remedies can be taken out: the full
    /// rewrite applies every other whatever the plan says, and each is marked <see cref="PdfRepairRemedy.IsInevitable"/>.
    /// </para>
    /// </remarks>
    /// <param name="remedy">One of <see cref="Remedies"/>.</param>
    /// <returns>A new plan; this one is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="remedy"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="remedy"/> is not one of this plan's remedies, or is one the plan's repair applies whatever the plan says
    /// (<see cref="PdfRepairRemedy.IsInevitable"/>).
    /// </exception>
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
