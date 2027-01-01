using System.Collections;
using System.Globalization;
using AdCodicem.Pdf.Annotations;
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
    /// <remarks>Everything that refuses it comes before the first page is marked; <paramref name="settle"/>, which may refuse it as well and gives its form, is called once the pages are known to take it, and <paramref name="bring"/> then. A page that has a mark in the file known as <paramref name="mark"/>, where one is given, refuses it, or, with <paramref name="replaces"/>, has it replaced.</remarks>
    internal void Mark(PdfPageSelection pages, Func<ReadOnlyMemory<int>, MarkForm> settle, Func<ReadOnlyMemory<int>, Func<PageEdit.PlacedMarks, PageEdit.PlacedMarks>> bring, PdfMark? mark = null, bool replaces = false, bool skipFirst = false)
    {
        var named = Markable(pages, skipFirst);

        if (named.Length == 0)
        {
            // A selection that names none of the document's pages, or a document that has none.
            return;
        }

        var replaced = InFile(named, mark, replaces);
        var numbers = NumbersOf(named);
        Array.Sort(numbers);
        Replace(replaced, named[0].Index, mark, settle(numbers), named.Length, () => _document.Mark(numbers, bring(numbers)));
    }

    /// <summary>
    /// Puts <paramref name="numbering"/>'s numbers, from <paramref name="first"/>, on the pages it names, drawn with <paramref name="fonts"/>
    /// when the document is saved, and in their labels where it mirrors them; what breaks a claim of the document's is dealt with as <paramref name="conformance"/> says.
    /// </summary>
    /// <remarks>Everything that refuses it comes before the first page is marked. A page that has a mark in the file known as the numbering is refuses it, or, with <paramref name="replaces"/>, has it replaced.</remarks>
    internal PdfBatesRange Number(PdfBatesNumbering numbering, PdfBatesNumber first, PdfFontRegistry fonts, PdfConformancePolicy conformance, bool replaces)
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

        var numbers = new PageNumbers(NumbersOf(pages), range);
        var replaced = InFile(pages, numbering, replaces);
        _document.ThrowIfMarkedAs(numbering.Id, numbers.Pages);
        var judge = _document.Claims.JudgeOf(conformance);
        judge.Judge(numbering);
        var form = MarkLayers.Judge(_document, numbering, judge);
        var (labeled, isReplaced) = numbering.PageLabels == PdfBatesPageLabels.Mirror ? LabelsNumbered(numbers) : (null, false);
        var labels = LabelWrite(labeled);
        var widened = isWidened ? Widened(numbering, first, range, pages) : null;
        Replace(replaced, pages[0].Index, numbering, form, pages.Length, () =>
        {
            var forms = MarkLayers.Bring(_document, numbering, form, widened is null ? PageEdit.BroughtForms.None : new PageEdit.BroughtForms([], [widened], []));
            _document.Claims.Settle(judge, draws: PageEdit.Draws(numbering));
            var annotations = MarkAnnotations.Put(_document, numbering, form, forms.Groups, numbers.Pages);
            _document.Mark(numbers.Pages, before => new PageEdit.PlacedMark(before, numbering, forms, fonts, conformance, numbers, PiecePages.None, annotations));
        });
        Write(labels);

        if (labeled is not null)
        {
            _document.Require(PdfVersionRequirements.PageLabels, "the page labels Bates numbers are mirrored in,");
        }

        if (widened is not null)
        {
            _document.Carry(widened);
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
    /// Puts <paramref name="exhibit"/> on the pages of <paramref name="pieces"/>, drawn with <paramref name="fonts"/> when the document is saved, and inserts their
    /// separator pages where it has any and the file has none; what the file has of it on them goes, and what breaks a claim is dealt with, as <paramref name="options"/> say.
    /// </summary>
    /// <remarks>Everything that refuses it comes before the first change.</remarks>
    internal PdfStampedPiece[] Stamp(PdfExhibitStamp exhibit, PdfPiece[] pieces, PdfFontRegistry fonts, PdfStampOptions options)
    {
        var selected = Array.ConvertAll(pieces, piece => Markable(piece.Pages, skipFirst: false, nameof(pieces)));

        if (pieces.Length == 0)
        {
            return [];
        }

        var (stamped, inFile, indexes) = StampedInFile(exhibit.Id, selected);
        var owners = new Dictionary<int, int>(SeededComparer.Instance);
        var counted = new (PdfPiece Piece, int Count)[pieces.Length];
        var places = new List<(int Page, int Piece, int Place)>();
        var starts = new int[pieces.Length];

        for (var i = 0; i < pieces.Length; i++)
        {
            // A separator of an earlier stamping is no page of its piece.
            var pages = Array.FindAll(selected[i], page => !inFile.Contains(page.Number));

            if (pages.Length == 0)
            {
                throw new ArgumentException($"Piece {pieces[i].Number} has no page in the document.", nameof(pieces));
            }

            (counted[i], starts[i]) = ((pieces[i], pages.Length), pages[0].Index);

            for (var at = 0; at < pages.Length; at++)
            {
                if (!owners.TryAdd(pages[at].Number, i))
                {
                    throw new ArgumentException(
                        $"Pieces {pieces[owners[pages[at].Number]].Number} and {pieces[i].Number} share the page at index {pages[at].Index}: a page is of one piece.", nameof(pieces));
                }

                if (at == 0 || exhibit.Extent == PdfExhibitExtent.EveryPage || exhibit.PageNumbers is not null)
                {
                    places.Add((pages[at].Number, i, at + 1));
                }
            }
        }

        var separators = SeparatorsBefore(starts, inFile);

        // Those the pieces were divided by, and are no more: one within a piece would say another's number there.
        var lost = selected.SelectMany(NumbersOf).Where(page => inFile.Contains(page) && !separators.ContainsKey(page)).ToHashSet(SeededComparer.Instance);
        int[] named = [.. owners.Keys, .. lost, .. exhibit.Separators is null ? Enumerable.Empty<int>() : separators.Keys];
        _document.ThrowIfMarkedAs(exhibit.Id, named);
        var replaced = InFile(Array.ConvertAll(named, page => new ListedPage(page, indexes[page])), exhibit, options.ReplacesMarks);
        var judge = _document.Claims.JudgeOf(options.Conformance);
        judge.Judge(exhibit);
        var form = MarkLayers.Judge(_document, exhibit, judge);
        Replace(replaced, starts[0], exhibit, form, exhibit.Separators is null ? owners.Count : 2 * owners.Count, Edit);

        Settle();
        return Located(pieces, owners, separators);

        void Edit()
        {
            if (exhibit.Separators is not null)
            {
                // In the document's order, whatever the pieces'.
                var order = Enumerable.Range(0, pieces.Length).Except(separators.Values, SeededComparer.Instance).OrderBy(piece => starts[piece]).ToArray();
                var inserted = order.Length > 0 ? InsertBlanks(Array.ConvertAll(order, piece => SeparatorBefore(starts[piece]))) : [];

                for (var at = 0; at < order.Length; at++)
                {
                    separators.Add(inserted[at], order[at]);
                }

                places.AddRange(separators.Select(static separator => (separator.Key, separator.Value, 0)));
            }

            var marked = new PiecePages(places, counted);

            // Those of an earlier stamping this one says nothing in the place of.
            var stale = owners.Keys.Where(stamped.Contains).Except(places.Select(static place => place.Page), SeededComparer.Instance).Concat(lost).ToHashSet(SeededComparer.Instance);

            if (stale.Count > 0)
            {
                _document.UnmarkInFile(stale, exhibit.Id);
            }

            var forms = MarkLayers.Bring(_document, exhibit, form, PageEdit.BroughtForms.None);
            _document.Claims.Settle(judge, draws: PageEdit.Draws(exhibit));
            var annotations = MarkAnnotations.Put(_document, exhibit, form, forms.Groups, marked.Pages);
            _document.Mark(marked.Pages, before => new PageEdit.PlacedMark(before, exhibit, forms, fonts, options.Conformance, PageNumbers.None, marked, annotations));
        }
    }

    /// <summary>
    /// Gives those of the pages <paramref name="selected"/> names, and of the pages before each, where a separator is, that the file has the mark known as
    /// <paramref name="id"/> on, by their objects' numbers: all of them, and those that are separators its call inserted; and the index of each page looked at.
    /// </summary>
    private (HashSet<int> Marked, HashSet<int> Separators, Dictionary<int, int> Indexes) StampedInFile(PdfMarkId id, ListedPage[][] selected)
    {
        using var file = new MarksInFile(_document);
        var marked = new HashSet<int>(SeededComparer.Instance);
        var separators = new HashSet<int>(SeededComparer.Instance);
        var indexes = new Dictionary<int, int>(SeededComparer.Instance);

        foreach (var (_, index) in selected.SelectMany(static pages => pages))
        {
            Look(index);

            if (index > 0)
            {
                Look(index - 1);
            }
        }

        return (marked, separators, indexes);

        void Look(int index)
        {
            if (List()[index].Id.Number is > 0 and var number && indexes.TryAdd(number, index) && file.On(this[(PdfPageIndex)index]).FirstOrDefault(mark => mark.Id == id) is { } mark)
            {
                _ = marked.Add(number);
                _ = mark.IsSeparator && separators.Add(number);
            }
        }
    }

    /// <summary>Gives those of <paramref name="separators"/> the page before one of <paramref name="starts"/>, the pieces' first, is: by the number of its object, whose piece it is before.</summary>
    private Dictionary<int, int> SeparatorsBefore(int[] starts, HashSet<int> separators)
    {
        var list = List();
        var before = new Dictionary<int, int>(SeededComparer.Instance);

        for (var piece = 0; piece < starts.Length; piece++)
        {
            if (starts[piece] > 0 && list[starts[piece] - 1].Id.Number is var number && separators.Contains(number))
            {
                // A tree may list it twice.
                _ = before.TryAdd(number, piece);
            }
        }

        return before;
    }

    /// <summary>Gives where each of <paramref name="pieces"/> is, whose pages <paramref name="owners"/> gives by their objects' numbers, and <paramref name="separators"/> their separators.</summary>
    private PdfStampedPiece[] Located(PdfPiece[] pieces, Dictionary<int, int> owners, Dictionary<int, int> separators)
    {
        var list = List();
        var pages = Array.ConvertAll(pieces, static _ => new List<PdfPageIndex>());
        var before = new PdfPageIndex?[pieces.Length];

        for (var index = 0; index < list.Count; index++)
        {
            // Taken out once met: a page the tree lists twice is one page.
            if (owners.Remove(list[index].Id.Number, out var piece))
            {
                pages[piece].Add((PdfPageIndex)index);
            }
            else if (separators.TryGetValue(list[index].Id.Number, out piece))
            {
                before[piece] = (PdfPageIndex)index;
            }
        }

        return [.. pieces.Select((piece, i) => new PdfStampedPiece(piece, pages[i], before[i]))];
    }

    /// <summary>Gives the separator before page <paramref name="index"/>: what a reader sees of that page, blank, upright, in its unit.</summary>
    private BlankPage SeparatorBefore(int index)
    {
        var page = this[(PdfPageIndex)index];
        var seen = PageMatrix.ToDisplay(page.CropBox, page.Rotate, page.UserUnit).Apply(page.CropBox);
        return new BlankPage(index, new PdfRectangle(0, 0, Side(seen.Width), Side(seen.Height)), page.UserUnit);

        // Without what the arithmetic adds in the last digits.
        double Side(double length) => Math.Round(length / page.UserUnit, 8);
    }

    /// <summary>Gives the pages <paramref name="pages"/> names, in the document's order, each once.</summary>
    /// <exception cref="Diagnostics.PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="InvalidOperationException">One is no page object of its own.</exception>
    internal PdfPageIndex[] Named(PdfPageSelection pages) => Array.ConvertAll(Markable(pages, skipFirst: false), static page => (PdfPageIndex)page.Index);

    /// <summary>
    /// Gives the pages <paramref name="pages"/> names, but the document's first with <paramref name="skipFirst"/>, in the order
    /// of the pages, a page the tree lists twice, or the selection names twice, once.
    /// </summary>
    /// <param name="pages">The pages.</param>
    /// <param name="skipFirst">Whether the document's first page is left out.</param>
    /// <param name="name">The argument a refusal names.</param>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="InvalidOperationException">A page is no object of its own.</exception>
    private ListedPage[] Markable(PdfPageSelection pages, bool skipFirst, string name = "document")
    {
        _document.ThrowIfDisposed();

        if (_document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: no mark is put on it, since the library cannot save it yet.");
        }

        // Before the pages are read, as every edit of them: each marked is written back whole.
        _document.SettleIndex();
        var indexes = pages.Resolve(_document, "The mark", name, out _);
        Array.Sort(indexes);
        var list = List();
        var named = new List<ListedPage>(indexes.Length);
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
                    $"The page at index {index} is no page object of its own, and cannot be marked: repair the document's page tree first."));
            }

            named.Add(new ListedPage(id.Number, index));
        }

        return list.Regular ? [.. named] : FirstListed(named);
    }

    /// <summary>Gives <paramref name="named"/>, each where the tree lists it first: it may list a page twice, and the selection name another place.</summary>
    private ListedPage[] FirstListed(List<ListedPage> named)
    {
        var list = List();
        var first = new Dictionary<int, int>(SeededComparer.Instance);

        for (var index = 0; index < list.Count; index++)
        {
            _ = first.TryAdd(list[index].Id.Number, index);
        }

        return [.. named.Select(page => page with { Index = first[page.Number] })];
    }

    /// <summary>Gives the numbers of the objects of <paramref name="pages"/>.</summary>
    private static int[] NumbersOf(ListedPage[] pages) => Array.ConvertAll(pages, static page => page.Number);

    /// <summary>Says from which page the numbers have more digits than <paramref name="numbering"/> pads them to, for as long as they are on a page.</summary>
    private static PageEdit.Carried Widened(PdfBatesNumbering numbering, PdfBatesNumber first, PdfBatesRange range, ListedPage[] pages)
    {
        // The first number of one digit more than the numbering has, or the first of all where it has them already.
        var over = 1L;

        for (var digit = 0; digit < numbering.Digits; digit++)
        {
            over *= 10;
        }

        var at = Math.Max(over - first.Value, 0);
        var page = (PdfPageIndex)pages[at].Index;
        return new PageEdit.Carried(
            [new PdfOperationEntry(
                PdfOperationCode.BatesWidened,
                string.Create(CultureInfo.InvariantCulture, $"From the page at index {page} on, the Bates numbers have more than {CountText.Of(numbering.Digits, "digit", "digits")}: {range.TextOf(PdfBatesNumber.Create(first.Value + at))} is the first."),
                page)],
            null,
            [],
            []);
    }

    /// <summary>
    /// Refuses a mark where one of <paramref name="pages"/> has one in the file known as <paramref name="mark"/> is, unless it
    /// <paramref name="replaces"/> it, and gives what goes with the marks replaced beside the page's content; nothing where it is null.
    /// </summary>
    /// <exception cref="InvalidOperationException">A page has one.</exception>
    private Replaced InFile(ListedPage[] pages, PdfMark? mark, bool replaces)
    {
        var replaced = new Replaced([], [], new(SeededComparer.Instance));

        if (mark is not { Id: var known })
        {
            return replaced;
        }

        // The save replaces one in a page's content by one there: only the layers it brought are to be known.
        var isRead = !replaces || mark.Visibility != PdfVisibility.EverywhereAlike || LayerRemoval.HasLayers(_document);

        using var file = new MarksInFile(_document);

        // Those alone: a caller that marks each page by a call of its own would otherwise have every page read at each. In the document's order.
        foreach (var index in pages.Select(static page => page.Index).Order())
        {
            var page = this[(PdfPageIndex)index];
            var annotations = Array.FindAll(file.AnnotationsOn(page, isAddedTo: mark.Visibility != PdfVisibility.EverywhereAlike), annotation => annotation.Mark.Id == known);
            var inContent = isRead ? file.InContentOf(page).Where(mark => mark.Id == known).ToArray() : [];

            foreach (var had in inContent.Concat(annotations.Select(static annotation => annotation.Mark)))
            {
                if (!replaces)
                {
                    throw new InvalidOperationException(
                        $"The page at index {index} has a mark known as \"{known.Value}\" already, which the options do not let another take the place of: remove it, name the other (KnownAs), or replace it (ReplaceMarks).");
                }

                file.AddLayers(had, replaced.Layers);
            }

            if (inContent.Length > 0)
            {
                replaced.InContent[page.Id!.Value.Number] = true;
            }

            replaced.Annotations.AddRange(annotations.Select(annotation => (page.Id!.Value, annotation.Annotation)));
        }

        return replaced;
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

    /// <summary>Gives the marks the pages have, once saved, in the order the pages show them.</summary>
    internal IReadOnlyList<PdfPlacedMark> FindMarks()
    {
        _document.ThrowIfDisposed();

        // Before the pages are counted: reading one could rebuild the index, and leave fewer.
        _document.SettleIndex();
        using var file = new MarksInFile(_document);
        var found = new List<PdfPlacedMark>();
        var pages = new Dictionary<PdfMarkId, List<PdfPageIndex>>();

        for (var i = 0; i < Count; i++)
        {
            foreach (var id in file.IdsOn(this[(PdfPageIndex)i]).Concat(Put(this[(PdfPageIndex)i])))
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
        var replaced = new Replaced([], [], new(SeededComparer.Instance));

        using (var file = new MarksInFile(_document))
        {
            for (var i = 0; i < Count; i++)
            {
                // Only a page that is an object of its own was marked.
                if (this[(PdfPageIndex)i] is not { Id: { } own } page)
                {
                    continue;
                }

                var inContent = file.InContentOf(page).Where(mark => mark.Id == id).ToArray();
                var annotations = Array.FindAll(file.AnnotationsOn(page), annotation => annotation.Mark.Id == id);
                var isPut = Put(page).Contains(id);

                if (inContent.Length > 0 || isPut)
                {
                    replaced.InContent[own.Number] = inContent.Length > 0;
                }

                if (inContent.Length + annotations.Length > 0 || isPut)
                {
                    count++;
                }

                foreach (var mark in inContent.Concat(annotations.Select(static annotation => annotation.Mark)))
                {
                    file.AddLayers(mark, replaced.Layers);
                }

                replaced.Annotations.AddRange(annotations.Select(annotation => (own, annotation.Annotation)));
            }
        }

        if (count > 0)
        {
            _document.Unmark(replaced.InContent, id, replaced.Layers, replaced.Annotations);
            Settle();
        }

        return count;
    }

    /// <summary>Gives the names of the marks put on <paramref name="page"/> since the document was opened.</summary>
    private IEnumerable<PdfMarkId> Put(PdfPage page) =>
        page.Id is { } id && _document.Changes?.PageEdits.GetValueOrDefault(id.Number) is { } edit
            ? edit.InOrder().OfType<PageEdit.PlacedMark>().Where(placed => !placed.Annotations.TryGet(id.Number, out var put) || _document.GetObject(put.Annotation) is PdfDictionary).Select(static placed => placed.Mark.Id)
            : [];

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
            try
            {
                // Before what the pages held is taken out of the structure: it is then as the marks left it, and may be what it was before them.
                _document.TakeMarksOutOfStructure(pages);
            }
            finally
            {
                new PageReferenceCleaner(_document, list, removed).Clean();
            }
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

            _document.ForgetMarks(pages);

            // The catalog alone changed, whose layers it may have taken out.
            Settle();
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
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)index, Editable().Count, nameof(index));
        _ = InsertBlanks([new BlankPage(index, size, UserUnit: 1)]);
    }

    /// <summary>Inserts <paramref name="blanks"/>, one at least, in the order of the pages they go before, no two before the same.</summary>
    /// <returns>The number of each one's object.</returns>
    /// <remarks>Everything that refuses it comes before the first change.</remarks>
    private int[] InsertBlanks(BlankPage[] blanks)
    {
        var list = Editable();
        var editor = new PageTreeEditor(_document, list);
        var labels = LabelsToCarry(list.Count);

        if (list.Count > 0)
        {
            editor.Check(Array.ConvertAll(blanks, blank => list[Math.Min(blank.Index, list.Count - 1)]));
        }

        var nodes = Array.ConvertAll(blanks, blank => editor.Target(blank.Index));

        // The pages' numbers taken with those their labels need, all or none, before the first change (#935).
        var labelPlan = labels is null ? null : PageLabelEditor.Prepare(_document, LabelsInserted(labels, blanks, list.Count));
        var numbered = _document.NumberObjects(blanks.Length + (labelPlan?.NewObjects ?? 0));

        // From the last, so that those before it are still where they were counted.
        for (var at = blanks.Length - 1; at >= 0; at--)
        {
            _document.SetObject(numbered[at], BlankIn(list.NodeAt(nodes[at]), blanks[at]));
            var reference = _document.ReferenceTo(numbered[at]);
            editor.PutIn(blanks[at].Index, reference);
            list.InsertSlot(blanks[at].Index, new PageList.Slot(reference.Id, -1, nodes[at]));
        }

        Write((labelPlan, numbered[blanks.Length..]));
        Moved();
        return [.. numbered[..blanks.Length].Select(static id => id.Number)];
    }

    /// <summary>Makes <paramref name="blank"/>, a page of <paramref name="node"/>.</summary>
    private PdfDictionary BlankIn(PageList.Node node, BlankPage blank)
    {
        var size = blank.Size;
        var page = new PdfDictionary(4);
        page.Set(PdfName.Type, PdfName.Page);
        page.Set(PdfName.Parent, _document.ReferenceTo(node.Id));
        page.Set(PdfName.MediaBox, new PdfArray([Number(size.Left), Number(size.Bottom), Number(size.Right), Number(size.Top)]));
        page.Set(PdfName.Resources, new PdfDictionary(0));

        if (blank.UserUnit != 1)
        {
            page.Set(PdfName.UserUnit, Number(blank.UserUnit));
        }

        // What the node above would give the page instead of its own size and rotation.
        if (node.CropBox >= 0)
        {
            page.Set(PdfName.CropBox, page.GetRaw(PdfName.MediaBox)!);
        }

        if (node.Rotate >= 0)
        {
            page.Set(PdfName.Rotate, PdfInteger.Zero);
        }

        return page;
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

    /// <summary>The labels of the <paramref name="count"/> pages once <paramref name="blanks"/> are inserted among them.</summary>
    private static PageLabelBuilder LabelsInserted(PdfPageLabels labels, BlankPage[] blanks, int count)
    {
        // A page inserted continues the label of the page before it; first, it has none.
        var builder = new PageLabelBuilder();
        var next = 0;

        for (var at = 0; labels.Ranges.Count > 0 && at <= count; at++)
        {
            if (next < blanks.Length && blanks[next].Index == at)
            {
                builder.Add(at == 0 ? PageLabel.Empty : labels.LabelAt(at - 1).After(1));
                next++;
            }

            if (at < count)
            {
                builder.Add(labels.LabelAt(at));
            }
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

    /// <summary>
    /// Notes that the edits made since the document was at <paramref name="before"/> wrote no node of the tree, and listed no page: the list walked then stands, which an edit for
    /// each page of a document would otherwise have walked again each time.
    /// </summary>
    internal void Stand(long before)
    {
        if (_state == before)
        {
            Settle();
        }
    }

    /// <summary>
    /// Makes <paramref name="edit"/>, which puts <paramref name="mark"/> in the place of what is <paramref name="replaced"/>, and takes out what went with that; neither
    /// where either fails.
    /// </summary>
    /// <param name="replaced">What goes.</param>
    /// <param name="near">The first page marked, from which the layers still used are looked for.</param>
    /// <param name="mark">The mark; null for what a caller draws.</param>
    /// <param name="form">The form it is put in.</param>
    /// <param name="count">How many pages it goes on.</param>
    /// <param name="edit">The edit.</param>
    private void Replace(Replaced replaced, int near, PdfMark? mark, MarkForm form, int count, Action edit)
    {
        var isElsewhere = mark is { Visibility: not PdfVisibility.EverywhereAlike };

        var isTagged = form == MarkForm.Annotation && AnnotationTag.IsTagged(_document);

        // What may refuse a page once another was changed: a structure that takes no element more, a file that brings a page or an image, pages put in to separate.
        // The change set is copied for those alone, and one page is asked before anything is changed: a caller that marks each page by a call of its own would
        // otherwise have it copied at each.
        var isTakenFirst = replaced.Annotations.Count > 0 || (isElsewhere && replaced.InContent.Count > 0);

        if (isTakenFirst)
        {
            // An annotation of a page, its appearance, its element and what a list of its page becomes, beside the layers and what they are listed in.
            _document.ThrowIfNotNumbered((8L * count) + 1000);
        }

        var mayFail = (isTagged && count > 1)
            || (isTakenFirst && _document.Reader.Guard.ThrowsOnLimit)
            || (isTakenFirst
                && (mark is PdfExhibitStamp || (mark is PdfStamp stamp && stamp.Elements.Any(static element => element is PdfStampPage or PdfStampImage))));
        PdfDocument.ChangesMark? before = mayFail ? _document.MarkChanges() : null;

        if (isTagged && !mayFail && this[(PdfPageIndex)near] is { Id: { } id } page)
        {
            _ = AnnotationTag.For(_document, id, page.Dictionary);
        }

        try
        {
            HashSet<int> edited = new(replaced.InContent.Keys.Concat(replaced.Annotations.Select(static taken => taken.Page.Number)), SeededComparer.Instance);
            LayerRemoval.WithAll(_document, replaced.Layers, near, edited, () =>
            {
                if (replaced.Annotations.Count > 0)
                {
                    var state = _document.ChangeState;
                    MarkAnnotations.Remove(_document, replaced.Annotations);
                    _document.Changes!.Note(PageChanges.Annotations);

                    // The pages are those they were, and what their annotations ask of the structure no more than it was: both would be read again for what comes.
                    Settle();
                    _document.Annotations.Placed(state);
                }

                if (isElsewhere && replaced.InContent.Count > 0)
                {
                    // Not replaced in its place: what comes may be no part of the content.
                    _document.UnmarkInFile(replaced.InContent.Keys, mark!.Id);
                    Settle();
                }

                edit();

                // Before the layers still used are looked for, which reads pages: the tree would be walked again for each call.
                Settle();
            });
            Settle();
        }
        catch when (before is not null)
        {
            _document.RestoreChanges(before.Value);
            throw;
        }
    }

    /// <summary>Settles the list after an edit that moved, removed or added a page: a full rewrite writes a fresh tree.</summary>
    private void Moved()
    {
        _document.Changes!.MovePages();
        Settle();
    }

    /// <summary>Writes a coordinate as an integer where it is one, as a real otherwise.</summary>
    internal static PdfObject Number(double value) =>
        value == Math.Floor(value) && Math.Abs(value) < 1e15 ? PdfInteger.Create((long)value) : new PdfReal(value);

    /// <summary>Gives the list as the index stands: a walk that has it rebuilt half-way is made again, so that a page counted is a page there is.</summary>
    private PageList List()
    {
        var rebuilt = _document.Reader.IndexRebuilt;
        var list = Walked();
        return _document.Reader.IndexRebuilt == rebuilt ? list : Walked();
    }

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
    private PageList Walked()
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

        list.CutByGuard = walk.CutByGuard;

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

    /// <summary>What the marks of the file that are removed or replaced are.</summary>
    /// <param name="Layers">The layers they brought.</param>
    /// <param name="Annotations">The annotations they are, and the page each is on.</param>
    /// <param name="InContent">The pages, by the number of each one's object, and whether the mark is in the content the file gives it.</param>
    private sealed record Replaced(HashSet<PdfObjectId> Layers, List<(PdfObjectId Page, PdfObjectId Annotation)> Annotations, Dictionary<int, bool> InContent);

    /// <summary>A page of the document a mark goes on.</summary>
    /// <param name="Number">The number of its object.</param>
    /// <param name="Index">Its index; the first, where the tree lists it twice.</param>
    private readonly record struct ListedPage(int Number, int Index);
}
