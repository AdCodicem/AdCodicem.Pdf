using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The classifications a call that completed made, by signature, kept for the next call.</summary>
    private Dictionary<PdfSignatureInfo, PdfSignatureChanges>? _classifications;

    /// <summary>
    /// Classifies the changes the revisions after a signature made — each object added, defined again or freed given a
    /// class — and judges them against the permissions in force, without any cryptography.
    /// </summary>
    /// <param name="signature">A signature of this document, as <see cref="GetSignatures"/> lists it.</param>
    /// <param name="progress">
    /// Where the classification reports how far it has gone, under <see cref="PdfProgressStage.Comparing"/> — the comparison of
    /// the signed revision with the newest, a unit an object number whose entry differs, then the classification, a unit a
    /// change —, and under <see cref="PdfProgressStage.Enumerating"/> while the history and the signatures are first read; or
    /// null. It is called on the classification's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">The token checked once an object compared, walked or classified.</param>
    /// <returns>The changes and their verdict, the same instance for every call on the same signature once one has completed.</returns>
    /// <remarks>
    /// <para>
    /// The revision the signature closes is set against the newest, as <see cref="PdfRevisionHistory.Compare"/> sets two
    /// revisions — except that an object the signed revision does not define is added whatever bytes it points to —, and each
    /// change is given a class (<see cref="PdfChangeClass"/>) from the structure that reaches it in the newest revision: the
    /// field tree, the pages' annotations, the document security store, <c>/Perms</c>, <c>/Info</c>, the metadata stream. A
    /// dictionary or an array that leads to them — the catalog, a page, the form, a field, a list of fields or annotations — is
    /// compared key by key or item by item, and takes the class its changed keys have; an object the signed revision held in
    /// another use keeps none. The walk follows no page contents and no resources: a change there is
    /// <see cref="PdfChangeClass.Other"/>.
    /// </para>
    /// <para>
    /// The permissions in force are those the signed revision declares — the certification its <c>/Perms /DocMDP</c> names,
    /// and the locks of its signed fields —, read from it, never from the newest revision a later update may have rewritten. DocMDP 1 allows the security store and invisible
    /// document time stamps (ISO 32000-2, 12.8.2.2, whose permissions count neither as a change); 2 adds filling in forms and
    /// signing; 3 adds annotations. A metadata change is allowed beside another change made after the signature, the
    /// revisions after it judged together, and breaks DocMDP alone: a catalog's <c>/Version</c> or <c>/Extensions</c> raised
    /// does not count as that other change, and beside a forbidden change, the forbidden change is the one that breaks the
    /// permission.
    /// A lock forbids filling in, or otherwise changing, the fields it names, named as the signed revision names them: renaming
    /// a locked field or a field above it, moving either under another, or taking either out of the form, breaks the lock
    /// too. A placeholder, a signature never made, declares nothing in force. A signature without a certification before it,
    /// nor a lock, allows every change, and each <see cref="PdfChangeClass.Other"/> is still listed: content a viewer shows
    /// and no signature covers, the shape of an incremental saving attack.
    /// </para>
    /// <para>
    /// No change is classified, the verdict <see cref="PdfChangeVerdict.NotAnalyzed"/>, where the document is encrypted, its
    /// history is not reliable, the signature's coverage is undecidable, or the signature closes no revision. A call that
    /// completes keeps its result, and the next call on the same signature returns it reading nothing; a call canceled keeps
    /// nothing (ADR 61), and so does one during which a guard cut a read of either revision, whose report the document's
    /// diagnostics hold.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="signature"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="signature"/> is not a signature of this document.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The history or the signatures are not read yet, and a save, a validation, or a read of the document is under way: the
    /// call came from one of their callbacks, or before a save's task completed.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading the history, the signatures or either revision reached one of the document's reader limits, and the document
    /// was opened to throw on one.
    /// </exception>
    public PdfSignatureChanges ClassifyChanges(
        PdfSignatureInfo signature, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var monitor = new OperationMonitor(progress, cancellationToken);
        return ClassifyChangesUnder(signature, ref monitor);
    }

    /// <summary>Classifies as <see cref="ClassifyChanges"/> does, under a monitor already made: the tests cancel at each of its checks in turn.</summary>
    internal PdfSignatureChanges ClassifyChangesUnder(PdfSignatureInfo signature, ref OperationMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ThrowIfDisposed();

        if (_classifications is not null && _classifications.TryGetValue(signature, out var kept))
        {
            return kept;
        }

        var history = GetRevisionsUnder(monitor);
        var signatures = GetSignaturesUnder(monitor);

        if (!Lists(signatures, signature))
        {
            throw new ArgumentException("The signature is not one of this document's.", nameof(signature));
        }

        var classified = ChangeClassifier.Classify(this, history, signature, ref monitor, out var complete);

        if (complete)
        {
            (_classifications ??= new(ReferenceEqualityComparer.Instance)).TryAdd(signature, classified);
        }

        return classified;
    }

    /// <summary>
    /// Tells, from inside an operation already begun, whether classifying the changes after <paramref name="signature"/>
    /// would compare two revisions: no classification a call kept serves it, and <see cref="ChangeClassifier.Compares"/>.
    /// </summary>
    internal bool ClassificationComparesWithin(PdfSignatureInfo signature) =>
        !ClassificationKept(signature) && ChangeClassifier.Compares(this, ReadRevisions(), signature);

    /// <summary>Tells whether a call kept the classification of <paramref name="signature"/>'s later changes.</summary>
    internal bool ClassificationKept(PdfSignatureInfo signature) =>
        _classifications is not null && _classifications.ContainsKey(signature);

    /// <summary>
    /// Classifies as <see cref="ClassifyChanges"/> does, from inside an operation already begun — a validation's —, under its
    /// token and without reporting progress of its own. A classification a call kept is served; one made here is not kept,
    /// since a validation classifies every signed revision and the changes after each would stay with the document.
    /// </summary>
    /// <param name="signature">The signature whose later changes are classified.</param>
    /// <param name="budget">What the validation's content rules may still decode, which the comparison weighs and spends.</param>
    internal PdfSignatureChanges ClassifyChangesWithin(PdfSignatureInfo signature, ContentBudget? budget = null)
    {
        if (_classifications is not null && _classifications.TryGetValue(signature, out var kept))
        {
            return kept;
        }

        var monitor = _reader.Monitor.WithoutProgress();
        var classified = ChangeClassifier.Classify(this, ReadRevisions(), signature, ref monitor, out _, budget);
        _reader.Monitor.CountOn(monitor.Checks);
        return classified;
    }

    /// <summary>
    /// Tells whether <paramref name="signatures"/>, a listing of this document's, holds <paramref name="signature"/>: the same
    /// instance, or, where a listing a guard cut is not kept and each call makes its own, the same dictionary closing the
    /// same revision.
    /// </summary>
    private static bool Lists(IReadOnlyList<PdfSignatureInfo> signatures, PdfSignatureInfo signature)
    {
        foreach (var listed in signatures)
        {
            if (ReferenceEquals(listed, signature) ||
                (listed.Id is { } id && id == signature.Id && listed.Revision == signature.Revision && listed.Kind == signature.Kind))
            {
                return true;
            }
        }

        return false;
    }
}
