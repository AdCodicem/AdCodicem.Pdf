using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// What the rules of one validation share: the document, its bytes, and the findings reported so far.
/// </summary>
/// <remarks>
/// <para>
/// It lives for one validation. What several rules need is worked out once and shared: the probe of every entry
/// of the file's index, which four cross-reference rules read; the walk of the page tree, which the page tree rules
/// and the object rules read; the walk of the objects reachable from the trailer; the walk that checks their shapes
/// against the Arlington PDF Model; and which object streams need themselves to be read. None of them keeps the
/// objects it resolved: those stay in the reader's cache, bounded by <see cref="PdfReaderOptions.ObjectCacheCapacity"/>.
/// Of what they have still to visit, the object graph keeps the numbers of the objects it claimed and has not read
/// (#168), the page tree walk the arrays of kids along its path, not the nodes that hold them (#201), and the Arlington
/// walk the objects it has still to check by number, what is written inside an object no longer than that object's check
/// (#309).
/// </para>
/// <para>
/// Each analysis is made with the <see cref="Room"/> the report has when a rule first asks for it, and writes, of each kind
/// of fault it finds, the first that many, counting the rest (<see cref="ProbeFindings"/>): the report could keep no more of
/// them, its room only shrinking as the rules run. Each rule reports what was written for it and adds what was counted
/// (<see cref="Count"/>), so that the report is the one every finding written would have made, and the findings an
/// analysis writes of a hostile file's faults are bounded by <see cref="PdfValidatorOptions.FindingCapacity"/> rather than
/// by the file (#168). Four analyses keep more than the room. Three keep an entry for each fault, as many as the index
/// names objects or object streams: the probe, a record of each object stream it found broken, which their rule filters by
/// what a later analysis finds; the object graph, a count for each object that holds a fault of each kind — a reference to
/// nothing, a name with a null character —, about 48 bytes an object and kind, by which it counts one finding an object;
/// and the walk of the object streams' dependencies, the set of the circular streams, which that filter reads. The fourth
/// is the Arlington walk, a tally per rule and row of the model, which the model bounds, whose messages it writes once its
/// walk is over.
/// </para>
/// <para>
/// A rule that writes its findings itself, one for each section, value or object it judges, asks
/// <see cref="HasRoomFor"/> before writing each, so that a finding the report cannot keep is counted without being
/// written; a rule that writes one finding for the file, or two, writes it whatever the room. A count past what an
/// <see langword="int"/> holds stays at its greatest, the count of findings not kept included, which is kept apart rather
/// than worked out from the counts by severity: one of those stopped at its greatest would make it fall short.
/// </para>
/// </remarks>
internal sealed class ValidationContext
{
    private readonly int _capacity;
    private CrossReferenceProbe? _probe;
    private PageTreeWalk? _pageTree;
    private ObjectGraph? _graph;
    private ObjectStreamDependencies? _objectStreams;
    private ArlingtonWalk? _arlington;
    private StreamDataCheck? _streamData;
    private List<JudgedStream>? _judgedStreams;
    private FontCheck? _fonts;
    private NavigationWalk? _navigation;
    private LayerWalk? _layers;
    private AnnotationThreads? _threads;
    private IReadOnlyList<PdfSignatureInfo>? _signatures;
    private Dictionary<PdfSignatureInfo, SignatureChangeSummary>? _changesAfter;
    private Dictionary<int, SignatureChangeSummary>? _changesAfterRevision;
    private HashSet<int>? _classifiedRevisions;
    private HashSet<int>? _refusedRevisions;
    private ContentBudget? _contentBudget;
    private int _refused;
    private PdfSignatureInfo? _firstRefused;
    private (int Classified, int Unjudged, PdfSignatureInfo? First) _shortfall;
    private readonly List<PdfValidationFinding> _findings = [];
    private readonly HashSet<string> _ruleIds = new(StringComparer.Ordinal);
    private int _errors;
    private int _warnings;
    private int _information;
    private int _suppressed;

    public ValidationContext(PdfDocument document, int capacity)
    {
        Document = document;
        _capacity = capacity;
    }

    /// <summary>Gets the document being validated.</summary>
    public PdfDocument Document { get; }

    /// <summary>Gets the bytes of the file, for the rules that look at the file itself rather than its objects.</summary>
    public PdfFileSource Source => Document.Source;

    /// <summary>Gets what the file's own structure looked like as the document opened.</summary>
    public FileStructure Structure => Document.Reader.Structure;

    /// <summary>
    /// Gets what probing every entry of the file's own index found, worked out the first time a rule asks for it.
    /// </summary>
    public CrossReferenceProbe Probe => _probe ??= CrossReferenceProbe.Run(Document, Room, ObjectStreams.NotAlike);

    /// <summary>Gets the walk of the document's page tree, made the first time a rule asks for it.</summary>
    public PageTreeWalk PageTree => _pageTree ??= PageTreeWalk.Run(Document, Room);

    /// <summary>Gets the walk of the objects reachable from the trailer, made the first time a rule asks for it.</summary>
    public ObjectGraph Graph => _graph ??= ObjectGraph.Run(Document, PageTree, Room);

    /// <summary>
    /// Gets the walk that types the objects reachable from the trailer in the Arlington PDF Model and checks them, made
    /// the first time a rule asks for it.
    /// </summary>
    public ArlingtonWalk Arlington => _arlington ??= ArlingtonWalk.Run(Document, PageTree);

    /// <summary>
    /// Gets what decoding the data of every stream reachable from the trailer found, made the first time a content rule asks
    /// for it (ADR 57).
    /// </summary>
    public StreamDataCheck StreamData => _streamData ??= StreamDataCheck.Run(Document, Graph, Room, ContentBudget);

    /// <summary>
    /// Gets what the content rules may read and decode across the document, shared by the stream rules and the change rules'
    /// classifications (<see cref="PdfReaderLimits.MaxContentCheckLength"/>).
    /// </summary>
    public ContentBudget ContentBudget => _contentBudget ??= new ContentBudget(Document.Reader.Guard);

    /// <summary>
    /// Gets the streams the stream rules that read no data judge, those the reader found something of, worked out the first
    /// time a rule asks for them (<see cref="JudgedStreams"/>).
    /// </summary>
    public IReadOnlyList<JudgedStream> JudgedStreams => _judgedStreams ??= FindJudgedStreams();

    /// <summary>
    /// Gets what judging every font a <c>/Font</c> resource dictionary names found, made the first time a font rule asks for
    /// it.
    /// </summary>
    public FontCheck Fonts => _fonts ??= FontCheck.Run(Document, FontCensus.Run(Document, PageTree), PageTree, Room);

    /// <summary>
    /// Gets the walk of the document's navigation — its outline, actions, link and widget annotations, form fields and named
    /// destinations —, made the first time a rule asks for it.
    /// </summary>
    public NavigationWalk Navigation => _navigation ??= NavigationWalk.Run(Document, PageTree, Room);

    /// <summary>Gets the walk of the document's layers, made when first asked for.</summary>
    public LayerWalk Layers => _layers ??= LayerWalk.Run(Document, Graph, PageTree, Room);

    /// <summary>Gets what the annotations the pages list say of one another, read the first time a rule asks for it.</summary>
    public AnnotationThreads Threads => _threads ??= AnnotationThreads.Run(Document, PageTree, Room);

    /// <summary>Gets which object streams need themselves to be read, worked out the first time a rule asks for it.</summary>
    public ObjectStreamDependencies ObjectStreams => _objectStreams ??= ObjectStreamDependencies.Run(Document, Room);

    /// <summary>Gets the document's signatures, listed once for every rule of the <c>signature</c> family.</summary>
    public IReadOnlyList<PdfSignatureInfo> Signatures => _signatures ??= Document.ListSignaturesWithin();

    /// <summary>
    /// Gets what the change rules judged in part: how many signed revisions they classified the changes after, how many
    /// signatures closing others they left, and the first of those in the listing's order; made the first time a change rule
    /// asks.
    /// </summary>
    public (int Classified, int Unjudged, PdfSignatureInfo? First) ClassificationShortfall
    {
        get
        {
            PlanClassifications();
            return _shortfall;
        }
    }

    /// <summary>
    /// Gets what the changes after <paramref name="signature"/> come to, classified once a validation for every signature that
    /// closes the same revision: the classification depends on that revision alone (<see cref="ChangeRestrictions"/>), and
    /// the validation keeps its summary, never its changes, whether a guard cut it or not. A signature closing a revision
    /// <see cref="PdfReaderLimits.MaxSignatureClassifications"/> leaves out gives the default summary, which no rule reports.
    /// </summary>
    public SignatureChangeSummary ChangesAfter(PdfSignatureInfo signature)
    {
        PlanClassifications();
        _changesAfter ??= new(ReferenceEqualityComparer.Instance);

        if (_changesAfter.TryGetValue(signature, out var summary))
        {
            return summary;
        }

        if (IsLeftOut(signature))
        {
            _changesAfter[signature] = default;
            return default;
        }

        // A coverage left undecidable is not analyzed whatever revision it names, and costs nothing to say so.
        var revision = signature.Coverage == PdfSignatureCoverage.Undecidable ? null : signature.Revision;
        _changesAfterRevision ??= new(SeededComparer.Instance);

        if (revision is int refused && _refusedRevisions is not null && _refusedRevisions.Contains(refused))
        {
            return LeaveRefused(signature);
        }

        if (revision is not int closed || !_changesAfterRevision.TryGetValue(closed, out summary))
        {
            // A classification the content rules' bound stops before a stream is decoded is not judged: a change it could
            // not tell from a recompression would be read as one (#740).
            var budget = ContentBudget;
            budget.Refused = false;
            var classified = Document.ClassifyChangesWithin(signature, budget);

            if (budget.Refused && revision is int stopped)
            {
                (_refusedRevisions ??= new(SeededComparer.Instance)).Add(stopped);
                return LeaveRefused(signature);
            }

            summary = SignatureChangeSummary.Of(classified);

            if (revision is int key)
            {
                _changesAfterRevision[key] = summary;
            }
        }

        _changesAfter[signature] = summary;
        return summary;
    }

    /// <summary>
    /// Chooses, once a validation, the signed revisions the change rules classify the changes after: of those whose
    /// classification compares two revisions, the oldest first, as many as
    /// <see cref="PdfReaderLimits.MaxSignatureClassifications"/> lets them; a revision one of whose signatures a classification
    /// a call kept serves costs nothing, and is summarized from it. Reports, at the first signature in the listing's order
    /// that closes a revision left out, that the change rules judge none of those.
    /// </summary>
    private void PlanClassifications()
    {
        if (_classifiedRevisions is not null)
        {
            return;
        }

        var compared = new List<int>();
        var seen = new HashSet<int>(SeededComparer.Instance);
        _changesAfterRevision ??= new(SeededComparer.Instance);

        foreach (var signature in Signatures)
        {
            if (signature.Revision is not int revision || signature.Coverage == PdfSignatureCoverage.Undecidable)
            {
                continue;
            }

            if (!Document.ClassificationComparesWithin(signature))
            {
                // Served from a classification a call kept, or decided without comparing: what serves one signature of the
                // revision serves them all.
                if (!_changesAfterRevision.ContainsKey(revision) && Document.ClassificationKept(signature))
                {
                    _changesAfterRevision[revision] = SignatureChangeSummary.Of(Document.ClassifyChangesWithin(signature));
                }
            }
            else if (seen.Add(revision))
            {
                compared.Add(revision);
            }
        }

        compared.Sort();
        _classifiedRevisions = new HashSet<int>(SeededComparer.Instance);
        var classified = 0;

        foreach (var revision in compared)
        {
            if (_changesAfterRevision.ContainsKey(revision))
            {
                continue;
            }

            if (classified == Document.Reader.Guard.Bound(PdfLimit.SignatureClassifications))
            {
                break;
            }

            _classifiedRevisions.Add(revision);
            classified++;
        }

        var unjudged = 0;
        PdfSignatureInfo? first = null;

        foreach (var signature in Signatures)
        {
            if (IsLeftOut(signature))
            {
                first ??= signature;
                unjudged++;
            }
        }

        _shortfall = (classified, unjudged, first);

        if (first is not null)
        {
            Document.Reader.Guard.Reach(
                PdfLimit.SignatureClassifications,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The validation classifies the changes after {classified} signed {(classified == 1 ? "revision" : "revisions")}, the oldest it must compare; the change rules do not judge {CountText.Of(unjudged, "signature", "signatures")} closing later ones, from this one on in the field tree's order."),
                Math.Max(first.Position, 0));
        }
    }

    /// <summary>Tells whether the change rules leave <paramref name="signature"/> out, its revision past the bound.</summary>
    private bool IsLeftOut(PdfSignatureInfo signature) =>
        signature.Revision is int revision && signature.Coverage != PdfSignatureCoverage.Undecidable &&
        !_classifiedRevisions!.Contains(revision) && !_changesAfterRevision!.ContainsKey(revision) &&
        Document.ClassificationComparesWithin(signature);

    /// <summary>
    /// Leaves <paramref name="signature"/> unjudged, its classification stopped by the content rules' bound, and reports the
    /// bound once a validation, at the first such signature, where the stream rules did not report it already.
    /// </summary>
    private SignatureChangeSummary LeaveRefused(PdfSignatureInfo signature)
    {
        _changesAfter![signature] = default;
        _firstRefused ??= signature;
        _refused++;
        var budget = ContentBudget;

        if (!budget.Reported)
        {
            budget.Reported = true;
            budget.Guard.Reach(
                PdfLimit.ContentCheck,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The validation's content rules read and decoded {CountText.Bytes(budget.Weighed)} of the document's streams; the change rules did not decode a stream the revisions after a signature rewrite, and judged none of the signatures whose changes they would tell."),
                Math.Max(signature.Position, 0));
        }

        return default;
    }

    /// <summary>
    /// Gets the signatures the change rules' classifications left unjudged for the content rules' bound, and the first of them.
    /// </summary>
    public (int Count, PdfSignatureInfo? First) ContentShortfall => (_refused, _firstRefused);

    /// <summary>
    /// Lists, of the streams the reader read for the document, those it found a length the file did not confirm of, or data
    /// past white space after the <c>stream</c> keyword: the streams reachable from the trailer (<see cref="ObjectGraph.Streams"/>),
    /// in the order of their numbers; then the object streams the chain's index places objects in
    /// (<see cref="CrossReferenceProbe.ObjectStreams"/>), as the probe's reading found them, so that what the caller read
    /// before, or a walk since, changes nothing (ADR 50); then the cross-reference streams the chain read, as their reading for the chain found them, in the chain's
    /// order (#516); then, once the index was rebuilt, the cross-reference streams its scan met (#531). A stream is listed
    /// once, by where its data starts.
    /// </summary>
    private List<JudgedStream> FindJudgedStreams()
    {
        var reader = Document.Reader;
        var judged = new List<JudgedStream>();
        var listed = new HashSet<long>(SeededComparer.Instance);
        var flagged = Graph.StreamsAfterKeywordWhiteSpace;
        var next = 0;

        foreach (var id in Graph.Streams)
        {
            var afterWhiteSpace = next < flagged.Count && flagged[next].Id == id;

            // A fault recorded under the number by a reading of another definition — a cross-reference stream the chain read
            // under it — is not this stream's, whose data starts where the walk read it.
            var hasFault = reader.TryGetStreamLengthFault(id.Number, out var fault) &&
                (!afterWhiteSpace || fault.DataStart == flagged[next].DataStart);

            if (afterWhiteSpace || hasFault)
            {
                var dataStart = afterWhiteSpace ? flagged[next].DataStart : fault.DataStart;
                listed.Add(dataStart);
                judged.Add(new JudgedStream(id, dataStart, hasFault ? fault : null, afterWhiteSpace));
            }

            if (afterWhiteSpace)
            {
                next++;
            }
        }

        foreach (var stream in Probe.ObjectStreams)
        {
            if (listed.Add(stream.DataStart))
            {
                judged.Add(stream);
            }
        }

        foreach (var section in Structure.Sections)
        {
            if (section.Kind == XRefSectionKind.Stream && section.StreamFinding is { } found && listed.Add(found.DataStart))
            {
                judged.Add(new JudgedStream(
                    new PdfObjectId(section.StreamObjectNumber, found.Generation),
                    found.DataStart,
                    found.LengthFault,
                    found.AfterKeywordWhiteSpace));
            }
        }

        AddScannedCrossReferenceStreams(reader, judged, listed);
        return judged;
    }

    /// <summary>
    /// Adds to <paramref name="judged"/> the cross-reference streams the rebuild's scan met
    /// (<see cref="PdfFileReader.ScannedCrossReferenceStreams"/>) that the rebuilt index serves where the scan met them, in
    /// the order of their numbers, each read as the index serves it — no chain having read them where the index was rebuilt
    /// for want of one (#531) — and not listed already.
    /// </summary>
    private static void AddScannedCrossReferenceStreams(PdfFileReader reader, List<JudgedStream> judged, HashSet<long> listed)
    {
        var scanned = reader.ScannedCrossReferenceStreams;

        if (scanned.Count == 0)
        {
            return;
        }

        var wanted = new HashSet<long>(SeededComparer.Instance);

        foreach (var position in scanned)
        {
            wanted.Add(position);
        }

        var served = new List<PdfObjectId>();

        foreach (var (number, entry) in reader.Index)
        {
            if (entry.Kind == XRefEntryKind.Regular && wanted.Contains(reader.PositionOf(entry)))
            {
                served.Add(new PdfObjectId(number, entry.Generation));
            }
        }

        served.Sort(static (left, right) => left.Number.CompareTo(right.Number));

        foreach (var id in served)
        {
            if (reader.GetObject(id) is not PdfStream stream || listed.Contains(stream.Data.Position))
            {
                continue;
            }

            var hasFault = reader.TryGetStreamLengthFault(id.Number, out var fault) && fault.DataStart == stream.Data.Position;

            if (hasFault || stream.Data.AfterKeywordWhiteSpace)
            {
                listed.Add(stream.Data.Position);
                judged.Add(new JudgedStream(id, stream.Data.Position, hasFault ? fault : null, stream.Data.AfterKeywordWhiteSpace));
            }
        }
    }

    /// <summary>
    /// Gets how many findings the report can still keep: its capacity less those it keeps, none once it is full. It only
    /// shrinks as the rules report, so that an analysis made now need write no more findings of a kind than this.
    /// </summary>
    public int Room => _capacity - _findings.Count;

    /// <summary>
    /// Records a finding of <paramref name="rule"/>, under its identifier and at its severity: kept while the report has
    /// room for it, and counted as not kept past it.
    /// </summary>
    public void Report(IValidationRule rule, PdfValidationLocation location, string message, string? remedy = null)
    {
        Tally(rule, 1);

        if (_findings.Count < _capacity)
        {
            _findings.Add(new PdfValidationFinding(rule.Id, rule.Severity, location, message, remedy));
        }
        else
        {
            _suppressed = Add(_suppressed, 1);
        }
    }

    /// <summary>
    /// Counts <paramref name="findings"/> findings of <paramref name="rule"/> that the report cannot keep, under its
    /// identifier and at its severity: those an analysis counted past the room the report had when it was made, which it
    /// did not write. None counts nothing, and leaves the rule unnamed.
    /// </summary>
    public void Count(IValidationRule rule, int findings)
    {
        if (findings == 0)
        {
            return;
        }

        Tally(rule, findings);
        _suppressed = Add(_suppressed, findings);
    }

    /// <summary>
    /// Determines whether the report has room for another finding, which a rule that writes its findings itself asks before
    /// writing one; when it has none, counts a finding of <paramref name="rule"/>, which the rule then neither writes nor
    /// reports (#168).
    /// </summary>
    public bool HasRoomFor(IValidationRule rule)
    {
        if (_findings.Count < _capacity)
        {
            return true;
        }

        Count(rule, 1);
        return false;
    }

    /// <summary>Closes the validation, handing what was found to a report.</summary>
    /// <param name="profile">The profile the rules came from.</param>
    /// <param name="skipped">The profile's rules that did not run; none when null.</param>
    public PdfValidationReport ToReport(ValidationProfile profile, IReadOnlyList<PdfValidationRuleId>? skipped = null) =>
        new(profile, _findings, _ruleIds, _errors, _warnings, _information, _suppressed, skipped ?? [])
        {
            PageTreeLostToIndex = _pageTree?.LostToIndex == true,
        };

    /// <summary>
    /// Counts <paramref name="findings"/> findings of <paramref name="rule"/>, kept or not, under its identifier and at its
    /// severity.
    /// </summary>
    private void Tally(IValidationRule rule, int findings)
    {
        switch (rule.Severity)
        {
            case PdfValidationSeverity.Error:
                _errors = Add(_errors, findings);
                break;
            case PdfValidationSeverity.Warning:
                _warnings = Add(_warnings, findings);
                break;
            default:
                _information = Add(_information, findings);
                break;
        }

        _ruleIds.Add(rule.Id.Value);
    }

    /// <summary>Adds <paramref name="findings"/> to <paramref name="count"/>, a sum past what an <see langword="int"/> holds staying at its greatest.</summary>
    private static int Add(int count, int findings) => (int)Math.Min((long)count + findings, int.MaxValue);
}
