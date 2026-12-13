using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Gathers what a repair lost, or found already lost (ADR 62): what the reader reported it could not read, the findings
/// whose content is gone, and what the save gave up. A loss that touches a page's content — a content stream cut short or
/// that does not decode, a reference to nothing the page draws with — names the page, so that no page is written blank in
/// silence.
/// </summary>
/// <remarks>
/// <para>
/// Read in two steps. <see cref="Before"/> runs before the remedies are recorded and before a byte is written, and does all
/// the reading: the document is then as the file holds it — <see cref="PdfRepairer.Analyze"/> refuses one with edits
/// pending —, and a page is numbered as the analysis numbered it, in the order its tree lists it, as a finding's
/// <see cref="PdfValidationLocation.PageIndex"/> is. A read that fails there, or a cancellation, leaves the output untouched.
/// <see cref="After"/> runs once the save has written the file, and reads nothing: what it adds — the remedies' own losses,
/// the save's — cannot fail, so that a file written always comes with its report.
/// </para>
/// <para>
/// A loss the reader reported while the remedies or the save read an object for the first time — one the analysis never
/// reached — is placed on a page only when the walk made before the save gives it one.
/// </para>
/// </remarks>
internal sealed class LossAccounting
{
    private readonly List<PdfRepairLoss> _losses = [];

    /// <summary>Whether the save is a full rewrite.</summary>
    private readonly bool _rebuild;

    private PageContents? _contents;

    /// <summary>
    /// The arrays of content streams stored as objects of their own that a <see cref="PdfRepairRemedyKind.NullReference"/>
    /// remedy names, by object number, each with the page that draws with it; null for none.
    /// </summary>
    private Dictionary<int, int>? _contentArrays;

    /// <summary>
    /// The arrays of content streams stored as objects of their own that a <see cref="PdfRepairRemedyKind.NullReference"/>
    /// remedy names and only an orphaned page draws with, by object number; null for none (#870). The page has no
    /// index the tree gives it: the page tree's repair places its loss where it attaches it.
    /// </summary>
    private HashSet<int>? _orphanContentArrays;

    /// <summary>The reports of the document's diagnostics <see cref="Before"/> went through.</summary>
    private int _read;

    /// <summary>
    /// The pages the tree reaches whose array of content streams holds a reference to nothing, each with its index, in the
    /// order of the indexes, noted where the validation counted references to nothing past its cap; null for none.
    /// </summary>
    private List<(PdfObjectId Page, int Index)>? _contentsPastTheCap;

    /// <summary>The pages a loss of content was placed on by <see cref="LostContent"/>, which <see cref="After"/> places none on again.</summary>
    private HashSet<int>? _pagesLost;

    private LossAccounting(bool rebuild) => _rebuild = rebuild;

    /// <summary>
    /// Gathers what the document as the file holds it shows lost — what its reading reported, the findings whose content is
    /// gone — and places each loss on its page, checking <paramref name="monitor"/> once an object read.
    /// </summary>
    /// <param name="document">The document to repair, with no edit recorded.</param>
    /// <param name="plan">The plan applied.</param>
    /// <param name="rebuild">Whether the save is a full rewrite.</param>
    /// <param name="monitor">The repair's token, checked once an object the walk reads.</param>
    public static LossAccounting Before(PdfDocument document, PdfRepairPlan plan, bool rebuild, ref OperationMonitor monitor)
    {
        var accounting = new LossAccounting(rebuild);

        // The reports the reading made so far: placing a loss on its page reads the page tree, which may add its own.
        accounting._read = accounting.Read(document, 0, ref monitor, placing: true);

        accounting.FindContentArrays(document, plan, ref monitor);

        if (plan.Validation.SuppressedCount > 0 && plan.Validation.Contains(PdfValidationRuleId.ObjectReferenceMissing))
        {
            accounting.FindContentsPastTheCap(document, plan, ref monitor);
        }

        foreach (var exclusion in plan.LeftAlone)
        {
            if (exclusion.Reason == PdfRepairExclusionReason.NotRestorable)
            {
                var location = exclusion.Finding.Location;
                // The data a stream lost, or a chain of references that never reaches a value, which reads as null.
                var kind = exclusion.Finding.RuleId == PdfValidationRuleId.StreamDataLost ? PdfRepairLossKind.StreamData : PdfRepairLossKind.Reference;
                var page = (int?)location.PageIndex ?? (location.Object is { } id ? accounting.Contents(document, ref monitor).PageOf(id.Number) : null);
                accounting._losses.Add(new PdfRepairLoss(kind, exclusion.Finding.Message, location.Position, PdfPageIndex.From(page)));
            }
        }

        return accounting;
    }

    /// <summary>
    /// Whether object <paramref name="number"/> is an array of content streams stored as an object of its own — a page's
    /// <c>/Contents</c> names it — that a <see cref="PdfRepairRemedyKind.NullReference"/> remedy of the plan names: one whose
    /// references to nothing are left out, as in an array the page holds itself, not written null (#848) —, a page of the tree's
    /// or an orphan's (#870).
    /// </summary>
    public bool IsContentArray(int number) => _contentArrays?.ContainsKey(number) == true || _orphanContentArrays?.Contains(number) == true;

    /// <summary>
    /// Notes each object a <see cref="PdfRepairRemedyKind.NullReference"/> remedy of <paramref name="plan"/> names that is an
    /// array a page's <c>/Contents</c> names, with the first page that draws with it, as a content stream pages share names
    /// the first: the finding is the array's, which no page locates. The pages' contents are read only when a remedy names an
    /// array that may list content streams — one that names an object the file holds that is no stream, as a stored
    /// <c>/Annots</c> or <c>/Fields</c> does, is not one, though a page's <c>/Contents</c> name it: its references to nothing
    /// are written null, as in any array, and the item that is no stream stays as the file wrote it. An array no page of the
    /// tree draws with is one still where an orphaned page names it as its <c>/Contents</c> (#870).
    /// </summary>
    private void FindContentArrays(PdfDocument document, PdfRepairPlan plan, ref OperationMonitor monitor)
    {
        HashSet<int>? unplaced = null;

        foreach (var remedy in plan.Remedies)
        {
            monitor.Check();

            if (remedy is { Kind: PdfRepairRemedyKind.NullReference, Object: { } holder } &&
                document.GetRecorded(holder) is PdfArray array && MayListContents(document, array))
            {
                if (Contents(document, ref monitor).PageOf(holder.Number) is { } page)
                {
                    (_contentArrays ??= new(SeededComparer.Instance))[holder.Number] = page;
                }
                else
                {
                    _ = (unplaced ??= new(SeededComparer.Instance)).Add(holder.Number);
                }
            }
        }

        if (unplaced is not null)
        {
            FindOrphanContentArrays(document, plan, unplaced, ref monitor);
        }
    }

    /// <summary>
    /// Notes each of <paramref name="unplaced"/>, arrays a remedy names that no page of the tree draws with, that an orphaned
    /// page names as its <c>/Contents</c>: one <paramref name="plan"/> lists — its remedy's, or the finding it leaves alone —,
    /// each read once, as recorded; and, where the validation counted orphans past its cap of findings, which the page tree's
    /// repair attaches all the same, each object of the index that repair takes for one — as the orphan rule does, a page the
    /// tree does not reach, of <c>/Type /Page</c> with a <c>/Parent</c> or a <c>/Contents</c>, that no reader limit cut —,
    /// read once in the order the file holds them, as that repair reads them, until each array is found; one whose remedy the
    /// caller took out is among those the plan leaves alone. The token is checked once an object.
    /// </summary>
    private void FindOrphanContentArrays(PdfDocument document, PdfRepairPlan plan, HashSet<int> unplaced, ref OperationMonitor monitor)
    {
        foreach (var remedy in plan.Remedies)
        {
            if (remedy.Finding.RuleId == PdfValidationRuleId.PageTreePageOrphaned && remedy.Object is { } orphan)
            {
                monitor.Check();
                NoteOrphan(document, orphan, unplaced);
            }
        }

        foreach (var exclusion in plan.LeftAlone)
        {
            if (exclusion.Finding is { RuleId.Value: PdfValidationRuleIds.PageTreePageOrphaned, Location.Object: { } orphan })
            {
                monitor.Check();
                NoteOrphan(document, orphan, unplaced);
            }
        }

        if (plan.Validation.SuppressedCount == 0 || !plan.Validation.Contains(PdfValidationRuleId.PageTreePageOrphaned))
        {
            return;
        }

        var tree = PageTreeWalk.Run(document);

        foreach (var (number, generation) in PageTreeRepair.InFileOrder(document, ref monitor))
        {
            if (_orphanContentArrays?.Count == unplaced.Count)
            {
                return;
            }

            monitor.Check();

            if (!tree.IsPage(number) && !tree.Nodes.Contains(number) && IsOrphan(document, new PdfObjectId(number, generation)))
            {
                NoteOrphan(document, new PdfObjectId(number, generation), unplaced);
            }
        }
    }

    /// <summary>
    /// Whether object <paramref name="id"/>, as the file holds it, is what the orphan rule and the page tree's repair take for
    /// a page: of <c>/Type /Page</c>, with a <c>/Parent</c> or a <c>/Contents</c>, and no reader limit cut it.
    /// </summary>
    private static bool IsOrphan(PdfDocument document, PdfObjectId id) =>
        document.GetRecorded(id) is PdfDictionary page && page.GetName(PdfName.Type) == PdfName.Page &&
        (page.ContainsKey(PdfName.Parent) || page.ContainsKey(PdfName.Contents)) && !document.Reader.IsCutAtLimit(id.Number);

    /// <summary>
    /// Notes the array of <paramref name="unplaced"/> that <paramref name="orphan"/>'s <c>/Contents</c> names, where it is a
    /// page that names one.
    /// </summary>
    private void NoteOrphan(PdfDocument document, PdfObjectId orphan, HashSet<int> unplaced)
    {
        if (document.GetRecorded(orphan) is PdfDictionary page && page.GetName(PdfName.Type) == PdfName.Page &&
            page.GetRaw(PdfName.Contents) is PdfReference stored &&
            unplaced.Contains(stored.Id.Number) && !ReferenceNulling.Dangles(document, stored))
        {
            _ = (_orphanContentArrays ??= new(SeededComparer.Instance)).Add(stored.Id.Number);
        }
    }

    /// <summary>
    /// Gets the pages the tree reaches whose array of content streams — written in the page, or an object of its own the
    /// page's <c>/Contents</c> names — holds a reference to nothing, as the file holds them, each with its index, where the
    /// validation counted references to nothing past its cap: their findings, past it, may name no remedy, which the repair
    /// answers whatever the plan says (#859). Empty otherwise.
    /// </summary>
    public IReadOnlyList<(PdfObjectId Page, int Index)> ContentsPastTheCap => _contentsPastTheCap ?? [];

    /// <summary>Places on page <paramref name="page"/> the loss of what it drew with a reference to nothing, once a page.</summary>
    public void LostContent(int page)
    {
        if ((_pagesLost ??= new(SeededComparer.Instance)).Add(page))
        {
            _losses.Add(PageLoss(page));
        }
    }

    /// <summary>
    /// Notes the pages <see cref="ContentsPastTheCap"/> gives, through the page tree's walk, bounded as a validation's is,
    /// reading each page once and counting the references to nothing of the array its <c>/Contents</c> names once an array,
    /// however many pages name it. A page whose array's finding the validation kept is not noted — the page itself for an
    /// array it writes, the array for one of its own —: its remedy is the plan's to give, or the caller's to take out.
    /// </summary>
    private void FindContentsPastTheCap(PdfDocument document, PdfRepairPlan plan, ref OperationMonitor monitor)
    {
        var index = document.Reader.Index;
        HashSet<int>? kept = null;

        foreach (var finding in plan.Validation.Findings)
        {
            if (finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing && finding.Location.Object is { } holder)
            {
                _ = (kept ??= new(SeededComparer.Instance)).Add(holder.Number);
            }
        }

        Dictionary<int, int>? counted = null;

        foreach (var (number, page) in PageTreeWalk.Run(document).PageIndexes)
        {
            monitor.Check();

            if (!index.TryGet(number, out var entry) || entry.Kind == XRefEntryKind.Free)
            {
                continue;
            }

            var id = new PdfObjectId(number, entry.Kind == XRefEntryKind.Regular ? entry.Generation : 0);

            if (document.GetRecorded(id) is not PdfDictionary dictionary)
            {
                continue;
            }

            var dangling = 0;

            if (dictionary.GetRaw(PdfName.Contents) is PdfArray contents)
            {
                dangling = kept?.Contains(number) == true ? 0 : ReferenceNulling.Dangling(document, contents);
            }
            else if (dictionary.GetRaw(PdfName.Contents) is PdfReference stored && kept?.Contains(stored.Id.Number) != true)
            {
                // An array many pages name is counted once.
                counted ??= new(SeededComparer.Instance);

                if (!counted.TryGetValue(stored.Id.Number, out dangling))
                {
                    dangling = !ReferenceNulling.Dangles(document, stored) && document.GetRecorded(stored.Id) is PdfArray array
                        ? ReferenceNulling.Dangling(document, array)
                        : 0;
                    counted[stored.Id.Number] = dangling;
                }
            }

            if (dangling > 0)
            {
                (_contentsPastTheCap ??= []).Add((id, page));
            }
        }

        _contentsPastTheCap?.Sort(static (left, right) => left.Index.CompareTo(right.Index));
    }

    /// <summary>
    /// Whether <paramref name="array"/> may be an array of content streams: none of its references names an object the
    /// document reads that is no stream. Each item is read once, as the remedy reads it.
    /// </summary>
    private static bool MayListContents(PdfDocument document, PdfArray array)
    {
        for (var index = 0; index < array.Count; index++)
        {
            if (array[index] is PdfReference reference && !ReferenceNulling.Dangles(document, reference) &&
                document.GetRecorded(reference.Id) is not PdfStream)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Adds what the repair itself gave up — the references its remedies wrote null, the bytes before the header a rebuild
    /// dropped, what the save left out — and what the reader reported since <see cref="Before"/>, reading nothing.
    /// </summary>
    /// <param name="document">The document repaired, its remedies taken back.</param>
    /// <param name="applied">The remedies applied.</param>
    /// <param name="nulled">The references the remedies wrote null.</param>
    /// <param name="saved">What the save reported.</param>
    public List<PdfRepairLoss> After(PdfDocument document, IReadOnlyList<PdfRepairRemedy> applied, int nulled, PdfDiagnostics saved)
    {
        var none = default(OperationMonitor);
        _ = Read(document, _read, ref none, placing: false);

        // A reference to nothing written null on a page — its content, a font, an image it draws with —: what it named is not
        // on the page, which is said once a page.
        HashSet<int>? pages = null;

        foreach (var remedy in applied)
        {
            if (remedy.Kind == PdfRepairRemedyKind.NullReference && PageOf(remedy) is { } page && _pagesLost?.Contains(page) != true &&
                (pages ??= new(SeededComparer.Instance)).Add(page))
            {
                _losses.Add(PageLoss(page));
            }
        }

        // A full rewrite writes the header at the file's first byte, whether a remedy asked it or not.
        if (_rebuild && document.Reader.HeaderOffset > 0)
        {
            _losses.Add(new PdfRepairLoss(PdfRepairLossKind.LeadingBytes, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The {document.Reader.HeaderOffset} bytes before the header were dropped."), 0));
        }

        if (nulled > 0)
        {
            _losses.Add(new PdfRepairLoss(
                PdfRepairLossKind.Reference,
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{nulled} {(nulled == 1 ? "reference" : "references")} to an object the file lacks or could not read, left out of the dictionaries and the pages' arrays of content streams that held them, and written null in other arrays.")));
        }

        foreach (var report in saved)
        {
            var kind = report.Code.Value switch
            {
                PdfDiagnosticCodes.WriteDanglingReference => PdfRepairLossKind.Reference,
                PdfDiagnosticCodes.WriteUnreferencedDropped => PdfRepairLossKind.UnreferencedObjects,
                _ => (PdfRepairLossKind?)null,
            };

            if (kind is { } lost)
            {
                // Both counts are the save's, of the whole file: neither has a place in it.
                _losses.Add(new PdfRepairLoss(lost, report.Message));
            }
        }

        return _losses;
    }

    /// <summary>
    /// The page a <see cref="PdfRepairRemedyKind.NullReference"/> remedy takes content from: the one its finding locates, or
    /// the one that draws with the array of content streams it names.
    /// </summary>
    private int? PageOf(PdfRepairRemedy remedy) =>
        (int?)remedy.Finding.Location.PageIndex ??
        (remedy.Object is { } holder && _contentArrays is not null && _contentArrays.TryGetValue(holder.Number, out var page) ? page : null);

    /// <summary>The loss of what page <paramref name="page"/> drew with a reference to nothing, said once a page.</summary>
    internal static PdfRepairLoss PageLoss(int page) => new(
        PdfRepairLossKind.Reference,
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Page {page + 1} named an object the file lacks or could not read — its content, or a resource it draws with —: the reference was left out or written null, and what it named is not on the page."),
        null,
        PdfPageIndex.Create(page));

    /// <summary>
    /// Adds a loss for each report of the document's diagnostics from <paramref name="from"/> on that tells of content lost,
    /// placed on its page — reading the page tree when <paramref name="placing"/>, otherwise only through a walk already
    /// made —, and returns how many reports there were.
    /// </summary>
    private int Read(PdfDocument document, int from, ref OperationMonitor monitor, bool placing)
    {
        var read = document.Diagnostics;
        var count = read.Count;

        for (var i = from; i < count; i++)
        {
            var report = read[i];
            var kind = report.Code.Value switch
            {
                PdfDiagnosticCodes.StreamTruncated => PdfRepairLossKind.StreamData,
                PdfDiagnosticCodes.SyntaxTruncatedObject => PdfRepairLossKind.ObjectContent,
                // A rebuild writes the definition the reader kept and drops the others; a conservative repair copies the file's
                // bytes, every definition with them.
                PdfDiagnosticCodes.ObjectRedefined when _rebuild => PdfRepairLossKind.Definition,
                _ => (PdfRepairLossKind?)null,
            };

            if (kind is { } lost)
            {
                var position = report.Position < 0 ? (long?)null : report.Position;
                // Only a loss with a place in the file is placed on a page: one without, a redefinition among them, walks nothing.
                var page = position is { } at ? (placing ? Contents(document, ref monitor) : _contents)?.PageAt(at) : null;
                _losses.Add(new PdfRepairLoss(lost, report.Message, position, PdfPageIndex.From(page)));
            }
        }

        return count;
    }

    /// <summary>The pages' contents, read at the first loss that may touch a page, once a repair.</summary>
    private PageContents Contents(PdfDocument document, ref OperationMonitor monitor) => _contents ??= PageContents.Of(document, ref monitor);

    /// <summary>
    /// The pages whose content each object is, and where each object the file writes starts: built at the first loss that
    /// may touch a page, once a repair.
    /// </summary>
    internal sealed class PageContents
    {
        private readonly Dictionary<int, int> _pages;
        private readonly long[] _starts;
        private readonly int[] _numbers;

        private PageContents(Dictionary<int, int> pages, long[] starts, int[] numbers, long itemsWalked)
        {
            ItemsWalked = itemsWalked;
            _pages = pages;
            _starts = starts;
            _numbers = numbers;
        }

        /// <summary>
        /// The items of the arrays of content streams <see cref="Of"/> walked: each array once, written in a page or stored as an
        /// object of its own however many pages name it (#872).
        /// </summary>
        public long ItemsWalked { get; }

        /// <summary>
        /// Reads which page each content stream belongs to — the first page that draws it, whatever order the pages are met
        /// in — through the page tree's walk, bounded as a validation's is, and where each object the index places in the file
        /// starts.
        /// </summary>
        /// <remarks>
        /// An array of content streams stored as an object of its own is walked once, however many pages name it, for the first
        /// page that does (#872): walked once a page that names it, an array as many pages share, each naming it, costs the
        /// square of the pages. The pages hold it by number and generation until the walk of the tree is done.
        /// </remarks>
        public static PageContents Of(PdfDocument document, ref OperationMonitor monitor)
        {
            var pages = new Dictionary<int, int>(SeededComparer.Instance);
            var index = document.Reader.Index;
            Dictionary<(long Number, int Generation), int>? stored = null;
            var walked = 0L;

            foreach (var (number, page) in PageTreeWalk.Run(document).PageIndexes)
            {
                monitor.Check();

                if (!index.TryGet(number, out var entry) || entry.Kind == XRefEntryKind.Free ||
                    document.GetRecorded(new PdfObjectId(number, entry.Kind == XRefEntryKind.Regular ? entry.Generation : 0)) is not PdfDictionary dictionary)
                {
                    continue;
                }

                var contents = dictionary.GetRaw(PdfName.Contents);

                if (contents is PdfReference reference)
                {
                    Draws(pages, reference.Id.Number, page);
                    var key = ((long)reference.Id.Number, reference.Id.Generation);
                    stored ??= new(SeededComparer.Instance);

                    if (!stored.TryGetValue(key, out var first) || page < first)
                    {
                        stored[key] = page;
                    }
                }
                else if (contents is PdfArray array)
                {
                    walked += DrawsEach(pages, array, page);
                }
            }

            if (stored is not null)
            {
                foreach (var ((number, generation), page) in stored)
                {
                    monitor.Check();

                    if (document.GetRecorded(new PdfObjectId((int)number, generation)) is PdfArray array)
                    {
                        walked += DrawsEach(pages, array, page);
                    }
                }
            }

            var starts = new List<long>();
            var numbers = new List<int>();

            foreach (var (number, entry) in index)
            {
                monitor.Check();

                if (entry.Kind == XRefEntryKind.Regular)
                {
                    starts.Add(entry.Offset + document.Reader.HeaderOffset);
                    numbers.Add(number);
                }
            }

            var startArray = starts.ToArray();
            var numberArray = numbers.ToArray();
            Array.Sort(startArray, numberArray);
            return new PageContents(pages, startArray, numberArray, walked);
        }

        /// <summary>Gives the index of the page whose content object <paramref name="number"/> is, or null.</summary>
        public int? PageOf(int number) => _pages.TryGetValue(number, out var page) ? page : null;

        /// <summary>
        /// Gives the index of the page whose content holds <paramref name="position"/>: the object the file writes last before
        /// it, when that is a page's content; null otherwise.
        /// </summary>
        public int? PageAt(long position)
        {
            var found = Array.BinarySearch(_starts, position);

            // Not found, the complement of the next start's index: the object before it holds the position.
            var at = found >= 0 ? found : ~found - 1;
            return at >= 0 ? PageOf(_numbers[at]) : null;
        }

        /// <summary>
        /// Notes each content stream <paramref name="array"/> lists as drawn by page <paramref name="page"/>; returns the items
        /// walked.
        /// </summary>
        private static int DrawsEach(Dictionary<int, int> pages, PdfArray array, int page)
        {
            foreach (var item in array)
            {
                if (item is PdfReference part)
                {
                    Draws(pages, part.Id.Number, page);
                }
            }

            return array.Count;
        }

        private static void Draws(Dictionary<int, int> pages, int number, int page)
        {
            if (!pages.TryGetValue(number, out var drawn) || page < drawn)
            {
                pages[number] = page;
            }
        }
    }
}
