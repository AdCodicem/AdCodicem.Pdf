using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Tells whether the metadata changes that stand alone after a certification stood beside another change when they were
/// written: a comment added with them and taken out since leaves them alone, though no revision changed the metadata alone
/// (#1488).
/// </summary>
/// <remarks>
/// <para>
/// What wrote them last is the newest revision whose sections give one of them a row, or the update being judged. They are
/// accompanied where the changes after the signature, as that revision left them, held another one the permissions allow, or
/// held one just before it, which that revision then took out. Metadata a later revision writes once nothing else stands is
/// that revision's change, whatever earlier ones held, and stands alone. The metadata changes are judged together, as they are
/// where another change stands: by the revision that wrote the last of them.
/// </para>
/// <para>
/// What the later revisions changed without a row for any of them — a trailer that names another <c>/Info</c>, an entry of the
/// object stream that holds one written apart — is told by what the metadata reads as: it must read, in that revision, as it
/// does in the view judged, under the same trailer entries since.
/// </para>
/// <para>
/// Asked only for metadata alone under a certification, so that a classification opens two views more at most and reads each
/// section once more; what cannot be read or opened leaves the changes alone, the stricter answer. Streams a validation's
/// bound leaves undecoded leave the classification not judged, as those of the view judged do (#740).
/// </para>
/// </remarks>
/// <param name="document">The document, or the one an update is made to.</param>
/// <param name="history">Its history, reliable; the update's own revision is not in it.</param>
/// <param name="ofUpdate">Whether what is judged is the file an update leaves, rather than the newest revision.</param>
/// <param name="budget">What a validation's content rules may still decode; null outside one.</param>
internal sealed class MetadataOrigin(PdfDocument document, PdfRevisionHistory history, bool ofUpdate, ContentBudget? budget = null)
{
    /// <summary>Gets a value indicating whether a guard cut a read of a revision opened here.</summary>
    public bool WasCut { get; private set; }

    /// <summary>
    /// Tells whether the metadata changes <paramref name="numbers"/>, alone in <paramref name="newer"/> after
    /// <paramref name="signature"/>, were accompanied when they were written.
    /// </summary>
    /// <param name="signature">The certification's document's signature the changes are judged for.</param>
    /// <param name="older">The view of the revision it closes.</param>
    /// <param name="newer">The view judged.</param>
    /// <param name="numbers">The objects of the metadata changes.</param>
    /// <param name="monitor">The operation's token and reporter.</param>
    public bool WasAccompanied(PdfSignatureInfo signature, PdfDocument older, PdfDocument newer, IReadOnlyList<int> numbers, ref OperationMonitor monitor)
    {
        // The view judged comes after the history for an update, and is its newest revision otherwise.
        var judged = ofUpdate ? history.Revisions.Count : history.Revisions.Count - 1;

        if (WrittenIn(newer, numbers, judged, ref monitor) is not { } written)
        {
            return false;
        }

        // The view judged holds the changes alone: only what stood before it can have accompanied them.
        if (written < judged)
        {
            if (!IsNamedSince(written, newer) || ChangesIn(written, signature, older, newer, numbers, ref monitor) is not { } then)
            {
                return false;
            }

            if (then.AccompaniesMetadata)
            {
                return true;
            }
        }

        return ChangesIn(written - 1, signature, older, newer, [], ref monitor) is { AccompaniesMetadata: true };
    }

    /// <summary>
    /// Gives the revision that wrote one of <paramref name="numbers"/> last, or the object stream that holds it: the update
    /// where the bytes lie past the file's, <paramref name="judged"/> then; null where no section read tells.
    /// </summary>
    private int? WrittenIn(PdfDocument newer, IReadOnlyList<int> numbers, int judged, ref OperationMonitor monitor)
    {
        var index = newer.Reader.Index;
        var sought = new HashSet<int>(SeededComparer.Instance);

        foreach (var number in numbers)
        {
            _ = index.TryGet(number, out var entry);

            if (ofUpdate && RevisionComparer.PlaceOf(newer.Reader, index, entry) >= document.Reader.Source.Length)
            {
                return judged;
            }

            sought.Add(number);

            if (entry.Kind == XRefEntryKind.Compressed)
            {
                sought.Add(entry.ObjectStreamNumber);
            }
        }

        return document.NewestRevisionNaming(sought, ref monitor);
    }

    /// <summary>
    /// Classifies what revision <paramref name="index"/> changes after <paramref name="signature"/>, on its own; null for the
    /// revision it closes or an earlier one, for one whose end is unknown, and where one of <paramref name="standing"/> is no
    /// metadata change there or reads otherwise than in <paramref name="newer"/>.
    /// </summary>
    private PdfSignatureChanges? ChangesIn(
        int index, PdfSignatureInfo signature, PdfDocument older, PdfDocument newer, IReadOnlyList<int> standing, ref OperationMonitor monitor)
    {
        if (index <= signature.Revision || history.Revisions[index] is not { End: not null } revision)
        {
            return null;
        }

        var quiet = monitor.WithoutProgress();
        using var view = revision.OpenUnder(quiet);
        quiet.CountOn(view.Reader.LastOperationChecks);
        var end = history.Revisions[signature.Revision!.Value].End;
        var diff = RevisionComparer.Compare(document, older, end, view, olderBytesAreOlder: false, ref quiet, budget);
        var changes = ChangeClassifier.Classify(signature, older, view, diff, ref quiet);
        var stands = HoldsAsMetadata(changes, standing);
        var decoding = new PdfDiagnostics();

        for (var at = 0; stands && at < standing.Count; at++)
        {
            quiet.Check();
            stands = PdfObjectComparer.Compare(view.GetObject(standing[at]), newer.GetObject(standing[at]), decoding, budget) != PdfObjectComparison.Different;
        }

        RevisionComparer.ReportLimits(view.Diagnostics, document);
        RevisionComparer.ReportLimits(decoding, document);
        WasCut |= ChangeClassifier.HasLimit(view.Diagnostics) || ChangeClassifier.HasLimit(decoding);
        monitor.CountOn(quiet.Checks);
        return stands ? changes : null;
    }

    /// <summary>
    /// Tells whether every trailer from revision <paramref name="written"/>'s on names the document information and the catalog
    /// <paramref name="newer"/> has: another one named is a change no object shows. A trailer that leaves one out changes
    /// nothing, the older ones' being read, unless its revision has another place to name it: a second section, or the stream of a hybrid table.
    /// </summary>
    private bool IsNamedSince(int written, PdfDocument newer)
    {
        for (var index = written; index < history.Revisions.Count; index++)
        {
            if (!Names(history.Revisions[index], newer.Trailer, PdfName.Info) || !Names(history.Revisions[index], newer.Trailer, PdfName.Root))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Names(PdfRevision revision, PdfDictionary judged, PdfName key) =>
        revision.Trailer is { } trailer && (trailer.GetRaw(key) is { } named
            ? judged.GetRaw(key) is { } value && PdfObjectComparer.Compare(named, value) == PdfObjectComparison.Identical
            : revision.Sections is [{ Kind: not PdfXRefSectionKind.HybridTable }]);

    /// <summary>
    /// Tells whether each of <paramref name="numbers"/> was a metadata change in <paramref name="changes"/> already: an object
    /// a later trailer alone made the document information was none when it was written.
    /// </summary>
    private static bool HoldsAsMetadata(PdfSignatureChanges changes, IReadOnlyList<int> numbers)
    {
        var metadata = new HashSet<int>(SeededComparer.Instance);

        foreach (var change in changes.Changes)
        {
            if (change.Class == PdfChangeClass.Metadata)
            {
                metadata.Add(change.Id.Number);
            }
        }

        return metadata.IsSupersetOf(numbers);
    }
}
