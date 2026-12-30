using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Repairs documents under the options it was built with (ADR 62): <see cref="Analyze"/> plans the remedies, each justified
/// by a finding of the structural profile; <see cref="Apply(IPdfRepairPlan, Stream, IProgress{PdfProgress}?, CancellationToken)"/>
/// writes the repaired file and reports what changed and what was lost.
/// </summary>
/// <remarks>
/// A repairer holds no state beyond its options, so one instance serves any number of threads and can be registered as a
/// singleton. A <see cref="PdfDocument"/>, on the other hand, belongs to one thread at a time, its repair included.
/// </remarks>
public sealed class PdfRepairer : IPdfRepairer
{
    /// <summary>
    /// The objects of their own, and the object streams, whose dropping is reported one loss each; the rest are counted in one
    /// loss. Not a guard (ADR 34): it bounds what the report lists, never what the repair reads or drops, every object dropped
    /// counted.
    /// </summary>
    private const int UnproducedReported = 16;

    /// <summary>Initializes a repairer.</summary>
    /// <param name="options">How to apply a plan; <see cref="PdfRepairOptions.Default"/> when null.</param>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfRepairer(PdfRepairOptions? options = null) => Options = options ?? PdfRepairOptions.Default;

    /// <summary>Initializes a repairer with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how to apply a plan, from <see cref="PdfRepairOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfRepairer(Action<PdfRepairOptionsBuilder> configure)
        : this(PdfRepairOptionsBuilder.Apply(PdfRepairOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfRepairOptions Options { get; }

    /// <summary>Plans the repair of <paramref name="document"/>, and writes nothing.</summary>
    /// <param name="document">
    /// A document the caller opened, and keeps, with no edit pending: it is left open, and its change set is not touched.
    /// </param>
    /// <param name="progress">
    /// Where the analysis reports how far it has gone, or null: the validation's stages
    /// (<see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index, then <see cref="PdfProgressStage.Validating"/>), then
    /// <see cref="PdfProgressStage.Enumerating"/> while it reads the revision history and the signatures. It is called on the
    /// analysis's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the analysis, checked as the validation, the history and the signatures check theirs.
    /// </param>
    /// <returns>
    /// The plan: each finding of <see cref="ValidationProfile.Structural"/> given one remedy, or the reason it is left alone.
    /// A document with nothing to repair gives a plan with no remedy. The remedies do not depend on <see cref="Options"/> —
    /// a conservative repair leaves alone, and reports, those only a rebuild applies —, but in a plan made under
    /// <see cref="PdfRepairMode.Rebuild"/> those the full rewrite applies whatever the plan says are marked
    /// <see cref="PdfRepairRemedy.IsInevitable"/>, and <see cref="PdfRepairPlan.Without"/> refuses them.
    /// </returns>
    /// <remarks>
    /// The document is validated as <see cref="PdfValidator.Validate"/> validates it, within its reader's limits: what a guard
    /// leaves unread is not planned for, as it is not validated. The content rules run as
    /// <see cref="PdfRepairOptions.IncludeContentRules"/> says, which changes what the plan leaves alone, never how it answers
    /// a finding it keeps. A canceled analysis leaves the document as usable as a canceled validation does.
    /// <para>
    /// A document whose change set holds edits is refused: the repair's save would write them, and the plan would no longer
    /// be the whole of what the repair changes. Save the edits, open the file saved, and repair that.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one a <see cref="PdfReader"/> opened.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document's change set holds edits not yet saved; or a save or a validation runs on the document.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// A read reached one of the reader's limits, and the document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfRepairPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        AnalyzeUnder(PdfDocument.Of(document), new OperationMonitor(progress, cancellationToken), Options.Mode, Options.IncludeContentRules);

    /// <summary>Applies <paramref name="plan"/>, writing the repaired file into <paramref name="output"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document unchanged since.</param>
    /// <param name="output">The stream to write to, from where it stands; it is left open.</param>
    /// <param name="progress">
    /// Where the repair reports how far it has gone, or null: <see cref="PdfProgressStage.Repairing"/>, one unit a remedy, then
    /// the save's stages (<see cref="PdfDocument.Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </param>
    /// <param name="cancellationToken">Cancels the repair, checked before each remedy and wherever the save checks.</param>
    /// <returns>What the repair changed, what it left alone and why, and what was lost.</returns>
    /// <remarks>
    /// <para>
    /// <see cref="PdfRepairMode.Conservative"/> writes the document's file byte for byte, then the remedies as one
    /// incremental update; a plan with nothing it applies writes the file as it is. <see cref="PdfRepairMode.Rebuild"/> writes
    /// the document anew. Only the plan's remedies are applied: a change no finding justifies is not made.
    /// </para>
    /// <para>
    /// The remedies are recorded in the document's change set for the time of the save and taken back after it, whether it
    /// succeeds, fails or is canceled: the document is left as it was, and the plan can be applied again. A failure or a
    /// cancellation leaves what was written in <paramref name="output"/>, for the caller to discard. What was lost is read
    /// from the document before anything is written, so that a file written always comes with its report.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="plan"/> is not one <see cref="Analyze"/> made, or <paramref name="output"/> does not write.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The plan's document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The plan's document changed since the plan was made; or a save or a validation runs on it; or the repair is a rebuild,
    /// and the caller took out of the plan a remedy the full rewrite applies whatever the plan says, which only a plan made
    /// under <see cref="PdfRepairMode.Conservative"/> lets go (<see cref="PdfRepairRemedy.IsInevitable"/>).
    /// </exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed and the repair is a rebuild, or a conservative repair whose remedies a signature's permissions
    /// forbid, and <see cref="PdfRepairOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted, which the library cannot write back yet.</exception>
    /// <exception cref="PdfWriteException">The save cannot write the repaired document, as the save says.</exception>
    /// <exception cref="IOException">The output failed, or the file the document reads changed since it was read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfRepairReport Apply(IPdfRepairPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }

        return ApplyUnder(PdfRepairPlan.Of(plan), new OperationMonitor(progress, cancellationToken), (document, options, monitor) => document.SaveUnder(output, options, monitor));
    }

    /// <summary>Applies <paramref name="plan"/>, writing the repaired file at <paramref name="path"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document unchanged since.</param>
    /// <param name="path">
    /// The file to write: written into a temporary file beside it, then moved into place, so that a failure or a cancellation
    /// leaves it as it was. It must not be the file the document reads, which the document holds open until it is disposed:
    /// <see cref="IPdfDocument.Save(string, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> refuses it, as it
    /// says. Write the repaired file beside it, and move it into place once the document is disposed.
    /// </param>
    /// <param name="progress">Where the repair reports how far it has gone, or null, as for a stream.</param>
    /// <param name="cancellationToken">Cancels the repair.</param>
    /// <returns>What the repair changed, what it left alone and why, and what was lost.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> or <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="plan"/> is not one <see cref="Analyze"/> made, or <paramref name="path"/> is empty, names the file the
    /// plan's document reads as <see cref="IPdfDocument.Save(string, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>
    /// tells it, or names no file a file can be written beside.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The plan's document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The plan's document changed since the plan was made; or a save or a validation runs on it; or the repair is a rebuild,
    /// and the caller took out of the plan a remedy the full rewrite applies whatever the plan says, which only a plan made
    /// under <see cref="PdfRepairMode.Conservative"/> lets go (<see cref="PdfRepairRemedy.IsInevitable"/>).
    /// </exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed and the repair would invalidate a signature, and
    /// <see cref="PdfRepairOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted, which the library cannot write back yet.</exception>
    /// <exception cref="PdfWriteException">The save cannot write the repaired document, as the save says.</exception>
    /// <exception cref="IOException">The file could not be written, or the file the document reads changed since it was read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfRepairReport Apply(IPdfRepairPlan plan, string path, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return ApplyUnder(PdfRepairPlan.Of(plan), new OperationMonitor(progress, cancellationToken), (document, options, monitor) => document.SaveUnder(path, options, monitor));
    }

    IPdfRepairPlan IPdfRepairer.Analyze(IPdfDocument document, IProgress<PdfProgress>? progress, CancellationToken cancellationToken) =>
        Analyze(document, progress, cancellationToken);

    internal static PdfRepairPlan AnalyzeUnder(
        PdfDocument document, OperationMonitor monitor, PdfRepairMode mode = PdfRepairMode.Conservative, bool includeContentRules = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.ThrowIfDisposed();

        if (document.Changes is { IsEmpty: false })
        {
            throw new InvalidOperationException(
                "The document has edits not yet saved, which the repair's save would write unjustified: save them, open the file saved, and repair that.");
        }

        var rebuild = mode == PdfRepairMode.Rebuild;
        var version = document.ChangeVersion;
        var validation = new PdfValidator(new PdfValidatorOptions { Profile = ValidationProfile.Structural, IncludeContentRules = includeContentRules })
            .ValidateUnder(document, monitor);

        // Each operation counts its checks on from where the one before stopped, so that a test cancels at each in turn.
        monitor.CountOn(document.Reader.LastOperationChecks);
        var history = document.GetRevisionsUnder(monitor);
        monitor.CountOn(document.Reader.LastOperationChecks);
        var signed = NewestSignedRevision(history, document.GetSignaturesUnder(monitor));
        var remedies = new List<PdfRepairRemedy>();
        var leftAlone = new List<PdfRepairExclusion>();

        foreach (var finding in validation.Findings)
        {
            if (!RemedyCatalog.TryGetRemedy(finding.RuleId, out var kind, out var reason))
            {
                leftAlone.Add(new PdfRepairExclusion(finding, reason));
                continue;
            }

            if (kind == PdfRepairRemedyKind.AdoptCatalog && !document.Reader.HasCatalog)
            {
                // No catalog to adopt: the trailer's /Root leads to no dictionary of the catalog's type or that gives /Pages —
                // nothing, a page, any other dictionary —, and the reader's search, which would have set /Root to one, found
                // none. Nothing a structural change brings back: reported as lost, the repair leaving its fault.
                leftAlone.Add(new PdfRepairExclusion(finding, PdfRepairExclusionReason.NotRestorable));
                continue;
            }

            if (kind == PdfRepairRemedyKind.NullReference && LostItsRoot(document, finding))
            {
                // The catalog's /Pages names nothing: the tree is derived again under a new root, not nulled away. The pages it
                // gathers were out of the analysis's reach, so their own damage is not in the plan: a rebuild mends it.
                remedies.Add(new PdfRepairRemedy(
                    PdfRepairRemedyKind.RederivePageTree,
                    finding,
                    RevisionOf(document, history, finding),
                    "Gathers the pages the file holds under a new page tree root, the catalog's being lost, and nulls the catalog's other references to nothing.",
                    "The page tree's shape: every page becomes a kid of the new root, in the order of the file.",
                    requiresRebuild: true));
                continue;
            }

            var revision = RevisionOf(document, history, finding);

            // An index fault written in the bytes of a revision a signature covers is the signer's: the update's index must name
            // that revision for the signature to go on covering it, and so cannot put the fault right.
            var signedFault = RewritesIndex(kind) && finding.Location.Position is not null && revision <= signed;
            remedies.Add(new PdfRepairRemedy(kind, finding, revision, RemedyCatalog.Describe(kind), RemedyCatalog.LossOf(kind), signedFault, rebuild));
        }

        PlanPastTheCap(validation, remedies, signed, rebuild);
        RederiveWhatTheIndexLost(document, validation, remedies);
        LeaveOrphansOfASoundTree(remedies, leftAlone);
        return new PdfRepairPlan(document, version, validation, remedies.AsReadOnly(), leftAlone.AsReadOnly(), signed);
    }

    /// <summary>
    /// Plans each remedy that acts on the whole document that a rule the validation counted asks for, where none of the
    /// findings it kept did, as <see cref="PdfRepairPlan.Validation"/> says (#832).
    /// </summary>
    /// <remarks>
    /// A remedy of the kind already planned, one only a rebuild applies included, stands for the count: the index's is one
    /// act whichever finding asks for it, and the page tree's that requires a rebuild gathers the pages under a new root, which
    /// a conservative derivation beside it would contradict.
    /// </remarks>
    private static void PlanPastTheCap(PdfValidationReport validation, List<PdfRepairRemedy> remedies, int? signed, bool rebuild)
    {
        foreach (var rule in ValidationProfile.Structural.Rules)
        {
            if (!validation.Contains(rule.Id) || !RemedyCatalog.TryGetRemedy(rule.Id, out var kind, out _) ||
                !RemedyCatalog.ActsOnWholeDocument(kind) || Contains(remedies, kind))
            {
                continue;
            }

            var finding = new PdfValidationFinding(
                rule.Id,
                rule.Severity,
                default,
                "The validation counted findings of this rule past the findings it keeps: the remedy acts on the whole document, whichever objects they concern.");
            var signedFault = RewritesIndex(kind) && signed is not null;
            remedies.Add(new PdfRepairRemedy(
                kind, finding, RemedyCatalog.Describe(kind), RemedyCatalog.LossOf(kind), requiresRebuild: signedFault, isInevitable: rebuild && RemedyCatalog.RebuildApplies(kind)));
        }
    }

    /// <summary>
    /// Plans the page tree derived again where the index lost part of it — its root, a node, or a node's array of kids — and
    /// the orphan rule found pages nothing reaches beside it, which may be the pages that part listed (#865): no finding of the
    /// tree's own rules says so, the walk judging nothing below what the index lost. The first orphan's finding justifies it,
    /// and the remedy attaches the page it names with the others; where every orphan lies past the cap of findings, a finding
    /// made from the rule's count does. Beside a lost root, the pages are gathered under a new root, which only a rebuild does.
    /// </summary>
    private static void RederiveWhatTheIndexLost(PdfDocument document, PdfValidationReport validation, List<PdfRepairRemedy> remedies)
    {
        if (!validation.PageTreeLostToIndex || !validation.Contains(PdfValidationRuleId.PageTreePageOrphaned) ||
            Contains(remedies, PdfRepairRemedyKind.RederivePageTree))
        {
            return;
        }

        var at = 0;

        while (at < remedies.Count && remedies[at].Kind != PdfRepairRemedyKind.ReattachPage)
        {
            at++;
        }

        var finding = at < remedies.Count
            ? remedies[at].Finding
            : new PdfValidationFinding(
                PdfValidationRuleId.PageTreePageOrphaned,
                PdfValidationSeverity.Information,
                default,
                "The validation counted findings of this rule past the findings it keeps, beside a page tree part of which the index lost: the remedy acts on the whole tree, whichever pages they concern.");
        var lostRoot = RootLost(document);
        var remedy = new PdfRepairRemedy(
            PdfRepairRemedyKind.RederivePageTree,
            finding,
            at < remedies.Count ? remedies[at].Revision : null,
            lostRoot
                ? "Gathers the pages the file holds under a new page tree root, the index having lost the catalog's, and nulls the catalog's other references to nothing."
                : "Derives the page tree again, a node of which the index lost, and attaches at its end the pages nothing in it reaches, this one among them.",
            lostRoot
                ? "The page tree's shape: every page becomes a kid of the new root, in the order of the file."
                : RemedyCatalog.LossOf(PdfRepairRemedyKind.RederivePageTree),
            requiresRebuild: lostRoot);

        if (at < remedies.Count)
        {
            remedies[at] = remedy;
        }
        else
        {
            remedies.Add(remedy);
        }
    }

    /// <summary>Whether the catalog's <c>/Pages</c> names nothing the document can read: the page tree's root is lost.</summary>
    private static bool RootLost(PdfDocument document) =>
        document.Catalog?.GetRaw(PdfName.Pages) is PdfReference pages && ReferenceNulling.Dangles(document, pages);

    /// <summary>
    /// Whether a remedy of <paramref name="kind"/> asks a conservative update to write the index again. Not
    /// <see cref="PdfRepairRemedyKind.DeriveId"/>: every update's trailer writes <c>/ID</c>, which the rules judge in the
    /// trailer the reader reads with, so that an ordinary update answers its finding and keeps the history (#826).
    /// </summary>
    private static bool RewritesIndex(PdfRepairRemedyKind kind) =>
        kind is PdfRepairRemedyKind.RebuildIndex or PdfRepairRemedyKind.RecomputeSize or PdfRepairRemedyKind.AdoptCatalog;

    /// <summary>
    /// The index of the newest revision of <paramref name="history"/> at whose end a signature's byte range stops — from the
    /// end of its <c>%%EOF</c> to the end of the white space after it, as <see cref="PdfSignatureCoverage.WholeRevision"/>
    /// places one —, or null when none does. Unlike <see cref="PdfSignatureInfo.Coverage"/>, it places a byte range against a
    /// history read from a rebuilt index too, whose ends the rebuild's scan found: a damaged update after a signed revision
    /// rebuilds the index, and the signed revision is still the one to keep in the chain.
    /// </summary>
    private static int? NewestSignedRevision(PdfRevisionHistory history, IReadOnlyList<PdfSignatureInfo> signatures)
    {
        int? newest = null;

        foreach (var signature in signatures)
        {
            var ranges = signature.ByteRange;

            // A range read from the file: pairs of non-negative integers, all of them kept, whose last ends where no long
            // overflows.
            if (ranges.Count < 2 || ranges.Count % 2 != 0 || ranges.Count != signature.ByteRangeCount ||
                ranges[^2] < 0 || ranges[^1] < 0 || ranges[^1] > long.MaxValue - ranges[^2])
            {
                continue;
            }

            var covered = ranges[^2] + ranges[^1];

            foreach (var revision in history.Revisions)
            {
                if (revision.End is { } end && covered <= end && covered >= (revision.MarkerEnd ?? end) && !(revision.Index <= newest))
                {
                    newest = revision.Index;
                }
            }
        }

        return newest;
    }

    /// <summary>
    /// Where the section of the revision <paramref name="signed"/> names starts, counted from the header, for a conservative
    /// repair's index to name as its <c>/Prev</c>; −1 for none. The section where the reader found it; in a history read from a
    /// rebuilt index, which records where a table's trailer lies, the offset the revision's own <c>startxref</c> gives, past
    /// the header's: a <c>startxref</c> of 0, as broken writers give, names the header, which no section starts at, and a
    /// <c>/Prev</c> naming it would leave the file written to be rebuilt again.
    /// </summary>
    private static long SignedSection(PdfDocument document, PdfRevisionHistory history, int? signed)
    {
        if (signed is not { } index || index >= history.Revisions.Count)
        {
            return -1;
        }

        var revision = history.Revisions[index];

        if (!history.IsReliable)
        {
            return revision.StartXRef is { } named && named > 0 ? named : -1;
        }

        return revision.Sections is [{ Kind: not PdfXRefSectionKind.Missing } newest, ..] ? newest.Offset - document.Reader.HeaderOffset : -1;
    }

    /// <summary>
    /// Opens the view of the signed revision <paramref name="signed"/>, its chain read from the section at
    /// <paramref name="previous"/> that the repair's index names by <c>/Prev</c> — not from the <c>startxref</c> its tail
    /// holds, which a rebuilt history may not have named —, so that its index is the one a reader following that
    /// <c>/Prev</c> reads.
    /// </summary>
    private static PdfDocument OpenChain(PdfDocument document, PdfRevision signed, long previous, OperationMonitor monitor) =>
        document.OpenRevision(signed.End!.Value, previous, monitor);

    /// <summary>
    /// Whether the view's chain read a section — a table or a stream — where it was opened from, which names it: not found a
    /// few bytes off (<see cref="XRefSectionState.Relocated"/>), nor missing.
    /// </summary>
    private static bool StartsASection(PdfDocument chain) =>
        chain.Reader.Structure.Sections is [{ State: XRefSectionState.Read }, ..];

    /// <summary>
    /// Whether <paramref name="finding"/> is the catalog's, a dictionary, and its <c>/Pages</c> names nothing the file holds.
    /// A catalog written as a stream keeps its finding's own remedy, which nulls the reference: the tree is not gathered under
    /// an object that is not the catalog's shape.
    /// </summary>
    private static bool LostItsRoot(PdfDocument document, PdfValidationFinding finding) =>
        finding.Location.Object is { } holder &&
        document.Trailer.GetRaw(PdfName.Root) is PdfReference catalog && catalog.Id.Number == holder.Number &&
        document.GetObject(catalog.Id) is PdfDictionary dictionary &&
        dictionary.GetRaw(PdfName.Pages) is PdfReference pages && ReferenceNulling.Dangles(document, pages);

    /// <summary>
    /// Leaves alone the pages nothing reaches when the page tree itself is sound — no remedy derives it again —: a page an
    /// update took out of the tree stays defined in the file, and attaching it again would bring back what the author
    /// removed. An orphan is attached again only beside a tree the damage broke, whose pages it may be (the maintainer's
    /// decision of 2026-12-10).
    /// </summary>
    /// <remarks>
    /// Beside a lost root, an orphan is one of the pages the new root gathers, which only a rebuild does: its remedy requires
    /// one too.
    /// </remarks>
    private static void LeaveOrphansOfASoundTree(List<PdfRepairRemedy> remedies, List<PdfRepairExclusion> leftAlone)
    {
        foreach (var remedy in remedies)
        {
            if (remedy.Kind == PdfRepairRemedyKind.RederivePageTree)
            {
                if (remedy.RequiresRebuild)
                {
                    GatheredByARebuild(remedies);
                }

                return;
            }
        }

        for (var index = remedies.Count - 1; index >= 0; index--)
        {
            if (remedies[index].Kind == PdfRepairRemedyKind.ReattachPage)
            {
                leftAlone.Add(new PdfRepairExclusion(remedies[index].Finding, PdfRepairExclusionReason.Informational));
                remedies.RemoveAt(index);
            }
        }
    }

    /// <summary>Marks each orphan's remedy as one only a rebuild applies, its page being gathered under a new root.</summary>
    private static void GatheredByARebuild(List<PdfRepairRemedy> remedies)
    {
        for (var index = 0; index < remedies.Count; index++)
        {
            if (remedies[index] is { Kind: PdfRepairRemedyKind.ReattachPage, RequiresRebuild: false } orphan)
            {
                remedies[index] = new PdfRepairRemedy(orphan.Kind, orphan.Finding, orphan.Revision, orphan.Description, orphan.LossDescription, requiresRebuild: true);
            }
        }
    }

    internal PdfRepairReport ApplyUnder(
        PdfRepairPlan plan, OperationMonitor monitor, Func<PdfDocument, PdfSaveOptions, OperationMonitor, PdfSaveResult> save)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var document = plan.Document;
        document.ThrowIfDisposed();

        if (plan.ChangeVersion != document.ChangeVersion)
        {
            throw new InvalidOperationException(
                "The document changed since the plan was made: analyze it again, so that the plan is the whole of what the repair changes.");
        }

        var mode = Options.Mode;
        var conservative = mode == PdfRepairMode.Conservative;

        if (!conservative)
        {
            RefuseWhatARebuildCannotLeaveOut(plan);
        }

        // What was lost is read from the document as the file holds it, before the remedies and before anything is written: a
        // read that fails, or a cancellation, then leaves the output untouched rather than written without its report.
        var losses = LossAccounting.Before(document, plan, !conservative, ref monitor);
        var applied = new List<PdfRepairRemedy>(plan.Remedies.Count);
        var leftAlone = new List<PdfRepairExclusion>(plan.LeftAlone);
        var rewriteIndex = false;
        var nulled = 0;
        var treeLosses = new List<PdfRepairLoss>();
        List<(PdfObjectId Id, long? Position, int Stream)> unproduced;
        var mark = document.MarkChanges();
        PdfDocument? chain = null;
        PdfSaveResult result;
        int? revision;

        try
        {
            monitor.Start(PdfProgressStage.Repairing, plan.Remedies.Count);
            var done = 0;

            foreach (var remedy in plan.Remedies)
            {
                monitor.Check();
                monitor.Advance(done++);

                if (conservative && remedy.RequiresRebuild)
                {
                    leftAlone.Add(new PdfRepairExclusion(remedy.Finding, PdfRepairExclusionReason.NeedsRebuild, remedy));
                    continue;
                }

                if (conservative)
                {
                    rewriteIndex |= Prepare(document, remedy, losses, ref nulled);
                }

                applied.Add(remedy);
            }

            monitor.End(done);
            _ = PageTreeRepair.Apply(document, applied, Removed(plan), OrphansPastTheCap(plan.Validation), treeLosses, ref nulled, ref monitor);

            if (!conservative)
            {
                // The full rewrite writes an array's reference to nothing as one to a null object, which the array of content
                // streams a page lists, streams only, cannot hold (#840): those are left out first, once the page tree took
                // what it reads of the pages — the version the change set holds is the one changed.
                LeaveOutOfContents(document, applied, losses, ref nulled, ref monitor);
            }

            // The pages whose finding the validation counted past its cap, which no remedy names (#859).
            ReferenceNulling.LeaveOutPastTheCap(document, losses, !conservative, ref nulled, ref monitor);

            var history = conservative ? document.GetRevisionsUnder(monitor) : null;
            var options = new PdfSaveOptions
            {
                Mode = conservative ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
                Signatures = Options.AllowInvalidatingSignatures ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
                DocumentId = Options.DocumentId,
                RewriteIndex = conservative && rewriteIndex,
                LeaveStreamLengths = true,
            };

            var revisions = history?.Revisions.Count ?? 0;

            if (options.RewriteIndex)
            {
                var previous = SignedSection(document, history!, plan.SignedRevision);
                chain = previous < 0 ? null : OpenChain(document, history!.Revisions[plan.SignedRevision!.Value], previous, monitor);

                // No section starts where the signed revision's startxref says: a /Prev naming it would leave the file written
                // to be rebuilt again (#807).
                if (chain is not null && !StartsASection(chain))
                {
                    chain.Dispose();
                    chain = null;
                    previous = -1;
                }

                // The section lists only what differs from the signed revision's index, unless that index had to be rebuilt.
                options = options with { RewriteIndexPrevious = previous, RewriteIndexBase = chain is { WasRepaired: false } ? chain.Reader : null };
            }

            // What the signed revision holds stays as it is: its rows where its view could be read, else its bytes.
            var stranded = new Stranded();
            unproduced = Contains(applied, PdfRepairRemedyKind.RebuildIndex)
                ? Unproduced(document, applied, new SignedPart(chain?.Reader.Index, chain is null ? SignedEnd(history, plan.SignedRevision) : 0), stranded, ref monitor)
                : [];

            if (conservative)
            {
                // What the reader produced of an object stream it could read only in part is written again as an object of its
                // own, read from the file as the save comes to it: a row naming the broken stream would send every other reader
                // into data the reader itself read only in part, which one decodes otherwise — qpdf's header of garbage numbers
                // (#856). A stream whose members a signed revision places stays named by its rows: its fault is left to a rebuild.
                LeaveToTheSignedRevision(applied, leftAlone, stranded.LeftToSigned);

                // The index written again drops each object the reader could not produce: defined as null in the update, every
                // reference to it reads as the null it read as, and no index brings its broken row back (#821) — but for a
                // member of a stream left to the signed revision, whose rows stay as the file has them, the stream's fault with
                // them.
                unproduced = Outside(unproduced, stranded.LeftToSigned);

                foreach (var (id, _, _) in unproduced)
                {
                    document.SetObject(id, PdfNull.Instance);
                }

                // Where no remedy still applied asks for the index, the update writes none of its own, and no member of a broken
                // stream again, whose rows stay as the file has them: a repair that applies nothing writes nothing (#863).
                rewriteIndex = AsksForTheIndex(applied);
                options = options with { RewriteIndex = rewriteIndex };

                if (rewriteIndex && stranded.Members.Count > 0)
                {
                    document.RestateObjects(stranded.Numbers());
                }

                Carry(document, applied, leftAlone, rewriteIndex);
            }

            result = save(document, options, monitor);

            // A rewritten index starts the history again, after the signed revision it names if it names one.
            revision = conservative && result.ObjectsWritten > 0 || options.RewriteIndex
                ? !options.RewriteIndex ? revisions : options.RewriteIndexPrevious < 0 ? 0 : plan.SignedRevision!.Value + 1
                : null;
        }
        finally
        {
            chain?.Dispose();
            document.RestoreChanges(mark);
        }

        var lost = losses.After(document, applied, nulled, result.Diagnostics);
        lost.AddRange(treeLosses);
        ReportUnproduced(unproduced, lost);

        return new PdfRepairReport(
            mode,
            applied.AsReadOnly(),
            leftAlone.AsReadOnly(),
            lost.AsReadOnly(),
            result.Diagnostics,
            revision,
            result.BytesWritten,
            plan.Validation.SkippedRuleIds);
    }

    /// <summary>The objects of <paramref name="unproduced"/> no stream of <paramref name="streams"/> holds.</summary>
    private static List<(PdfObjectId Id, long? Position, int Stream)> Outside(
        List<(PdfObjectId Id, long? Position, int Stream)> unproduced, HashSet<int> streams)
    {
        if (streams.Count == 0)
        {
            return unproduced;
        }

        var kept = new List<(PdfObjectId Id, long? Position, int Stream)>(unproduced.Count);

        foreach (var entry in unproduced)
        {
            if (!streams.Contains(entry.Stream))
            {
                kept.Add(entry);
            }
        }

        return kept;
    }

    /// <summary>Whether one of <paramref name="applied"/> asks a conservative update to write the index again.</summary>
    private static bool AsksForTheIndex(List<PdfRepairRemedy> applied)
    {
        foreach (var remedy in applied)
        {
            if (remedy.Kind is PdfRepairRemedyKind.RebuildIndex or PdfRepairRemedyKind.RecomputeSize or PdfRepairRemedyKind.AdoptCatalog)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(List<PdfRepairRemedy> remedies, PdfRepairRemedyKind kind)
    {
        foreach (var remedy in remedies)
        {
            if (remedy.Kind == kind)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the validation may have counted orphaned pages past its cap of findings, which then have no remedy each: it
    /// found some, and kept fewer findings than it counted. The tree repair then finds them itself (#820).
    /// </summary>
    private static bool OrphansPastTheCap(PdfValidationReport validation) =>
        validation.SuppressedCount > 0 && validation.Contains(PdfValidationRuleId.PageTreePageOrphaned);

    /// <summary>The pages whose <see cref="PdfRepairRemedyKind.ReattachPage"/> the caller took out of the plan, which stay where they are.</summary>
    private static HashSet<int> Removed(PdfRepairPlan plan)
    {
        var removed = new HashSet<int>(SeededComparer.Instance);

        foreach (var exclusion in plan.LeftAlone)
        {
            if (exclusion is { Reason: PdfRepairExclusionReason.RemovedByCaller, Remedy: { Kind: PdfRepairRemedyKind.ReattachPage, Object: { } id } })
            {
                _ = removed.Add(id.Number);
            }
        }

        return removed;
    }

    /// <summary>
    /// The objects the index holds in use that the reader could not produce, each with where the index places it: those the
    /// applied index remedies' findings name, and the members of the object streams they name, read to be told; and every
    /// other the reader already found it could not produce, whose finding may lie past the validation's cap. One a guard left
    /// unknown is not among them, nor one a remedy writes. The members of those object streams the reader did produce go to
    /// <paramref name="stranded"/>, but for those a signed revision gives, whose streams it counts instead.
    /// </summary>
    private static List<(PdfObjectId Id, long? Position, int Stream)> Unproduced(
        PdfDocument document, List<PdfRepairRemedy> applied, SignedPart signed, Stranded stranded, ref OperationMonitor monitor)
    {
        var named = new HashSet<int>(SeededComparer.Instance);
        var streams = new HashSet<int>(SeededComparer.Instance);

        foreach (var remedy in applied)
        {
            if (remedy is { Kind: PdfRepairRemedyKind.RebuildIndex, Object: { } id })
            {
                _ = remedy.Finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken ? streams.Add(id.Number) : named.Add(id.Number);
            }
        }

        var found = new List<(PdfObjectId Id, long? Position, int Stream)>();
        var index = document.Reader.Index;
        Look(document, index, named, streams, signed, found, stranded, ref monitor);

        // The rows of the file's own chain that the index the reader reads with lost.
        if (document.Reader.ChainIndex is { } chain && !ReferenceEquals(chain, index))
        {
            Look(document, chain, named, streams, signed, found, stranded, ref monitor, skipped: index);
        }

        return found;
    }

    /// <summary>
    /// Adds to <paramref name="found"/> the objects <paramref name="index"/> holds in use, and <paramref name="skipped"/> does
    /// not, that the reader could not produce — but those whose row is the one a revision a signature covers gives them,
    /// which an update that nulled them would change under the signature: their findings are left to a rebuild. Where the
    /// signed revision's view could not be read, its bytes stand for its rows: an object the file holds before its end is
    /// left as it is. A member of one of <paramref name="streams"/> the reader produced goes to <paramref name="stranded"/>
    /// instead, under the same exception, which counts the stream of a member it leaves; a member a guard cut stays where its
    /// row places it, as one a guard left out of the index does.
    /// </summary>
    private static void Look(
        PdfDocument document, PdfXRefTable index, HashSet<int> named, HashSet<int> streams, SignedPart signed,
        List<(PdfObjectId Id, long? Position, int Stream)> found, Stranded stranded, ref OperationMonitor monitor, PdfXRefTable? skipped = null)
    {
        foreach (var number in index.CopyNumbers())
        {
            monitor.Check();

            if (!index.TryGet(number, out var entry) || entry.Kind == XRefEntryKind.Free ||
                (skipped is not null && skipped.TryGet(number, out var listed) && listed.Kind != XRefEntryKind.Free) ||
                document.Changes?.Holds(number) == true)
            {
                continue;
            }

            var regular = entry.Kind == XRefEntryKind.Regular;
            var id = new PdfObjectId(number, regular ? entry.Generation : 0);

            var broken = !regular && streams.Contains(entry.ObjectStreamNumber);

            if (named.Contains(number) || broken)
            {
                _ = document.GetObject(id);
            }

            var presence = document.Reader.GetPresence(number);

            // A member a guard cut is the guard's as much as one it left out of the index: written again, the update would hold
            // the value the guard truncated, where the limit lifted reads it whole. It stays where its row places it (#862).
            if (presence != ObjectPresence.Unproduced && !(broken && presence == ObjectPresence.Defined && !document.Reader.IsCutAtLimit(number)))
            {
                continue;
            }

            // Where the file holds the object: at its offset, or where its object stream lies, counted from the file's start
            // as a revision's end is, an index's offsets being counted from the header, at most a long's greatest.
            var stream = regular ? -1 : entry.ObjectStreamNumber;
            long? position = regular ? document.Reader.PositionOf(entry)
                : index.TryGet(stream, out var holder) && holder.Kind == XRefEntryKind.Regular ? document.Reader.PositionOf(holder) : null;

            if (signed.Index is { } kept
                ? kept.TryGet(number, out var row) && row with { FoundByReader = entry.FoundByReader } == entry
                : position < signed.End)
            {
                if (broken)
                {
                    _ = stranded.LeftToSigned.Add(stream);
                }

                continue;
            }

            if (presence == ObjectPresence.Defined)
            {
                stranded.Members.Add(number);
                continue;
            }

            found.Add((id, regular ? position : null, stream));
        }
    }

    /// <summary>
    /// The members of the object streams a repair could read only in part that the reader produced, by number — the update reads
    /// each from the file as it writes it again, holding no copy (#856) —, and the streams a member of which a signed revision
    /// places, whose rows the update must leave naming them.
    /// </summary>
    private sealed class Stranded
    {
        public List<int> Members { get; } = [];

        public HashSet<int> LeftToSigned { get; } = new(SeededComparer.Instance);

        /// <summary>
        /// The members ordered by number: each met once, the chain's pass reading none the index's holds in use.
        /// </summary>
        public int[] Numbers()
        {
            Members.Sort();
            return [.. Members];
        }
    }

    /// <summary>
    /// Leaves to a rebuild each applied <see cref="PdfRepairRemedyKind.RebuildIndex"/> of an object stream the repair could read
    /// only in part whose members a signed revision places: their rows stay the signed revision's, naming the stream, which
    /// the update cannot put right (#856).
    /// </summary>
    private static void LeaveToTheSignedRevision(List<PdfRepairRemedy> applied, List<PdfRepairExclusion> leftAlone, HashSet<int> streams)
    {
        for (var index = applied.Count - 1; index >= 0 && streams.Count > 0; index--)
        {
            if (applied[index] is { Kind: PdfRepairRemedyKind.RebuildIndex, Object: { } id } remedy &&
                remedy.Finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken && streams.Contains(id.Number))
            {
                leftAlone.Add(new PdfRepairExclusion(remedy.Finding, PdfRepairExclusionReason.NeedsRebuild, remedy));
                applied.RemoveAt(index);
            }
        }
    }

    /// <summary>
    /// What a conservative update must leave as the newest signed revision has it: the rows of its index, where its view could be
    /// read; else the bytes before <paramref name="End"/>.
    /// </summary>
    private readonly record struct SignedPart(PdfXRefTable? Index, long End);

    /// <summary>Where the revision <paramref name="signed"/> names ends, which a conservative update must leave as it is; 0 for none.</summary>
    private static long SignedEnd(PdfRevisionHistory? history, int? signed) =>
        history is not null && signed is { } index && index < history.Revisions.Count && history.Revisions[index].End is { } end ? end : 0;

    /// <summary>
    /// Reports the objects the repair dropped (#821): one loss an object stream, which counts its members dropped, and one an
    /// object of its own; past <see cref="UnproducedReported"/> of either, one loss counts the rest, so that a file of many
    /// broken objects gives a few losses, not one an object.
    /// </summary>
    private static void ReportUnproduced(List<(PdfObjectId Id, long? Position, int Stream)> unproduced, List<PdfRepairLoss> losses)
    {
        var members = new Dictionary<int, (int Count, PdfObjectId First)>(SeededComparer.Instance);
        var streams = new List<int>();
        var objects = 0;
        long? firstPast = null;

        foreach (var (id, position, stream) in unproduced)
        {
            if (stream >= 0)
            {
                if (members.TryGetValue(stream, out var held))
                {
                    members[stream] = (held.Count + 1, held.First);
                }
                else
                {
                    members.Add(stream, (1, id));
                    streams.Add(stream);
                }

                continue;
            }

            if (++objects <= UnproducedReported)
            {
                losses.Add(new PdfRepairLoss(
                    PdfRepairLossKind.ObjectContent,
                    Invariant($"Object {id.Number} {id.Generation}, which the index holds in use, could not be read: the repair dropped it, and every reference to it reads as null."),
                    position));
            }
            else if (objects == UnproducedReported + 1)
            {
                firstPast = position;
            }
        }

        if (objects > UnproducedReported)
        {
            losses.Add(new PdfRepairLoss(
                PdfRepairLossKind.ObjectContent,
                Invariant($"{objects - UnproducedReported} more objects, which the index holds in use, could not be read: the repair dropped them, and every reference to them reads as null."),
                firstPast));
        }

        var others = 0L;

        for (var at = 0; at < streams.Count; at++)
        {
            if (at < UnproducedReported)
            {
                var (count, first) = members[streams[at]];
                losses.Add(new PdfRepairLoss(
                    PdfRepairLossKind.ObjectContent,
                    count == 1
                        ? Invariant($"Object {first.Number} {first.Generation}, which the index places in object stream {streams[at]}, could not be read: the repair dropped it, and every reference to it reads as null.")
                        : Invariant($"{count} objects the index places in object stream {streams[at]}, the first object {first.Number} {first.Generation}, could not be read: the repair dropped them, and every reference to them reads as null.")));
            }
            else
            {
                others += members[streams[at]].Count;
            }
        }

        if (streams.Count > UnproducedReported)
        {
            losses.Add(new PdfRepairLoss(
                PdfRepairLossKind.ObjectContent,
                Invariant($"{others} objects the index places in {streams.Count - UnproducedReported} more object streams could not be read: the repair dropped them, and every reference to them reads as null.")));
        }
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    /// <summary>
    /// Gives a revision to a <see cref="PdfRepairRemedyKind.DeriveId"/> that no other remedy writes one for: the remedy asks
    /// for a revision, whose trailer writes <c>/ID</c>, and an update whose change set is empty writes none. The catalog is
    /// written again as read, so that the revision's section lists an object — a classic table that lists none is a fault of
    /// its own — and names the file's newest section by <c>/Prev</c>, the history kept (#826). Where the trailer's
    /// <c>/Root</c> names no catalog the reader can produce — its remedy, which writes the index again, left to a rebuild
    /// because a signed revision holds the fault —, the remedy is left to a rebuild too, the update having nothing to carry
    /// it in.
    /// </summary>
    private static void Carry(PdfDocument document, List<PdfRepairRemedy> applied, List<PdfRepairExclusion> leftAlone, bool rewriteIndex)
    {
        if (rewriteIndex || document.Changes is { IsEmpty: false } || !Contains(applied, PdfRepairRemedyKind.DeriveId))
        {
            return;
        }

        if (document.Trailer.GetRaw(PdfName.Root) is PdfReference root && document.GetObject(root.Id) is PdfDictionary catalog)
        {
            document.SetObject(root.Id, catalog);
            return;
        }

        for (var index = applied.Count - 1; index >= 0; index--)
        {
            if (applied[index].Kind == PdfRepairRemedyKind.DeriveId)
            {
                leftAlone.Add(new PdfRepairExclusion(applied[index].Finding, PdfRepairExclusionReason.NeedsRebuild, applied[index]));
                applied.RemoveAt(index);
            }
        }
    }

    /// <summary>
    /// Refuses, for a rebuild, a plan whose caller took out a remedy the full rewrite applies whatever the plan says: one a
    /// conservative repairer planned, where <see cref="PdfRepairPlan.Without"/> lets it go.
    /// </summary>
    private static void RefuseWhatARebuildCannotLeaveOut(PdfRepairPlan plan)
    {
        foreach (var exclusion in plan.LeftAlone)
        {
            if (exclusion is { Reason: PdfRepairExclusionReason.RemovedByCaller, Remedy: { } removed } && RemedyCatalog.RebuildApplies(removed.Kind))
            {
                throw new InvalidOperationException(
                    $"The plan leaves out at the caller's request a remedy a rebuild applies whatever the plan says ({removed.Kind}): analyze the document with this repairer, whose plan keeps it, or repair conservatively.");
            }
        }
    }

    /// <summary>
    /// Records in the change set, for a rebuild, each object a <see cref="PdfRepairRemedyKind.NullReference"/> remedy names
    /// whose array of content streams — its <c>/Contents</c>, or itself, a page's <c>/Contents</c> naming it (#848) — holds
    /// references to nothing, with them left out.
    /// </summary>
    private static void LeaveOutOfContents(
        PdfDocument document, List<PdfRepairRemedy> applied, LossAccounting losses, ref int nulled, ref OperationMonitor monitor)
    {
        foreach (var remedy in applied)
        {
            monitor.Check();

            if (remedy is not { Kind: PdfRepairRemedyKind.NullReference, Object: { } holder })
            {
                continue;
            }

            var value = document.GetObject(holder);
            PdfObject? written = value is PdfArray contents && losses.IsContentArray(holder.Number)
                ? ReferenceNulling.LeaveOutOfContentArray(document, contents, ref nulled)
                : ReferenceNulling.LeaveOutOfContents(document, value, ref nulled);

            if (written is not null)
            {
                document.SetObject(holder, written);
            }
        }
    }

    /// <summary>
    /// Records in the change set what a conservative update must write for <paramref name="remedy"/>: the object it rewrites,
    /// as the reader read it. Returns whether the remedy asks the update to write the index again.
    /// </summary>
    private static bool Prepare(PdfDocument document, PdfRepairRemedy remedy, LossAccounting losses, ref int nulled)
    {
        switch (remedy.Kind)
        {
            case PdfRepairRemedyKind.RecomputeStreamLength:
            case PdfRepairRemedyKind.ReconstructObject:
                // The object written again as read: the writer gives a stream the length of its data.
                if (remedy.Object is { } id && document.Changes?.TryGet(id.Number, out _) != true)
                {
                    document.SetObject(id, document.GetObject(id));
                }

                return false;

            case PdfRepairRemedyKind.NullReference:
                // The object written again without the references that name nothing it can read; the version already in the
                // change set — another remedy's — is the one nulled.
                if (remedy.Object is null)
                {
                    // A finding on the trailer: its /Info, the one entry a document keeps without it, removed where it dangles.
                    if (document.Trailer.GetRaw(PdfName.Info) is PdfReference info && ReferenceNulling.Dangles(document, info))
                    {
                        document.RemoveInfo();
                        nulled++;
                    }
                }
                else if (remedy.Object is { } holder)
                {
                    var value = document.Changes?.TryGet(holder.Number, out var change) == true && change.Value is { } changed
                        ? changed
                        : document.GetObject(holder);
                    // An array of content streams stored as an object of its own has its references to nothing left out (#848).
                    var nulledValue = value is PdfArray contents && losses.IsContentArray(holder.Number)
                        ? ReferenceNulling.LeaveOutOfContentArray(document, contents, ref nulled) ?? value
                        : ReferenceNulling.Null(document, value, ref nulled);

                    // An object whose value is a reference to an object the file holds is not the remedy's: nothing to null.
                    if (nulledValue is not PdfReference &&
                        (!ReferenceEquals(nulledValue, value) || document.Changes?.TryGet(holder.Number, out _) != true))
                    {
                        document.SetObject(holder, nulledValue);
                    }
                }

                return false;

            case PdfRepairRemedyKind.RebuildIndex:
            case PdfRepairRemedyKind.RecomputeSize:
            case PdfRepairRemedyKind.AdoptCatalog:
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// The revision whose bytes hold what <paramref name="finding"/> locates: its offset, or where the index places its object;
    /// null when it locates neither, or a place past every revision's known end.
    /// </summary>
    private static int? RevisionOf(PdfDocument document, PdfRevisionHistory history, PdfValidationFinding finding)
    {
        var position = finding.Location.Position;

        if (position is null && finding.Location.Object is { } id && document.Reader.Index.TryGet(id.Number, out var entry))
        {
            // An object of an object stream lies where its stream does.
            if (entry.Kind == XRefEntryKind.Compressed && document.Reader.Index.TryGet(entry.ObjectStreamNumber, out var holder))
            {
                entry = holder;
            }

            if (entry.Kind == XRefEntryKind.Regular)
            {
                position = entry.Offset;
            }
        }

        if (position is not { } offset)
        {
            return null;
        }

        foreach (var revision in history.Revisions)
        {
            if (revision.End is { } end && offset < end)
            {
                return revision.Index;
            }
        }

        return null;
    }
}
