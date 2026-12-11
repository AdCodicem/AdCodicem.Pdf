using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Repairs documents under the options it was built with (ADR 62): <see cref="Analyze"/> plans the remedies, each justified
/// by a finding of the structural profile; <see cref="Apply(PdfRepairPlan, Stream, IProgress{PdfProgress}?, CancellationToken)"/>
/// writes the repaired file and reports what changed and what was lost.
/// </summary>
/// <remarks>
/// A repairer holds no state beyond its options, so one instance serves any number of threads and can be registered as a
/// singleton. A <see cref="PdfDocument"/>, on the other hand, belongs to one thread at a time, its repair included.
/// </remarks>
public sealed class PdfRepairer : IPdfRepairer
{
    /// <summary>Initializes a repairer.</summary>
    /// <param name="options">How to apply a plan; <see cref="PdfRepairOptions.Default"/> when null.</param>
    public PdfRepairer(PdfRepairOptions? options = null) => Options = options ?? PdfRepairOptions.Default;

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
    /// leaves unread is not planned for, as it is not validated. A canceled analysis leaves the document as usable as a
    /// canceled validation does.
    /// <para>
    /// A document whose change set holds edits is refused: the repair's save would write them, and the plan would no longer
    /// be the whole of what the repair changes. Save the edits, open the file saved, and repair that.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document's change set holds edits not yet saved; or a save or a validation runs on the document.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// A read reached one of the reader's limits, and the document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfRepairPlan Analyze(PdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        AnalyzeUnder(document, new OperationMonitor(progress, cancellationToken), Options.Mode);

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
    /// <exception cref="ArgumentException"><paramref name="output"/> does not write.</exception>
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
    public PdfRepairReport Apply(PdfRepairPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }

        return ApplyUnder(plan, new OperationMonitor(progress, cancellationToken), (document, options, monitor) => document.SaveUnder(output, options, monitor));
    }

    /// <summary>Applies <paramref name="plan"/>, writing the repaired file at <paramref name="path"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document unchanged since.</param>
    /// <param name="path">
    /// The file to write: written into a temporary file beside it, then moved into place, so that a failure or a cancellation
    /// leaves it as it was. It may be the file the document reads.
    /// </param>
    /// <param name="progress">Where the repair reports how far it has gone, or null, as for a stream.</param>
    /// <param name="cancellationToken">Cancels the repair.</param>
    /// <returns>What the repair changed, what it left alone and why, and what was lost.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> or <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or names no file a file can be written beside.</exception>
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
    public PdfRepairReport Apply(PdfRepairPlan plan, string path, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return ApplyUnder(plan, new OperationMonitor(progress, cancellationToken), (document, options, monitor) => document.SaveUnder(path, options, monitor));
    }

    internal static PdfRepairPlan AnalyzeUnder(PdfDocument document, OperationMonitor monitor, PdfRepairMode mode = PdfRepairMode.Conservative)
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
        var validation = new PdfValidator(new PdfValidatorOptions { Profile = ValidationProfile.Structural })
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

        LeaveOrphansOfASoundTree(remedies, leftAlone);
        return new PdfRepairPlan(document, version, validation, remedies.AsReadOnly(), leftAlone.AsReadOnly(), signed);
    }

    /// <summary>Whether a remedy of <paramref name="kind"/> asks a conservative update to write the index again.</summary>
    private static bool RewritesIndex(PdfRepairRemedyKind kind) =>
        kind is PdfRepairRemedyKind.RebuildIndex or PdfRepairRemedyKind.RecomputeSize or PdfRepairRemedyKind.AdoptCatalog or PdfRepairRemedyKind.DeriveId;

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
                    rewriteIndex |= Prepare(document, remedy, ref nulled);
                }

                applied.Add(remedy);
            }

            monitor.End(done);
            _ = PageTreeRepair.Apply(document, applied, ref nulled, ref monitor);
            var options = new PdfSaveOptions
            {
                Mode = conservative ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
                AllowInvalidatingSignatures = Options.AllowInvalidatingSignatures,
                DocumentId = Options.DocumentId,
                RewriteIndex = conservative && rewriteIndex,
            };

            var history = conservative ? document.GetRevisionsUnder(monitor) : null;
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

        return new PdfRepairReport(
            mode,
            applied.AsReadOnly(),
            leftAlone.AsReadOnly(),
            losses.After(document, applied, nulled, result.Diagnostics).AsReadOnly(),
            result.Diagnostics,
            revision,
            result.BytesWritten);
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
    /// Records in the change set what a conservative update must write for <paramref name="remedy"/>: the object it rewrites,
    /// as the reader read it. Returns whether the remedy asks the update to write the index again.
    /// </summary>
    private static bool Prepare(PdfDocument document, PdfRepairRemedy remedy, ref int nulled)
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
                        document.SetInfo(null);
                        nulled++;
                    }
                }
                else if (remedy.Object is { } holder)
                {
                    var value = document.Changes?.TryGet(holder.Number, out var change) == true && change.Value is { } changed
                        ? changed
                        : document.GetObject(holder);
                    var nulledValue = ReferenceNulling.Null(document, value, ref nulled);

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
            case PdfRepairRemedyKind.DeriveId:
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
