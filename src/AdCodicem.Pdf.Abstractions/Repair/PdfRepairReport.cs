using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// What a repair changed, what it left alone and why, and what was lost (ADR 62): the record to keep beside the repaired
/// file.
/// </summary>
public sealed class PdfRepairReport
{
    /// <summary>
    /// Initializes a report as a repairer gives one: a caller's test builds with it the report a substitute of
    /// <see cref="IPdfRepairer"/> returns (ADR 64). The lists are copied.
    /// </summary>
    /// <param name="mode">How the repaired file was written.</param>
    /// <param name="applied">The remedies applied, in the order of the plan.</param>
    /// <param name="leftAlone">The findings left alone, each with its reason.</param>
    /// <param name="losses">What was lost.</param>
    /// <param name="diagnostics">What the save reported, or null for nothing.</param>
    /// <param name="revision">
    /// The index of the revision a conservative repair appended, or null: always null for a rebuild.
    /// </param>
    /// <param name="bytesWritten">The number of bytes the repaired file holds.</param>
    /// <param name="skippedRuleIds">The rules the analysis left out, or null for none.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="applied"/>, <paramref name="leftAlone"/> or <paramref name="losses"/> is null, or holds a null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mode"/> is not one of <see cref="PdfRepairMode"/>, or <paramref name="revision"/> or
    /// <paramref name="bytesWritten"/> is negative.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="revision"/> is given for a rebuild, or a skipped rule is not one of the structural profile's content
    /// rules (<see cref="ValidationProfile.ContentRuleIds"/>), the only ones an analysis leaves out, or names a finding
    /// applied or left alone, so it ran.
    /// </exception>
    public PdfRepairReport(
        PdfRepairMode mode,
        IEnumerable<PdfRepairRemedy> applied,
        IEnumerable<PdfRepairExclusion> leftAlone,
        IEnumerable<PdfRepairLoss> losses,
        PdfDiagnostics? diagnostics = null,
        int? revision = null,
        long bytesWritten = 0,
        IEnumerable<PdfValidationRuleId>? skippedRuleIds = null)
        : this(
            mode,
            CopyOf(applied, nameof(applied)),
            CopyOf(leftAlone, nameof(leftAlone)),
            CopyOf(losses, nameof(losses)),
            diagnostics ?? new PdfDiagnostics(),
            Checked(mode, revision, bytesWritten),
            bytesWritten,
            SkippedOf(skippedRuleIds))
    {
        foreach (var remedy in Applied)
        {
            if (Contains(SkippedRuleIds, remedy.Finding.RuleId))
            {
                throw new ArgumentException($"The rule {remedy.Finding.RuleId} has a remedy applied, so it ran.", nameof(skippedRuleIds));
            }
        }

        foreach (var exclusion in LeftAlone)
        {
            if (Contains(SkippedRuleIds, exclusion.Finding.RuleId))
            {
                throw new ArgumentException($"The rule {exclusion.Finding.RuleId} has a finding left alone, so it ran.", nameof(skippedRuleIds));
            }
        }
    }

    internal PdfRepairReport(
        PdfRepairMode mode,
        IReadOnlyList<PdfRepairRemedy> applied,
        IReadOnlyList<PdfRepairExclusion> leftAlone,
        IReadOnlyList<PdfRepairLoss> losses,
        PdfDiagnostics diagnostics,
        int? revision,
        long bytesWritten,
        IReadOnlyList<PdfValidationRuleId> skippedRuleIds)
    {
        Mode = mode;
        Applied = applied;
        LeftAlone = leftAlone;
        Losses = losses;
        Diagnostics = diagnostics;
        Revision = revision;
        BytesWritten = bytesWritten;
        SkippedRuleIds = skippedRuleIds;
    }

    /// <summary>Gets how the repaired file was written.</summary>
    public PdfRepairMode Mode { get; }

    /// <summary>Gets the remedies applied, in the order of the plan.</summary>
    public IReadOnlyList<PdfRepairRemedy> Applied { get; }

    /// <summary>
    /// Gets the findings left alone, each with its reason: the plan's, then, in conservative mode, those whose remedy only a
    /// rebuild applies.
    /// </summary>
    public IReadOnlyList<PdfRepairExclusion> LeftAlone { get; }

    /// <summary>Gets what was lost: what the damage had already taken, and what the remedies gave up.</summary>
    /// <remarks>
    /// The references to nothing taken out are counted, not listed one by one: each
    /// <see cref="PdfRepairRemedyKind.NullReference"/> remedy is in <see cref="Applied"/> with the finding that names its
    /// reference, and a page one of them touches is named by a loss of its own, as is a page a new root gathers, the file
    /// having lost its page tree's, that draws with a reference to nothing; then one loss of
    /// <see cref="PdfRepairLossKind.Reference"/> counts the references the remedies wrote null or left out — of a dictionary,
    /// or of the array of content streams a page holds —, those to nothing an object written again held beside the one a
    /// finding names included, and, in a rebuild, another, the save's, counts those the full rewrite left out, naming the
    /// first.
    /// </remarks>
    public IReadOnlyList<PdfRepairLoss> Losses { get; }

    /// <summary>Gets what the save that wrote the repaired file reported.</summary>
    public PdfDiagnostics Diagnostics { get; }

    /// <summary>
    /// Gets the index the revision a conservative repair appended has in the repaired file's history, which every remedy
    /// landed in; null for a rebuild, which writes one revision afresh, and for a conservative repair that appended nothing.
    /// </summary>
    /// <remarks>
    /// A conservative repair that writes the index again — it applies a <see cref="PdfRepairRemedyKind.RebuildIndex"/>,
    /// <see cref="PdfRepairRemedyKind.RecomputeSize"/> or <see cref="PdfRepairRemedyKind.AdoptCatalog"/> — appends a section
    /// that lists every object and names as previous only the newest revision a signature's byte range reaches the end of,
    /// the file's own chain being what the damage broke: the repaired file's history then holds that revision and the ones
    /// before it, then the one appended; or, in a file no signature covers a revision of, the one appended alone, numbered
    /// 0. After a signed revision, the section lists only the objects that revision's own index places elsewhere or not at
    /// all, and lists free those it has in use that the damage lost, so that a validator that places a signature in the
    /// newest revision listing its dictionary still places it in the revision it signed. The bytes before it are kept,
    /// every signature's among them, and each signature goes on covering the revision it signed. Any other conservative
    /// repair appends an ordinary update, whose section names the file's newest by <c>/Prev</c>: the history is kept, and
    /// the revision appended follows the file's. A <see cref="PdfRepairRemedyKind.DeriveId"/> is one of those, the
    /// update's trailer carrying the identifier; alone, it writes the catalog again as read, so that the update lists an
    /// object.
    /// </remarks>
    public int? Revision { get; }

    /// <summary>Gets the number of bytes the repaired file holds.</summary>
    public long BytesWritten { get; }

    /// <summary>
    /// Gets the rules the analysis left out, in the profile's order: the structural profile's content rules when
    /// <see cref="PdfRepairOptions.IncludeContentRules"/> left them out, none otherwise.
    /// </summary>
    /// <remarks>
    /// A rule left out found nothing because it looked at nothing: with the content rules left out, a stream whose data does
    /// not decode is in neither <see cref="LeftAlone"/> nor <see cref="Losses"/>, and <see cref="LeavesFaults"/> does not
    /// count it.
    /// </remarks>
    public IReadOnlyList<PdfValidationRuleId> SkippedRuleIds { get; }

    /// <summary>Gets a value indicating whether the repair applied no remedy and lost nothing.</summary>
    public bool IsEmpty => Applied.Count == 0 && Losses.Count == 0;

    /// <summary>
    /// Gets a value indicating whether the repaired file still holds a fault the repair could have answered or reported as
    /// gone: a finding of <see cref="PdfValidationSeverity.Error"/> or <see cref="PdfValidationSeverity.Warning"/>
    /// severity left alone because only a rebuild applies its remedy (<see cref="PdfRepairExclusionReason.NeedsRebuild"/>),
    /// because what it reports cannot be restored (<see cref="PdfRepairExclusionReason.NotRestorable"/>), or because the
    /// caller took its remedy out (<see cref="PdfRepairExclusionReason.RemovedByCaller"/>).
    /// </summary>
    /// <remarks>
    /// Independent of <see cref="IsEmpty"/>: a conservative repair whose every remedy needs a rebuild applies nothing and
    /// loses nothing, and leaves its faults. A finding left alone as out of scope, as one whose remedy would invent content,
    /// or as informational does not count, nor does one of <see cref="PdfValidationSeverity.Information"/> severity, which
    /// reports no fault.
    /// </remarks>
    public bool LeavesFaults
    {
        get
        {
            foreach (var exclusion in LeftAlone)
            {
                if (exclusion.Finding.Severity != PdfValidationSeverity.Information &&
                    exclusion.Reason is PdfRepairExclusionReason.NeedsRebuild or PdfRepairExclusionReason.NotRestorable or PdfRepairExclusionReason.RemovedByCaller)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Copies a list a caller gives the public constructor, refusing a null element.</summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<T> CopyOf<T>(IEnumerable<T> items, string name)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(items, name);
        var copy = new List<T>(items);

        foreach (var item in copy)
        {
            ArgumentNullException.ThrowIfNull(item, name);
        }

        return copy.AsReadOnly();
    }

    /// <summary>Copies the rules a caller gives the public constructor as left out, refusing one no analysis leaves out.</summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<PdfValidationRuleId> SkippedOf(IEnumerable<PdfValidationRuleId>? skippedRuleIds)
    {
        var copy = skippedRuleIds is null ? [] : new List<PdfValidationRuleId>(skippedRuleIds);
        var content = ValidationProfile.Structural.ContentRuleIds;

        foreach (var ruleId in copy)
        {
            if (!Contains(content, ruleId))
            {
                throw new ArgumentException($"An analysis leaves out the structural profile's content rules only, not {ruleId}.", nameof(skippedRuleIds));
            }
        }

        return copy.AsReadOnly();
    }

    /// <summary>Tells whether <paramref name="ruleIds"/> holds <paramref name="ruleId"/>.</summary>
    private static bool Contains(IReadOnlyList<PdfValidationRuleId> ruleIds, PdfValidationRuleId ruleId)
    {
        foreach (var candidate in ruleIds)
        {
            if (candidate == ruleId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks the mode, the revision and the length a caller gives the public constructor, and returns the revision.</summary>
    private static int? Checked(PdfRepairMode mode, int? revision, long bytesWritten)
    {
        if (mode is < PdfRepairMode.Conservative or > PdfRepairMode.Rebuild)
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The mode is not one of PdfRepairMode.");
        }

        if (revision is { } index)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(revision));

            if (mode == PdfRepairMode.Rebuild)
            {
                throw new ArgumentException("A rebuild writes one revision afresh, and appends none.", nameof(revision));
            }
        }

        ArgumentOutOfRangeException.ThrowIfNegative(bytesWritten);
        return revision;
    }
}
