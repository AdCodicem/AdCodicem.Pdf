using System.Collections;
using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Documents;

/// <inheritdoc cref="IPdfPageCollection"/>
public sealed class PdfPageCollection : IPdfPageCollection
{
    private readonly PdfDocument _document;
    private PageList? _list;
    private long _state;

    /// <summary>
    /// What <see cref="PdfFileReader.WalkCutsAtBegin"/> was when the walks' guard cut a read of the walk that listed
    /// <see cref="_list"/>, or -1 when it cut none: such a list serves the walk it was read within alone (#984).
    /// </summary>
    private int _cutIn = -1;

    /// <summary>Whether the index was rebuilt when <see cref="_list"/> was walked, and when <see cref="_labels"/> were read.</summary>
    private (bool List, bool Labels) _rebuilt;
    private PdfPageLabels? _labels;
    private long _labelsState;

    internal PdfPageCollection(PdfDocument document) => _document = document;

    /// <summary>Gets how many pages the document has.</summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public int Count => List().Count;

    /// <summary>Gets the page at <paramref name="index"/>.</summary>
    /// <param name="index">The page's index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not less than <see cref="Count"/>.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public PdfPage this[PdfPageIndex index]
    {
        get
        {
            var list = List();
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((int)index, list.Count, nameof(index));
            return Make(list, index);
        }
    }

    /// <inheritdoc/>
    public PdfPageLabels Labels
    {
        get
        {
            var list = List();

            // Taken before the read, which may set the rebuild off half-way.
            var rebuilt = _document.Reader.IndexRebuilt;

            if (_labels is { } labels && _labelsState == _document.ChangeState && _rebuilt.Labels == rebuilt)
            {
                return labels;
            }

            // The state is kept once the labels are read: a read that throws leaves none to serve again.
            var read = PageLabelReader.Read(_document, list.Count);
            _labelsState = _document.ChangeState;
            _rebuilt.Labels = rebuilt;
            return _labels = read;
        }
    }

    /// <summary>Gives the pages, in order, each read when the enumeration reaches it.</summary>
    /// <returns>An enumerator over the pages.</returns>
    /// <exception cref="InvalidOperationException">The document changed since the enumeration started.</exception>
    public IEnumerator<PdfPage> GetEnumerator()
    {
        var list = List();
        var state = _document.ChangeState;

        for (var index = 0; ; index++)
        {
            if (_document.ChangeState != state)
            {
                throw new InvalidOperationException("The document changed while its pages were enumerated: enumerate them again.");
            }

            if (index >= list.Count)
            {
                yield break;
            }

            yield return Make(list, index);
        }
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    public PdfSaveResult Extract(
        Stream output, ReadOnlySpan<PdfPageIndex> indexes, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (indexes.IsEmpty)
        {
            throw new ArgumentException("No page is named: a document written needs one at least.", nameof(indexes));
        }

        _document.ThrowIfMarked();

        return PageAssemblyWriter.Write(
            [new PageAssemblyWriter.Part(_document, Numbers(indexes))],
            output,
            options,
            new OperationMonitor(progress, cancellationToken),
            AssemblySettings.For(options));
    }

    /// <summary>Gives the list of pages, walked again when the document changed or its index was rebuilt since it was walked.</summary>
    internal PageList Listed() => List();

    private PageGeometry EveryPage => new(_document, new ChangedPages.Every());

    private static int[] Numbers(ReadOnlySpan<PdfPageIndex> indexes)
    {
        var numbers = new int[indexes.Length];

        for (var i = 0; i < indexes.Length; i++)
        {
            numbers[i] = indexes[i];
        }

        return numbers;
    }

    /// <inheritdoc/>
    public void Rotate(PdfPageIndex index, PdfPageRotation turn)
    {
        // Before the page is read, as every edit of the pages: its object is written back whole.
        _document.SettleIndex();
        var page = this[index];

        if (page.Id is not { } id || _document.GetObject(id) is not PdfDictionary dictionary)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"Page {index} is no page object of its own, and cannot be turned alone: repair the document's page tree first."));
        }

        if (turn == PdfPageRotation.None)
        {
            return;
        }

        var turned = dictionary.Clone();
        turned.Set(PdfName.Rotate, PdfInteger.Create(page.Rotate.Then(turn).Value));
        _document.SetObject(id, turned);
        _document.Changes!.Note(PageChanges.Pages);
        Settle();
    }

    /// <summary>Puts what <paramref name="bring"/> gives on the pages <paramref name="pages"/> names, which gives what is put on a page after what was put on it before; not on its first page with <paramref name="skipFirst"/>.</summary>
    /// <remarks>Everything that refuses it comes before the first page is marked; <paramref name="bring"/> is called once the pages are known to take it. A page that has a mark in the file known as <paramref name="unlessIn"/>, where one is given, refuses it.</remarks>
    internal void Mark(PdfPageSelection pages, Func<ReadOnlyMemory<int>, Func<PageEdit.PlacedMarks, PageEdit.PlacedMarks>> bring, PdfMarkId? unlessIn = null, bool skipFirst = false)
    {
        var numbers = Markable(pages, skipFirst);

        if (numbers.Length == 0)
        {
            // A selection that names none of the document's pages, or a document that has none.
            return;
        }

        ThrowIfInFile(numbers, unlessIn);
        Array.Sort(numbers);
        _document.Mark(numbers, bring(numbers));
        Settle();
    }

    /// <summary>
    /// Puts <paramref name="numbering"/>'s numbers, from <paramref name="first"/>, on the pages it names, drawn with <paramref name="fonts"/>
    /// when the document is saved, and in their labels where it mirrors them; what breaks a claim of the document's is dealt with as <paramref name="conformance"/> says.
    /// </summary>
    /// <remarks>Everything that refuses it comes before the first page is marked. A page that has a mark in the file known as <paramref name="unlessIn"/>, where one is given, refuses it.</remarks>
    internal PdfBatesRange Number(PdfBatesNumbering numbering, PdfBatesNumber first, PdfFontRegistry fonts, PdfConformancePolicy conformance, PdfMarkId? unlessIn)
    {
        var pages = Markable(numbering.Pages, skipFirst: false);

        if (first.Value > long.MaxValue - pages.Length)
        {
            throw new OverflowException(string.Create(
                CultureInfo.InvariantCulture, $"No Bates number is left after the last of {pages.Length} pages numbered from {first.Value}: the highest is {long.MaxValue}."));
        }

        var range = new PdfBatesRange(first, pages.Length, numbering.Prefix, numbering.Digits, numbering.Suffix);

        if (range.Last is not { } last)
        {
            return range;
        }

        var isWidened = PageNumbers.DigitsOf(last.Value) > numbering.Digits;

        if (isWidened && numbering.Overflow == PdfBatesOverflow.Refuse)
        {
            throw new OverflowException(string.Create(
                CultureInfo.InvariantCulture, $"The last page's Bates number, {last.Value}, has more than the {numbering.Digits} digits of its numbering: pad to more (PaddedTo), or let it widen (WidenOnOverflow)."));
        }

        var numbers = new PageNumbers(pages, range);
        ThrowIfInFile(pages, unlessIn);
        _document.ThrowIfMarkedAs(numbering.Id, numbers.Pages);
        var judge = _document.Claims.JudgeOf(conformance);
        judge?.Judge(numbering);
        var (labeled, isReplaced) = numbering.PageLabels == PdfBatesPageLabels.Mirror ? LabelsNumbered(numbers) : (null, false);
        var labels = LabelWrite(labeled);
        _document.Mark(numbers.Pages, before => new PageEdit.PlacedMark(before, numbering, PageEdit.BroughtForms.None, fonts, conformance, numbers));
        _document.RequireOpacity(numbering);
        Write(labels);

        // After the labels, whose catalog the claim may have to be taken out of.
        if (judge is not null)
        {
            _document.Claims.Settle(judge, draws: false);
        }

        if (labeled is not null)
        {
            _document.Require(PdfVersionRequirements.PageLabels, "the page labels Bates numbers are mirrored in,");
        }

        if (isWidened)
        {
            // The first number of one digit more than the numbering has, or the first of all where it has them already.
            var over = 1L;

            for (var digit = 0; digit < numbering.Digits; digit++)
            {
                over *= 10;
            }

            var at = Math.Max(over - first.Value, 0);
            var page = PageOf(pages[at]);
            _document.Report(new PdfOperationEntry(
                PdfOperationCode.BatesWidened,
                string.Create(CultureInfo.InvariantCulture, $"From page {page} on, the Bates numbers have more than {numbering.Digits} digits: {range.TextOf(PdfBatesNumber.Create(first.Value + at))} is the first."),
                page));
        }

        if (isReplaced)
        {
            _document.Report(new PdfOperationEntry(
                PdfOperationCode.PageLabelsReplaced,
                string.Create(CultureInfo.InvariantCulture, $"Bates numbers replaced page labels, on each page numbered: {pages.Length} in all.")));
        }

        Settle();
        return range;
    }

    /// <summary>
    /// Gives the pages <paramref name="pages"/> names, but the document's first with <paramref name="skipFirst"/>: the number of each one's object, in the order
    /// of the pages, a page the tree lists twice, or the selection names twice, once.
    /// </summary>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="InvalidOperationException">A page is no object of its own.</exception>
    private int[] Markable(PdfPageSelection pages, bool skipFirst)
    {
        _document.ThrowIfDisposed();

        if (_document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: no mark is put on it, since the library cannot save it yet.");
        }

        // Before the pages are read, as every edit of them: each marked is written back whole.
        _document.SettleIndex();
        var indexes = pages.Resolve(_document, "The mark", "document", out _);
        Array.Sort(indexes);
        var list = List();
        var numbers = new List<int>(indexes.Length);
        var seen = new HashSet<int>(indexes.Length, SeededComparer.Instance);
        var catalog = (_document.Trailer.GetRaw(PdfName.Root) as PdfReference)?.Id.Number;

        foreach (var index in indexes)
        {
            if (skipFirst && index == 0)
            {
                continue;
            }

            var id = list[index].Id;

            if (!seen.Add(id.Number))
            {
                continue;
            }

            if (id.Number == catalog || _document.GetObject(id) is not PdfDictionary)
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Page {index} is no page object of its own, and cannot be marked: repair the document's page tree first."));
            }

            numbers.Add(id.Number);
        }

        return [.. numbers];
    }

    /// <summary>Refuses a mark where one of the pages whose objects <paramref name="pages"/> numbers has one in the file known as <paramref name="id"/>; none where it is null.</summary>
    /// <exception cref="InvalidOperationException">A page has one.</exception>
    private void ThrowIfInFile(int[] pages, PdfMarkId? id)
    {
        if (id is not { } refused)
        {
            return;
        }

        var asked = new HashSet<int>(pages, SeededComparer.Instance);
        using var file = new MarksInFile(_document);

        for (var index = 0; index < Count; index++)
        {
            // Each once, where the tree lists it twice.
            if (this[(PdfPageIndex)index] is { Id: { } own } page && asked.Remove(own.Number) && file.On(page).Contains(refused))
            {
                throw new InvalidOperationException(
                    $"Page {index} has a mark known as \"{refused.Value}\" already, which the options do not let another take the place of: remove it, name the other (KnownAs), or replace it (ReplaceMarks).");
            }
        }
    }

    /// <summary>
    /// The labels of the pages once those of <paramref name="numbers"/> have theirs, the others keeping the one they show, and whether the
    /// document had any.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document has no catalog that could hold them.</exception>
    private (PageLabelBuilder? Labels, bool HadLabels) LabelsNumbered(PageNumbers numbers)
    {
        if (!PageLabelEditor.CanWrite(_document))
        {
            throw new InvalidOperationException(
                "The trailer's /Root is no reference to a catalog dictionary: the document cannot hold the page labels the Bates numbers would be mirrored in.");
        }

        var list = List();
        var labels = PageLabelReader.Read(_document, list.Count, weigh: false);
        var builder = new PageLabelBuilder();

        for (var index = 0; index < list.Count; index++)
        {
            builder.Add(numbers.TryGetLabel(list[index].Id.Number, out var label) ? label : labels.LabelAt(index));
        }

        return (builder, labels.Ranges.Count > 0);
    }

    /// <summary>Gives the first place of the page whose object <paramref name="number"/> numbers.</summary>
    private PdfPageIndex PageOf(int number)
    {
        var list = List();
        var index = 0;

        while (list[index].Id.Number != number)
        {
            index++;
        }

        return (PdfPageIndex)index;
    }

    /// <summary>Gives the marks the pages have, once saved, in the order the pages show them.</summary>
    internal IReadOnlyList<PdfPlacedMark> FindMarks()
    {
        _document.ThrowIfDisposed();
        using var file = new MarksInFile(_document);
        var found = new List<PdfPlacedMark>();
        var pages = new Dictionary<PdfMarkId, List<PdfPageIndex>>();

        for (var i = 0; i < Count; i++)
        {
            foreach (var id in file.On(this[(PdfPageIndex)i]).Concat(Put(this[(PdfPageIndex)i])))
            {
                if (!pages.TryGetValue(id, out var those))
                {
                    pages.Add(id, those = []);
                    found.Add(new PdfPlacedMark(id, those.AsReadOnly()));
                }

                // The file may say a page has two of one name, and a mark put replaces the one of its name.
                if (those is [] || those[^1] != i)
                {
                    those.Add((PdfPageIndex)i);
                }
            }
        }

        return found;
    }

    /// <summary>Removes the mark known as <paramref name="id"/> from every page, and says how many had it.</summary>
    internal int Unmark(PdfMarkId id)
    {
        _document.ThrowIfDisposed();

        if (_document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: no mark is removed from it, since the library cannot save it yet.");
        }

        _document.SettleIndex();
        var count = 0;
        var changed = new Dictionary<int, bool>(SeededComparer.Instance);

        using (var file = new MarksInFile(_document))
        {
            for (var i = 0; i < Count; i++)
            {
                // Only a page that is an object of its own was marked.
                if (this[(PdfPageIndex)i] is { Id: { } own } page && file.On(page).Contains(id) is var isInFile && (isInFile || Put(page).Contains(id)))
                {
                    count++;
                    changed[own.Number] = isInFile;
                }
            }
        }

        if (count > 0)
        {
            _document.Unmark(changed, id);
            Settle();
        }

        return count;
    }

    /// <summary>Gives the names of the marks put on <paramref name="page"/> since the document was opened.</summary>
    private IEnumerable<PdfMarkId> Put(PdfPage page) =>
        page.Id is { } id && _document.Changes?.PageEdits.GetValueOrDefault(id.Number) is { } edit
            ? edit.InOrder().OfType<PageEdit.PlacedMark>().Select(static placed => placed.Mark.Id)
            : [];

    /// <summary>The marks pages have in the file, but for those removed since.</summary>
    private sealed class MarksInFile : IDisposable
    {
        private readonly PdfDocument _document;
        private readonly PageMarkReader _marks;
        private readonly bool _counts;
        private readonly long _reloaded;
        private long _weighed;

        public MarksInFile(PdfDocument document)
        {
            _document = document;
            _marks = new PageMarkReader(document.Reader, Weigh);
            _counts = !document.Reader.CountsReloads;
            _reloaded = document.Reader.ReloadingCost;

            if (_counts)
            {
                document.Reader.CountReloads();
            }
        }

        public IEnumerable<PdfMarkId> On(PdfPage page)
        {
            if (_marks.Of(page.Dictionary.GetRaw(PdfName.Contents)) is not PageMarkReader.Ours { Marks.Marks: var marks })
            {
                return [];
            }

            var removed = page.Id is { } id && _document.Changes?.PageEdits.GetValueOrDefault(id.Number) is { } edit
                ? edit.InOrder().OfType<PageEdit.RemovedMark>().Select(static done => done.Id).ToArray()
                : [];
            return marks.Select(static mark => mark.Id).OfType<PdfMarkId>().Where(known => !removed.Contains(known));
        }

        public void Dispose()
        {
            if (_counts)
            {
                _document.Reader.CountReloads(counting: false);
            }
        }

        private void Weigh(long size)
        {
            _weighed += size;

            if (_weighed + _document.Reader.ReloadingCost - _reloaded > PageContentScan.Most(_document.Reader.Guard))
            {
                throw _document.Reader.Guard.Refusal(PdfLimit.ContentCheck, "The marks of the document's pages, which name the same streams again and again, are more than may be read.");
            }
        }
    }

    /// <inheritdoc/>
    public IPdfPageGeometry Only(params PdfPageSelection pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        _document.SettleIndex();
        var list = List();
        return new PageGeometry(
            _document, new ChangedPages.Named(Array.ConvertAll(pages.Resolve(_document, "The selection", nameof(pages), out _), index => list[index].Id)));
    }

    /// <inheritdoc/>
    public void FitTo(PdfPageSize size, PdfPageFitOptions? options = null) => EveryPage.FitTo(size, options);

    /// <inheritdoc/>
    public void Crop(PdfCropArea area) => EveryPage.Crop(area);

    /// <inheritdoc/>
    public void SetBoxes(PdfPageBoxChanges boxes) => EveryPage.SetBoxes(boxes);

    /// <inheritdoc/>
    public void MoveOriginToZero() => EveryPage.MoveOriginToZero();

    /// <inheritdoc/>
    public void FoldUserUnit() => EveryPage.FoldUserUnit();

    /// <inheritdoc/>
    public void FlattenRotation() => EveryPage.FlattenRotation();

    /// <inheritdoc/>
    public void RemoveAt(params ReadOnlySpan<PdfPageIndex> indexes)
    {
        var list = Editable();
        var order = new int[indexes.Length];

        for (var at = 0; at < order.Length; at++)
        {
            order[at] = indexes[at];
        }

        Array.Sort(order);

        for (var at = 0; at < order.Length; at++)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(order[at], list.Count, nameof(indexes));

            if (at > 0 && order[at] == order[at - 1])
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Page {order[at]} is given twice."), nameof(indexes));
            }
        }

        if (order.Length == 0)
        {
            // Nothing to remove: the document stays as it is.
            return;
        }

        var removed = new Dictionary<int, int>(order.Length, SeededComparer.Instance);
        var pages = new PdfObjectId[order.Length];
        var slots = new PageList.Slot[order.Length];
        var editor = new PageTreeEditor(_document, list);
        var labels = LabelsToCarry(list.Count);
        var before = list.Count;

        for (var at = 0; at < order.Length; at++)
        {
            slots[at] = list[order[at]];
            removed[slots[at].Id.Number] = order[at];
            pages[at] = slots[at].Id;
        }

        // Every page found in its node before the first change, so that a refusal leaves the document as it was.
        editor.Check(slots);
        var labelWrite = LabelWrite(labels is null ? null : LabelsWithout(labels, order, before));

        // Each node's kids and the list taken out of in one pass, however many pages go (#1017).
        editor.TakeOut(slots);
        list.RemoveSlots(order);
        Settle();

        try
        {
            new PageReferenceCleaner(_document, list, removed).Clean();
        }
        finally
        {
            // The page objects go too: an update would otherwise leave pages no tree lists, which a validation reports. A
            // reference left to one, which no owner the cleaner knows holds or a guard the caller asked to throw stopped it
            // before, reads as null; the labels follow the pages, and the numbers taken for them are not left unused.
            foreach (var page in pages)
            {
                _document.RemoveObject(page);
            }

            Write(labelWrite);
            Moved();
        }
    }

    /// <inheritdoc/>
    public void Move(PdfPageIndex from, PdfPageIndex to)
    {
        var list = Editable();
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((int)from, list.Count, nameof(from));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((int)to, list.Count, nameof(to));

        if (from == to)
        {
            return;
        }

        var page = Make(list, from);
        var slot = list[from];
        var editor = new PageTreeEditor(_document, list);
        var labels = LabelsToCarry(list.Count);
        editor.Check(slot);
        editor.Check(list[to]);

        if (to + 1 < list.Count)
        {
            editor.Check(list[to + 1]);
        }

        var labelWrite = LabelWrite(labels is null ? null : LabelsMoved(labels, from, to, list.Count));
        var reference = editor.TakeOut(slot);
        list.RemoveSlot(from);
        var node = editor.PutIn(to, reference);

        if (node != slot.Node)
        {
            editor.Adopt(slot.Id, node, page);
        }

        list.InsertSlot(to, slot with { Node = node });
        Write(labelWrite);
        Moved();
    }

    /// <inheritdoc/>
    public void InsertBlank(PdfPageIndex index, PdfRectangle size)
    {
        var list = Editable();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)index, list.Count, nameof(index));

        var editor = new PageTreeEditor(_document, list);
        var labels = LabelsToCarry(list.Count);

        if (index < list.Count)
        {
            editor.Check(list[index]);
        }
        else if (list.Count > 0)
        {
            editor.Check(list[list.Count - 1]);
        }

        var node = editor.Target(index);
        var page = new PdfDictionary(4);
        page.Set(PdfName.Type, PdfName.Page);
        page.Set(PdfName.Parent, _document.ReferenceTo(list.NodeAt(node).Id));
        page.Set(PdfName.MediaBox, new PdfArray([Number(size.Left), Number(size.Bottom), Number(size.Right), Number(size.Top)]));
        page.Set(PdfName.Resources, new PdfDictionary(0));
        var target = list.NodeAt(node);

        // What the node above would give the page instead of its own size and rotation.
        if (target.CropBox >= 0)
        {
            page.Set(PdfName.CropBox, page.GetRaw(PdfName.MediaBox)!);
        }

        if (target.Rotate >= 0)
        {
            page.Set(PdfName.Rotate, PdfInteger.Zero);
        }

        // The page's number taken with those its labels need, all or none, before the first change (#935).
        var labelPlan = labels is null ? null : PageLabelEditor.Prepare(_document, LabelsInserted(labels, index, list.Count + 1));
        var numbered = _document.NumberObjects(1 + (labelPlan?.NewObjects ?? 0));
        _document.SetObject(numbered[0], page);
        var reference = _document.ReferenceTo(numbered[0]);
        editor.PutIn(index, reference);
        list.InsertSlot(index, new PageList.Slot(reference.Id, -1, node));
        Write((labelPlan, numbered[1..]));
        Moved();
    }

    /// <inheritdoc/>
    public void Insert(PdfPageIndex index, IPdfDocument source, PdfAssemblyPartOptions? part = null, PdfPageInsertOptions? options = null)
    {
        var from = PdfDocument.Of(source);
        _document.ThrowIfDisposed();
        from.ThrowIfDisposed();

        if (ReferenceEquals(from, _document))
        {
            throw new ArgumentException("The pages come from this document: move them (Move), or insert them from another one.", nameof(source));
        }

        from.ThrowIfMarked();
        part ??= PdfAssemblyPartOptions.Default;
        options ??= PdfPageInsertOptions.Default;
        from.SettleIndex();
        var pages = PdfAssembler.Select(part, from, 1, nameof(part));

        // The pages listed from here on are the ones the insertion goes into: an edit made while it reads, from a callback,
        // refuses it (PageInsertion.Insert).
        var list = Editable();
        var state = _document.ChangeState;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)index, list.Count, nameof(index));
        var editor = new PageTreeEditor(_document, list);

        if (index < list.Count)
        {
            editor.Check(list[index]);
        }
        else if (list.Count > 0)
        {
            editor.Check(list[list.Count - 1]);
        }

        var settings = new AssemblySettings
        {
            PageLabels = options.PageLabels,
            SignedParts = options.SignedParts,
            CertifiedParts = options.CertifiedParts,
            FieldCollision = options.FieldCollisions,
            Structure = options.Structure,
            FieldGroupNames = [null, part.FieldGroupName],
            Pruning = options.PruneResources ? ResourcePruning.Partial : ResourcePruning.None,
        };

        var slots = PageInsertion.Insert(_document, list, state, editor, index, from, pages, part, settings);
        list.InsertSlots(index, slots);
        Moved();
    }

    /// <inheritdoc/>
    public void InsertImage(PdfPageIndex index, PdfImageSource source, PdfImagePageOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source.Value, nameof(source));
        _document.SettleIndex();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)index, Count, nameof(index));
        var image = ImageDocument.Open(source, options ?? PdfImagePageOptions.Default, _document.Options.Limits, default);

        try
        {
            Insert(index, image.Document);
        }
        catch
        {
            image.Document.Dispose();
            throw;
        }

        // The save reads the image's data from it: it stays open as long as this document does.
        _document.Own(image.Document);

        foreach (var finding in image.Findings)
        {
            _document.Report(new PdfOperationEntry(finding.Code, finding.Message, (PdfPageIndex)(index + (finding.Frame ?? 0)), Part: 1));
        }
    }

    /// <inheritdoc/>
    public void AddBlank(PdfRectangle size)
    {
        _document.SettleIndex();
        InsertBlank(PdfPageIndex.Create(Count), size);
    }

    /// <summary>
    /// Plans the write of <paramref name="kept"/>, the labels an edit leaves, and takes the numbers it needs, before the edit's
    /// first change: a refusal to number them leaves the document as it was (#935). Nothing for no labels: the catalog holds none.
    /// </summary>
    private (PageLabelEditor.Plan? Plan, PdfObjectId[] Numbered) LabelWrite(PageLabelBuilder? kept)
    {
        if (kept is null)
        {
            return (null, []);
        }

        var plan = PageLabelEditor.Prepare(_document, kept);
        return (plan, _document.NumberObjects(plan.NewObjects));
    }

    /// <summary>Writes the labels <see cref="LabelWrite"/> planned, once the edit changed the pages.</summary>
    private void Write((PageLabelEditor.Plan? Plan, PdfObjectId[] Numbered) write)
    {
        if (write.Plan is { } plan)
        {
            PageLabelEditor.Write(_document, plan, write.Numbered);
        }
    }

    /// <summary>The labels of the pages that stay once the pages <paramref name="order"/> names, of <paramref name="before"/>, are removed.</summary>
    private static PageLabelBuilder LabelsWithout(PdfPageLabels labels, int[] order, int before)
    {
        // Each page that stays keeps its label.
        var builder = new PageLabelBuilder();

        for (int index = 0, next = 0; labels.Ranges.Count > 0 && index < before; index++)
        {
            if (next < order.Length && order[next] == index)
            {
                next++;
            }
            else
            {
                builder.Add(labels.LabelAt(index));
            }
        }

        return builder;
    }

    /// <summary>The labels of the <paramref name="count"/> pages once page <paramref name="from"/> moved to <paramref name="to"/>.</summary>
    private static PageLabelBuilder LabelsMoved(PdfPageLabels labels, int from, int to, int count)
    {
        // The page moved takes its label along; each other keeps its own.
        var builder = new PageLabelBuilder();

        for (var index = 0; labels.Ranges.Count > 0 && index < count; index++)
        {
            var rest = index < to ? index : index - 1;
            builder.Add(labels.LabelAt(index == to ? from : rest < from ? rest : rest + 1));
        }

        return builder;
    }

    /// <summary>The labels of the <paramref name="count"/> pages once a page is inserted at <paramref name="index"/>.</summary>
    private static PageLabelBuilder LabelsInserted(PdfPageLabels labels, int index, int count)
    {
        // The page inserted continues the label of the page before it; first, it has none.
        var builder = new PageLabelBuilder();

        for (var at = 0; labels.Ranges.Count > 0 && at < count; at++)
        {
            builder.Add(
                at < index ? labels.LabelAt(at)
                : at > index ? labels.LabelAt(at - 1)
                : index == 0 ? PageLabel.Empty
                : labels.LabelAt(index - 1).After(1));
        }

        return builder;
    }

    /// <summary>
    /// Gives the labels an edit carries with the pages, unweighed against the guard, since an edit makes no label's text:
    /// null where the catalog holds no <c>/PageLabels</c>, and none where it holds a tree with no key within the pages, which
    /// the edit then removes, so that no page added later shows a label no page showed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The catalog holds labels the edit could not write back.</exception>
    private PdfPageLabels? LabelsToCarry(int pages)
    {
        if (_document.Catalog?.GetRaw(PageLabelReader.PageLabels) is null)
        {
            return null;
        }

        if (!PageLabelEditor.CanWrite(_document))
        {
            throw new InvalidOperationException(
                "The catalog holds page labels, but the trailer's /Root is no reference to a catalog dictionary: an edit could not write the labels back with their pages.");
        }

        return PageLabelReader.Read(_document, pages, weigh: false);
    }

    /// <summary>Gives the list of pages, refusing a tree an edit cannot change in place.</summary>
    private PageList Editable()
    {
        // Before the pages are listed: the first change would settle the index, and the list walked again after a rebuild would
        // not be the one the edit is made in.
        _document.SettleIndex();
        var list = List();

        if (!list.Regular || list.NodeCount == 0)
        {
            throw new InvalidOperationException(list.NodeCount == 0
                ? "The document has no page tree node to edit: its catalog names no /Pages node."
                : "The page tree lists a node or a page twice, holds a kid that is no page, or writes a node or a page inside another object: an edit cannot change it in place. Repair the document first (PdfRepairer), which derives the tree again.");
        }

        return list;
    }

    /// <summary>Keeps the list as the edit left it: the change it recorded is the list's own.</summary>
    private void Settle() => _state = _document.ChangeState;

    /// <summary>Settles the list after an edit that moved, removed or added a page: a full rewrite writes a fresh tree.</summary>
    private void Moved()
    {
        _document.Changes!.MovePages();
        Settle();
    }

    /// <summary>Writes a coordinate as an integer where it is one, as a real otherwise.</summary>
    internal static PdfObject Number(double value) =>
        value == Math.Floor(value) && Math.Abs(value) < 1e15 ? PdfInteger.Create((long)value) : new PdfReal(value);

    /// <summary>
    /// Gives the list of pages, walking the tree again when the document changed since it was walked, when its index was rebuilt
    /// since, which may find the pages it had none for (#1232), or when the walks' guard cut a read of that walk and the walk of
    /// the library it read within has ended (#984).
    /// </summary>
    /// <remarks>
    /// A walk's guard cuts a read within one of the library's walks alone, and the walk that met the cut is refused once it
    /// sees it; a list read through the cut holds a page as missing where the file holds one, so it serves that walk alone,
    /// known by the cuts counted when it began. Outside any walk, and within a later one, the count
    /// <see cref="PdfFileReader.WalkCutsAtBegin"/> gives has passed the cut, and is another.
    /// </remarks>
    private PageList List()
    {
        var reader = _document.Reader;

        // Taken before the walk, which may set the rebuild off half-way.
        var rebuilt = reader.IndexRebuilt;

        if (_list is { } list && _state == _document.ChangeState && _rebuilt.List == rebuilt && (_cutIn < 0 || reader.WalkCutsAtBegin == _cutIn))
        {
            return list;
        }

        list = new PageList(_document.ObjectCount, reader.CacheCapacity);
        var cuts = reader.WalkCuts;
        var walk = PageTreeWalk.Run(_document, list);

        // Kept once walked: a walk that throws leaves no list to serve again.
        _state = _document.ChangeState;
        _rebuilt.List = rebuilt;
        _cutIn = reader.WalkCuts != cuts ? reader.WalkCutsAtBegin : -1;

        if (walk.Partial)
        {
            // A guard cut the tree, or lost a kid: an edit writing back what was read would drop what was not.
            list.MarkIrregular();
        }

        if (list.Cut)
        {
            _document.Diagnostics.RecordWarning(
                PdfDiagnosticCode.PagesRepeatsCut,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The page tree lists nodes or pages again past the {_document.ObjectCount} objects the index holds: its pages are listed up to the {list.Count}th, the rest left out."));
        }

        return _list = list;
    }

    private PdfPage Make(PageList list, int index)
    {
        var slot = list[index];

        if (slot.IsBlank || Read(list, slot.Id, slot.Held) is not { } page)
        {
            return PdfPage.StandIn(index);
        }

        var node = slot.Node >= 0 ? list.NodeAt(slot.Node) : PageList.Node.None;
        return new PdfPage(
            index,
            page,
            new PdfPage.Inherited(
                Value(list, page, PageList.InheritableKey.MediaBox, PdfName.MediaBox, node.MediaBox),
                Value(list, page, PageList.InheritableKey.CropBox, PdfName.CropBox, node.CropBox),
                Value(list, page, PageList.InheritableKey.Rotate, PdfName.Rotate, node.Rotate),
                Value(list, page, PageList.InheritableKey.Resources, PdfName.Resources, node.Resources)),
            slot.Id.Number > 0 ? slot.Id : null);
    }

    /// <summary>Gives the resources the nodes above the page at <paramref name="index"/> would give it, whether it has its own or not; null for none.</summary>
    internal PdfObject? ResourcesAbove(int index)
    {
        var list = List();
        var slot = list[index];
        return slot.Node < 0 ? null : Value(list, new PdfDictionary(0), PageList.InheritableKey.Resources, PdfName.Resources, list.NodeAt(slot.Node).Resources);
    }

    /// <summary>Gives the resources the page at <paramref name="index"/> takes from a node above it; null where it has its own, or none.</summary>
    internal PageMove.NodeResources? InheritedResources(PageList list, int index)
    {
        var slot = list[index];

        return slot.Node >= 0 && list.NodeAt(slot.Node).Resources is >= 0 and var giver
            && Read(list, slot.Id, slot.Held) is { } page && PdfPage.Present(page.GetRaw(PdfName.Resources)) is null
            && Value(list, page, PageList.InheritableKey.Resources, PdfName.Resources, giver) is { } given
                ? new PageMove.NodeResources(giver, given)
                : null;
    }

    /// <summary>
    /// Gives the page's own value of <paramref name="name"/>, or that of node <paramref name="giver"/> above it, which the list
    /// keeps for the pages made after it below that node (#937).
    /// </summary>
    private PdfObject? Value(PageList list, PdfDictionary page, PageList.InheritableKey key, PdfName name, int giver)
    {
        if (PdfPage.Present(page.GetRaw(name)) is { } own)
        {
            return own;
        }

        if (giver < 0)
        {
            return null;
        }

        if (list.TryRecall(key, giver, out var given))
        {
            return given;
        }

        var reader = _document.Reader;
        var cuts = reader.WalkCuts;
        var node = list.NodeAt(giver);
        given = Read(list, node.Id, node.Held) is { } dictionary ? PdfPage.Present(dictionary.GetRaw(name)) : null;

        // A value read through the walks' guard's cut is the walk's, and the walk that met it is refused: kept, it would stand
        // for the node's after the walk ends.
        if (reader.WalkCuts == cuts)
        {
            list.Recall(key, giver, given);
        }

        return given;
    }

    /// <summary>Reads the dictionary of object <paramref name="id"/>, or the one held at <paramref name="held"/>.</summary>
    private PdfDictionary? Read(PageList list, PdfObjectId id, int held) =>
        held >= 0
            ? list.HeldAt(held)
            : _document.GetObject(id) switch
            {
                PdfDictionary dictionary => dictionary,
                PdfStream stream => stream.Dictionary,
                _ => null,
            };
}
