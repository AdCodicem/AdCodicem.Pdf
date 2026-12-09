using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The name of a listing of the signatures, as <see cref="BeginOperation"/> takes it.</summary>
    internal const string SignaturesOperation = "listing of the signatures";

    /// <summary>The signatures a listing that completed found, kept for the next call.</summary>
    private IReadOnlyList<PdfSignatureInfo>? _signatures;

    /// <summary>
    /// Lists the signatures of the document's file — every signed or unsigned signature field's value, document time stamp
    /// and usage-rights signature — and says which bytes each covers, without any cryptography.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The signatures are found in the field tree the catalog's <c>/AcroForm</c> holds — every field whose <c>/FT</c>, its
    /// own or inherited, is <c>/Sig</c>, and whose <c>/V</c>, its own or inherited, is a dictionary —, then in the
    /// catalog's <c>/Perms</c>: <c>/DocMDP</c> names the certification, <c>/UR3</c> and <c>/UR</c> the usage rights. Each
    /// dictionary is listed once, however many fields or entries name it, in the order of the tree, then of <c>/Perms</c>.
    /// The tree is walked without recursion, each node entered three times at most, whatever cycles the file holds.
    /// </para>
    /// <para>
    /// Each signature's <see cref="PdfSignatureInfo.Coverage"/> is read from its <c>/ByteRange</c>, weighed against the file's
    /// length, its <c>/Contents</c>, located by lexing the dictionary's own bytes, and the revisions' ends: a description of
    /// what it covers, never a verdict on whether it is valid, which needs the cryptography of <c>AdCodicem.Pdf.Signing</c>.
    /// </para>
    /// <para>
    /// The file is read as it is, the change set aside: an edit signs nothing. A call that completes keeps what it found, and
    /// the next call returns it without reading anything, from anywhere — a callback of another operation included. A call
    /// canceled keeps nothing, and leaves the document as usable as before (ADR 61); so does one during which a guard cut a
    /// read (<see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>), whose list may lack the signatures the cut hid, and
    /// whose report the document's diagnostics hold.
    /// </para>
    /// </remarks>
    /// <param name="progress">
    /// Where the listing reports how far it has gone (<see cref="PdfProgressStage.Enumerating"/>, a unit a node of the field
    /// tree, and <see cref="PdfProgressStage.Rebuilding"/> when a rebuild of the index is still due), or null. It is called
    /// on the listing's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">The token checked once a node of the field tree, once a signature, once a lock another field adds to one, and once a cross-reference section, and every 65,536 rows, read to find where a revision placed a signature a later one wrote again.</param>
    /// <returns>The signatures, in the order found; empty when the document holds none.</returns>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// No listing has completed yet, and a save, a validation, another listing or a read of the document is under way: the
    /// call came from one of their callbacks, or before a save's task completed.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A guard was reached and the document was opened to throw on one (<see cref="PdfReaderOptions.ThrowOnLimit"/>).
    /// </exception>
    public IReadOnlyList<PdfSignatureInfo> GetSignatures(
        IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        GetSignaturesUnder(new OperationMonitor(progress, cancellationToken));

    /// <summary>
    /// Lists the signatures as <see cref="GetSignatures"/> does, under a monitor already made: the tests cancel at each of its
    /// checks in turn.
    /// </summary>
    internal IReadOnlyList<PdfSignatureInfo> GetSignaturesUnder(OperationMonitor monitor)
    {
        ThrowIfDisposed();

        if (_signatures is { } listed)
        {
            return listed;
        }

        // Refused from inside a save or a validation, whose token and reporter it would take; ended below.
        BeginOperation(SignaturesOperation);
        _reader.BeginOperation(monitor);

        // The signatures are the file's: an edit of the change set signs nothing.
        BeginFileRead();

        try
        {
            _reader.Monitor.Check();

            // A rebuild a read could still set off runs now, under the token: the walk then reads the document as it stays.
            _reader.SettleIndex();
            var revisions = GetRevisionBoundaries();
            var cuts = _reader.WalkCuts;
            _reader.BeginWalk(SignaturesOperation);

            try
            {
                _reader.Monitor.Start(PdfProgressStage.Enumerating, -1);
                var found = SignatureDescriber.Describe(this, revisions, out var nodes).AsReadOnly();
                _reader.Monitor.End(nodes);

                // A listing a guard cut read some objects as null, and may lack a signature: it is returned, not kept.
                if (_reader.WalkCuts == cuts)
                {
                    _signatures = found;
                }

                return found;
            }
            finally
            {
                _reader.EndWalk();
            }
        }
        finally
        {
            EndFileRead();
            _reader.EndOperation();
            EndOperation();
        }
    }

    /// <summary>
    /// Lists the signatures as <see cref="GetSignatures"/> does, from inside an operation and a walk already begun — a
    /// validation's —, under that operation's token: a listing that completes is kept, as a call's is.
    /// </summary>
    internal IReadOnlyList<PdfSignatureInfo> ListSignaturesWithin()
    {
        if (_signatures is { } listed)
        {
            return listed;
        }

        // The field walk advances, and the history's reading starts a stage on, the reader's monitor: the validation's,
        // whose progress counts its rules. Both run under a copy that reports nothing, its checks counted on.
        var cuts = _reader.WalkCuts;
        var validating = _reader.Monitor;
        _reader.Monitor = validating.WithoutProgress();
        List<PdfSignatureInfo> described;

        try
        {
            described = SignatureDescriber.Describe(this, GetRevisionBoundaries);
        }
        finally
        {
            var checks = _reader.Monitor.Checks;
            _reader.Monitor = validating;
            _reader.Monitor.CountOn(checks);
        }

        var found = described.AsReadOnly();

        if (_reader.WalkCuts == cuts)
        {
            _signatures = found;
        }

        return found;
    }

    /// <summary>
    /// Gets where each revision of the file ends, which a signature's coverage is placed against: the revision history
    /// (<see cref="GetRevisions"/>), read and kept if no call has, an end it could not find given as -1.
    /// </summary>
    private RevisionBoundaries GetRevisionBoundaries()
    {
        var history = ReadRevisions();
        var ends = new long[history.Revisions.Count];
        var markers = new long[ends.Length];
        var sections = new IReadOnlyList<PdfXRefSection>[ends.Length];

        for (var i = 0; i < ends.Length; i++)
        {
            ends[i] = history.Revisions[i].End ?? -1;
            markers[i] = history.Revisions[i].MarkerEnd ?? -1;
            sections[i] = history.Revisions[i].Sections;
        }

        return new RevisionBoundaries(ends, history.IsReliable, markers, sections);
    }
}
