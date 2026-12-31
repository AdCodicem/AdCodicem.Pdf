using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The name of a listing of the signatures, as <see cref="BeginOperation"/> takes it.</summary>
    internal const string SignaturesOperation = "listing of the signatures";

    /// <summary>The signatures a listing that completed found, kept for the next call.</summary>
    private IReadOnlyList<PdfSignatureInfo>? _signatures;

    /// <inheritdoc/>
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
    /// Gives the newest revision whose sections give one of <paramref name="numbers"/> a row
    /// (<see cref="RevisionDefinitions.NewestNaming"/>), from inside an operation begun under <paramref name="monitor"/>.
    /// </summary>
    internal int? NewestRevisionNaming(HashSet<int> numbers, ref OperationMonitor monitor)
    {
        // The reading checks the reader's monitor, which may be the operation's itself: a copy stands in for it meanwhile.
        var held = _reader.Monitor;
        _reader.Monitor = monitor.WithoutProgress();
        long checks;
        int? newest;

        try
        {
            newest = new RevisionDefinitions(_reader, GetRevisionBoundaries()).NewestNaming(numbers);
        }
        finally
        {
            checks = _reader.Monitor.Checks;
            _reader.Monitor = held;
        }

        monitor.CountOn(checks);
        return newest;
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
