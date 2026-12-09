using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The write guard (M04 slice 9): an incremental update is refused where the revision it writes breaks a permission one of
/// the document's signatures declares, as <see cref="PdfDocument.ClassifyChanges"/> would classify the file written — by the
/// same classifier, no second one.
/// </summary>
/// <remarks>
/// <para>
/// Before the save starts, each signature that closes a revision has the changes already made after it classified
/// (<see cref="Before"/>, <see cref="PdfDocument.ClassifyChanges"/>'s result, kept for the next call). Once the update has built
/// its revision whole, and before it writes a byte, the file followed by that revision is read as the file the update leaves
/// (<see cref="UpdatedSource"/>), and each signature's changes are classified again, the signed revision set against the new
/// newest one (<see cref="Judge"/>). A permission a change breaks there that the same object did not already break before
/// the update is the update's: an earlier update's change is never held against it, whether the edits touch its object or
/// not. The revision judged is the one written, the objects the update writes of its own included — the metadata a plan
/// brings in step —, and whether a metadata change stands alone is judged over every revision after the signature, as the
/// classification of the file written judges it.
/// </para>
/// <para>
/// Only an update with edits is judged: an empty change set is never refused, a version raised alone included. A signature
/// the classification cannot judge — an encrypted document, a history not reliable, a coverage undecidable — refuses
/// nothing, since an update moves no signed byte, and <see cref="PdfDocument.ClassifyChanges"/> says why it was not judged; nor
/// does a file whose history read with the revision is not the one read before plus that revision.
/// </para>
/// </remarks>
internal static class SignatureGuard
{
    /// <summary>
    /// Classifies, before an update with edits, the changes already made after each signature that closes a revision: what the
    /// update's judgment is set against; null where there is nothing to judge — no edit, an encrypted document, no signature
    /// the classification can judge.
    /// </summary>
    /// <param name="document">The document to update.</param>
    /// <param name="monitor">The operation's token and reporter.</param>
    public static Baseline? Before(PdfDocument document, ref OperationMonitor monitor)
    {
        if (document.Changes is not { IsEmpty: false } || document.IsEncrypted)
        {
            return null;
        }

        List<(PdfSignatureInfo Signature, PdfSignatureChanges Before)>? judged = null;

        foreach (var signature in document.GetSignaturesUnder(monitor))
        {
            // A signature closes a revision only in a history that can be relied on (SignatureCoverage.Place).
            if (signature.Revision is null || signature.Coverage == PdfSignatureCoverage.Undecidable)
            {
                continue;
            }

            var before = document.ClassifyChangesUnder(signature, ref monitor);

            if (before.Verdict != PdfChangeVerdict.NotAnalyzed)
            {
                (judged ??= []).Add((signature, before));
            }
        }

        return judged is null ? null : new Baseline(judged, document.GetRevisionsUnder(monitor).Revisions.Count);
    }

    /// <summary>
    /// Classifies each signature of <paramref name="baseline"/> against the file followed by <paramref name="revision"/>, and gives
    /// those whose permissions the revision breaks, each with the changes that break one and broke none before: empty where it
    /// breaks none.
    /// </summary>
    /// <param name="document">The document updated.</param>
    /// <param name="baseline">What <see cref="Before"/> classified.</param>
    /// <param name="revision">The revision's bytes, as they will follow the file's.</param>
    /// <param name="monitor">The save's token and reporter.</param>
    public static IReadOnlyList<PdfSignatureChanges> Judge(PdfDocument document, Baseline baseline, ReadOnlyMemory<byte> revision, ref OperationMonitor monitor)
    {
        // Read as any file is, read-only, under the document's options: what the update writes is what is judged.
        using var updated = PdfDocument.Open(
            new UpdatedSource(document.Reader.Source, revision),
            document.Options with { ThrowOnEncrypted = false },
            ownsSource: false,
            monitor,
            parent: document);
        monitor.CountOn(updated.Reader.LastOperationChecks);
        var history = updated.GetRevisionsUnder(monitor);
        List<PdfSignatureChanges>? broken = null;

        if (history.IsReliable && history.Revisions.Count == baseline.Revisions + 1)
        {
            foreach (var (signature, before) in baseline.Signatures)
            {
                var after = ChangeClassifier.Classify(updated, history, signature, ref monitor, out _);
                var added = NewlyBroken(before, after);

                if (added.Count > 0)
                {
                    (broken ??= []).Add(new PdfSignatureChanges(signature, PdfChangeVerdict.ForbiddenChanges, null, added.AsReadOnly()));
                }
            }
        }

        // A guard the file read with the revision reached is the document's report, as a comparison's is.
        RevisionComparer.ReportLimits(updated.Diagnostics, document);
        return broken ?? [];
    }

    /// <summary>
    /// Refuses the update where <paramref name="broken"/> holds a signature and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/>
    /// is not set; otherwise records each permission it breaks in <paramref name="diagnostics"/> as a
    /// <see cref="PdfDiagnosticCodes.WriteSignatureInvalidated"/> report, once a signature and permission.
    /// </summary>
    /// <param name="broken">What <see cref="Judge"/> gave.</param>
    /// <param name="options">The save's options.</param>
    /// <param name="diagnostics">The save's reports.</param>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The update breaks a signature's permission and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    public static void Refuse(IReadOnlyList<PdfSignatureChanges> broken, PdfSaveOptions options, PdfDiagnostics diagnostics)
    {
        if (broken.Count == 0)
        {
            return;
        }

        if (!options.AllowInvalidatingSignatures)
        {
            var signature = broken[0].Signature;
            var change = broken[0].Changes[0];
            throw new PdfSignatureInvalidationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The update breaks {Describe(signature, change)} (signatures whose permissions it breaks: {broken.Count}): leave the change out, or set PdfSaveOptions.AllowInvalidatingSignatures to write it all the same."),
                signature.FieldName,
                change.BrokenPermission);
        }

        foreach (var judged in broken)
        {
            var reported = new HashSet<PdfSignaturePermissionKind>();

            foreach (var change in judged.Changes)
            {
                if (reported.Add(change.BrokenPermission!.Value))
                {
                    diagnostics.Add(
                        PdfDiagnosticSeverity.ConformanceLoss,
                        PdfDiagnosticCodes.WriteSignatureInvalidated,
                        $"The update broke {Describe(judged.Signature, change)}, as PdfSaveOptions.AllowInvalidatingSignatures allowed.");
                }
            }
        }
    }

    /// <summary>
    /// Gives the changes of <paramref name="after"/> that break a permission the same object did not break in
    /// <paramref name="before"/>: the update's own, in number order.
    /// </summary>
    internal static List<PdfObjectChange> NewlyBroken(PdfSignatureChanges before, PdfSignatureChanges after)
    {
        var known = new HashSet<(PdfObjectId, PdfSignaturePermissionKind)>();

        foreach (var change in before.Changes)
        {
            if (change.BrokenPermission is { } permission)
            {
                known.Add((change.Id, permission));
            }
        }

        var added = new List<PdfObjectChange>();

        foreach (var change in after.Changes)
        {
            if (change.BrokenPermission is { } permission && !known.Contains((change.Id, permission)))
            {
                added.Add(change);
            }
        }

        return added;
    }

    /// <summary>Describes the permission <paramref name="change"/> breaks, the signature that declares it, and the change.</summary>
    private static string Describe(PdfSignatureInfo signature, PdfObjectChange change)
    {
        var permission = change.BrokenPermission == PdfSignaturePermissionKind.FieldLock ? "field lock" : "DocMDP permission";
        var owner = signature.FieldName is { } name ? $"the signature field \"{name}\"" : signature.Id is { } id ? $"the signature dictionary {id}" : "a signature";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"the {permission} of {owner}: object {change.Id} {(change.Kind == PdfObjectChangeKind.Freed ? "freed" : change.Kind == PdfObjectChangeKind.Added ? "added" : "defined again")}, a change of class {change.Class}{(change.FieldName is { } field ? $" to the field \"{field}\"" : string.Empty)}");
    }

    /// <summary>What <see cref="Before"/> classified: each signature it can judge with its changes so far, and the revisions read.</summary>
    /// <param name="Signatures">The signatures and the changes already made after each.</param>
    /// <param name="Revisions">How many revisions the document has before the update.</param>
    internal sealed record Baseline(IReadOnlyList<(PdfSignatureInfo Signature, PdfSignatureChanges Before)> Signatures, int Revisions);

    /// <summary>
    /// The guard of one update: what it is judged against, whether the update stops once judged — the check
    /// <see cref="PdfDocument.WouldBreakSignatures"/> makes, writing nothing —, and what the judgment gave.
    /// </summary>
    /// <param name="Baseline">What <see cref="Before"/> classified.</param>
    /// <param name="JudgeOnly">Whether the update stops once its revision is judged, giving the stream nothing.</param>
    internal sealed record Run(Baseline Baseline, bool JudgeOnly)
    {
        /// <summary>Gets or sets what <see cref="Judge"/> gave; empty until it ran.</summary>
        public IReadOnlyList<PdfSignatureChanges> Broken { get; set; } = [];
    }
}
