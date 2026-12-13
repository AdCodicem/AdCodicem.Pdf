using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The classifications a call that completed made, by signature, kept for the next call.</summary>
    private Dictionary<PdfSignatureInfo, PdfSignatureChanges>? _classifications;

    /// <inheritdoc/>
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
