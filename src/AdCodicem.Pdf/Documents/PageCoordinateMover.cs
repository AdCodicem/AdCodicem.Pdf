using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using Shape = AdCodicem.Pdf.Documents.SharedMoves.Shape;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Moves what holds a coordinate of a page whose geometry changed, along with the page: its annotations, the destinations that name it
/// — of links, actions, outline items, the open action and named destinations —, its articles' beads and the bounding boxes of the logical
/// structure, the patterns its content draws with and the bounding boxes of its property lists. What holds coordinates the library does not move is reported (<see cref="PdfOperationCode.AnnotationNotTransformed"/>).
/// </summary>
/// <remarks>
/// <para>
/// An object is entered once, by the object its chain of references ends at, whatever number of owners share it: a loop ends, a
/// coordinate moves once. What annotations and pages share is written once for those that move alike (<see cref="SharedMoves"/>). References are followed from a list rather than by recursion, which goes no deeper
/// than the containers one object writes in another, bounded by the parser.
/// </para>
/// <para>
/// Nothing is copied until a value changes: an object read from the file is read-only (ADR 59), and the one a value is written in is
/// recorded whole in the change set.
/// </para>
/// </remarks>
internal sealed class PageCoordinateMover
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AdditionalActions = PdfName.Get("AA");
    private static readonly PdfName Appearances = PdfName.Get("AP");
    private static readonly PdfName AppearanceCharacteristics = PdfName.Get("MK");
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName BBox = PdfName.Get("BBox");
    private static readonly PdfName Border = PdfName.Get("Border");
    private static readonly PdfName BorderStyle = PdfName.Get("BS");
    private static readonly PdfName Contents = PdfName.Get("Contents");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName FitBH = PdfName.Get("FitBH");
    private static readonly PdfName FitBV = PdfName.Get("FitBV");
    private static readonly PdfName FitH = PdfName.Get("FitH");
    private static readonly PdfName FitR = PdfName.Get("FitR");
    private static readonly PdfName FitV = PdfName.Get("FitV");
    private static readonly PdfName FreeText = PdfName.Get("FreeText");
    private static readonly PdfName GoTo = PdfName.Get("GoTo");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Layout = PdfName.Get("Layout");
    private static readonly PdfName Matrix = PdfName.Get("Matrix");
    private static readonly PdfName Measure = PdfName.Get("Measure");
    private static readonly PdfName N = PdfName.Get("N");
    private static readonly PdfName NeedAppearances = PdfName.Get("NeedAppearances");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName Registration = PdfName.Get("LGIDict");
    private static readonly PdfName O = PdfName.Get("O");
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName Pattern = PdfName.Get("Pattern");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName Properties = PdfName.Get("Properties");
    private static readonly PdfName R = PdfName.Get("R");
    private static readonly PdfName Rotate = PdfName.Get("Rotate");
    private static readonly PdfName Rect = PdfName.Get("Rect");
    private static readonly PdfName RectDifferences = PdfName.Get("RD");
    private static readonly PdfName RichContents = PdfName.Get("RC");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName StructureDestination = PdfName.Get("SD");
    private static readonly PdfName Threads = PdfName.Get("Threads");
    private static readonly PdfName ThreeD = PdfName.Get("3D");
    private static readonly PdfName Viewports = PdfName.Get("VP");
    private static readonly PdfName W = PdfName.Get("W");
    private static readonly PdfName Widget = PdfName.Get("Widget");
    private static readonly PdfName XYZ = PdfName.Get("XYZ");

    /// <summary>The keys of an annotation that hold points, one after another.</summary>
    private static readonly PdfName[] PointKeys = [PdfName.Get("QuadPoints"), PdfName.Get("Vertices"), PdfName.Get("L"), PdfName.Get("CL")];

    /// <summary>The keys of an annotation that hold lists of points.</summary>
    private static readonly PdfName[] PathKeys = [PdfName.Get("InkList"), PdfName.Get("Path")];

    /// <summary>The keys of an annotation that hold lengths: a leader line's three, and a caption's offset along its line and from it.</summary>
    private static readonly PdfName[] LengthKeys = [PdfName.Get("LL"), PdfName.Get("LLE"), PdfName.Get("LLO"), PdfName.Get("CO")];

    private readonly PdfDocument _document;
    private readonly PageList _list;
    private readonly Dictionary<PdfObjectId, PageMove> _moves;
    private readonly DestinationOperands _operands = new();
    private readonly ChainEnds _ends = new();
    private readonly HashSet<PdfObjectId> _entered = [];
    private readonly Stack<(PdfObjectId Id, Kind Kind, PagePosition Page)> _pending = new();

    /// <summary>The page of each element that names none itself.</summary>
    private readonly ElementPages _pages;

    /// <summary>Which fields hold text.</summary>
    private readonly FieldTexts _texts;

    /// <summary>The move each annotation, and each list of them, was entered with: one a page lists again moves with the first.</summary>
    private readonly Dictionary<PdfObjectId, PageMove> _listed = [];

    /// <summary>What annotations and pages share, as each move writes it.</summary>
    private readonly SharedMoves _shared;

    /// <summary>The dictionaries of appearances gone over, by how many quarters the annotations that share each turn.</summary>
    private readonly HashSet<(long Dictionary, int Quarters)> _gone = new(SeededComparer.Instance);

    /// <summary>
    /// How the annotations that show each appearance turn, a bit for each number of quarters, with the first page that turns one: kept when
    /// a page turns.
    /// </summary>
    private readonly Dictionary<PdfObjectId, (int Turns, int? Page)> _shown = [];

    /// <summary>Whether a page turns.</summary>
    private bool _turns;

    /// <summary>The object being entered, which a report names.</summary>
    private PdfObjectId? _current;

    /// <summary>Whether a viewer draws the form's fields again, from what they say rather than from their appearances.</summary>
    private bool _drawnAnew;

    /// <summary>Initializes a mover for the pages <paramref name="moves"/> names by their objects, among those of <paramref name="list"/>.</summary>
    public PageCoordinateMover(PdfDocument document, PageList list, Dictionary<PdfObjectId, PageMove> moves)
    {
        _document = document;
        _shared = new SharedMoves(document);
        _pages = new ElementPages(_ends);
        _texts = new FieldTexts(_ends);
        _list = list;
        _moves = moves;
    }

    /// <summary>What an object is read as: what of it holds coordinates, or leads to what does.</summary>
    private enum Kind
    {
        Catalog,
        NamesDictionary,
        NameNode,
        NameNodes,
        NamedValues,
        OldDestinations,
        Outline,
        OpenAction,
        Destination,
        StructureDestination,
        Action,
        Events,
        Page,
        Annotations,
        Annotation,
        ArticleThreads,
        ArticleThread,
        Bead,
        Element,
        Attributes,
    }

    /// <summary>Moves every coordinate of the pages, and reports what is left as it was.</summary>
    public void Move()
    {
        // The pages moved first: an annotation that a page left as it is lists too, which no valid file writes, moves with the other.
        foreach (var (id, move) in _moves)
        {
            _turns |= move.Matrix.Quarters != 0;
            Enter(id, Kind.Page, move);
        }

        _drawnAnew = _document.Catalog.GetDictionary(AcroForm).GetBoolean(NeedAppearances, false);
        Drain();

        for (var index = 0; index < _list.Count; index++)
        {
            if (_list[index].Id is { Number: > 0 } id && !_moves.ContainsKey(id))
            {
                Enter(id, Kind.Page, new PagePosition.Still(index));
                Drain();
            }
        }

        if (_document.Trailer.GetRaw(PdfName.Root) is PdfReference root)
        {
            _ = Follow(root, Kind.Catalog, PagePosition.Unmoved);
            Drain();
        }

        foreach (var (appearance, (turns, page)) in _shown)
        {
            if (page is { } index && !int.IsPow2(turns))
            {
                _document.Report(new PdfOperationEntry(
                    PdfOperationCode.AppearanceCopied,
                    "An appearance annotations shared was copied: they do not all turn alike.",
                    PdfPageIndex.Create(index),
                    appearance));
            }
        }
    }

    private void Enter(PdfObjectId id, Kind kind, PagePosition page) => _pending.Push((id, kind, page));

    private void Drain()
    {
        while (_pending.TryPop(out var item))
        {
            if (_document.GetObject(item.Id) is not { } value)
            {
                continue;
            }

            _current = item.Id;
            _pages.Begin();
            var moved = Moved(value, item.Kind, item.Page);

            if (!ReferenceEquals(moved, value))
            {
                _document.SetObject(item.Id, moved);
            }
        }
    }

    /// <summary>
    /// Gives what <paramref name="raw"/> becomes: itself for a reference, whose object is entered later unless it was already, and itself for
    /// what holds nothing to move.
    /// </summary>
    private PdfObject Follow(PdfObject raw, Kind kind, PagePosition page)
    {
        if (raw is not PdfReference reference)
        {
            return Moved(raw, kind, page);
        }

        if (_ends.Of(reference) is var end && _entered.Add(end))
        {
            Enter(end, kind, page);
        }

        return raw;
    }

    private PdfObject Moved(PdfObject value, Kind kind, PagePosition page) => (kind, value) switch
    {
        (Kind.Catalog, PdfDictionary catalog) => Catalog(catalog),
        (Kind.NamesDictionary, PdfDictionary names) => new Edit(names).Follow(this, PdfName.Dests, Kind.NameNode).Result,
        (Kind.NameNode, PdfDictionary node) =>
            new Edit(node).Follow(this, PdfName.Kids, Kind.NameNodes).Follow(this, PdfName.Names, Kind.NamedValues).Result,
        (Kind.NameNodes, PdfArray nodes) => Each(nodes, Kind.NameNode, page),
        (Kind.NamedValues, PdfArray pairs) => Each(pairs, Kind.Destination, page, first: 1, step: 2),
        (Kind.OldDestinations, PdfDictionary destinations) => EachValue(destinations, Kind.Destination),
        (Kind.Outline, PdfDictionary item) => new Edit(item)
            .Follow(this, Next, Kind.Outline)
            .Follow(this, PdfName.First, Kind.Outline)
            .Follow(this, Dest, Kind.Destination)
            .Follow(this, A, Kind.Action).Result,
        (Kind.OpenAction, PdfArray destination) => Destination(destination, structure: false),
        (Kind.OpenAction or Kind.Action, PdfDictionary action) => Action(action),
        (Kind.Action, PdfArray actions) => Each(actions, Kind.Action, page),
        (Kind.Events, PdfDictionary events) => EachValue(events, Kind.Action),
        (Kind.Destination or Kind.StructureDestination, PdfArray destination) => Destination(destination, kind == Kind.StructureDestination),
        (Kind.Destination, PdfDictionary destination) =>
            new Edit(destination).Follow(this, D, Kind.Destination).Follow(this, StructureDestination, Kind.StructureDestination).Result,
        (Kind.Page, PdfDictionary dictionary) => Page(dictionary, page),
        (Kind.Annotations, PdfArray annotations) => Annotations(annotations, page),
        (Kind.Annotation, PdfDictionary annotation) => Annotation(annotation, page),
        (Kind.ArticleThreads, PdfArray threads) => Each(threads, Kind.ArticleThread, page),
        (Kind.ArticleThread, PdfDictionary thread) => new Edit(thread).Follow(this, F, Kind.Bead).Result,
        (Kind.Bead, PdfDictionary bead) => Bead(bead),
        (Kind.Element, PdfArray elements) => Each(elements, Kind.Element, page),
        (Kind.Element, PdfDictionary element) => Element(element, page),
        (Kind.Attributes, PdfArray attributes) => Each(attributes, Kind.Attributes, page),
        (Kind.Attributes, PdfDictionary attributes) => Attributes(attributes, page),

        // An object that is not what its owner names it for holds nothing to move.
        _ => value,
    };

    private PdfArray Each(PdfArray items, Kind kind, PagePosition page, int first = 0, int step = 1)
    {
        PdfArray? copy = null;

        for (var at = first; at < items.Count; at += step)
        {
            var moved = Follow(items[at], kind, page);

            if (!ReferenceEquals(moved, items[at]))
            {
                (copy ??= items.Clone()).Set(at, moved);
            }
        }

        return copy ?? items;
    }

    private PdfDictionary EachValue(PdfDictionary dictionary, Kind kind)
    {
        var edit = new Edit(dictionary);

        foreach (var (key, _) in dictionary)
        {
            edit = edit.Follow(this, key, kind);
        }

        return edit.Result;
    }

    // ---- The document ----

    private PdfDictionary Catalog(PdfDictionary catalog) => new Edit(catalog)
        .Follow(this, PdfName.Dests, Kind.OldDestinations)
        .Follow(this, PdfName.Names, Kind.NamesDictionary)
        .Follow(this, PdfName.Outlines, Kind.Outline)
        .Follow(this, OpenAction, Kind.OpenAction)
        .Follow(this, AdditionalActions, Kind.Events)
        .Follow(this, Threads, Kind.ArticleThreads)
        .Follow(this, PdfName.StructTreeRoot, Kind.Element).Result;

    private PdfDictionary Action(PdfDictionary action)
    {
        var edit = new Edit(action).Follow(this, Next, Kind.Action);

        // Only a go-to action names a page of this document: a remote one names another's, whose coordinates stay.
        return action.GetName(S) == GoTo
            ? edit.Follow(this, D, Kind.Destination).Follow(this, StructureDestination, Kind.StructureDestination).Result
            : edit.Result;
    }

    private PdfDictionary Bead(PdfDictionary bead)
    {
        var edit = new Edit(bead).Follow(this, N, Kind.Bead);
        return bead.GetRaw(P) is { } page && MoveOf(page) is { } move ? edit.Set(R, Box(bead.GetRaw(R), move.Matrix)).Result : edit.Result;
    }

    // ---- Destinations ----

    private PdfArray Destination(PdfArray destination, bool structure)
    {
        if (destination.Count < 2 || MoveOf(structure ? _pages.Of(destination[0]) : destination[0]) is not { Matrix: var matrix } ||
            _operands.Read(destination[1]) is not PdfName fit)
        {
            return destination;
        }

        if (fit == XYZ)
        {
            var (x, y) = (Operand(2), Operand(3));
            return With((2, matrix.X(x, y)), (3, matrix.Y(x, y)));
        }

        if (fit == FitH || fit == FitBH)
        {
            var y = Operand(2);
            return matrix.ExchangesAxes ? Turned(fit == FitH ? FitV : FitBV, matrix.X(y: y)) : With((2, matrix.Y(y: y)));
        }

        if (fit == FitV || fit == FitBV)
        {
            var x = Operand(2);
            return matrix.ExchangesAxes ? Turned(fit == FitV ? FitH : FitBH, matrix.Y(x)) : With((2, matrix.X(x)));
        }

        if (fit == FitR && Operand(2) is { } left && Operand(3) is { } bottom && Operand(4) is { } right && Operand(5) is { } top)
        {
            var box = matrix.Apply(new PdfRectangle(left, bottom, right, top));
            return With((2, box.Left), (3, box.Bottom), (4, box.Right), (5, box.Top));
        }

        return destination;

        double? Operand(int at) => at < destination.Count ? _operands.Read(destination[at]).AsNumber() : null;

        PdfArray With(params ReadOnlySpan<(int At, double? Value)> operands)
        {
            var copy = destination.Clone();

            foreach (var (at, operand) in operands)
            {
                if (at < copy.Count)
                {
                    copy.Set(at, operand is { } number ? Coordinate(number) : PdfNull.Instance);
                }
            }

            return copy;
        }

        PdfArray Turned(PdfName name, double? operand)
        {
            var copy = With((2, operand));
            copy.Set(1, name);
            return copy;
        }
    }

    /// <summary>Gives how the page <paramref name="value"/> names moves, by its object or by its index; null for one that does not.</summary>
    private PageMove? MoveOf(PdfObject? value)
    {
        var id = value switch
        {
            PdfReference reference => reference.Id,
            PdfInteger { Value: >= 0 } index when index.Value < _list.Count => _list[(int)index.Value].Id,
            _ => default(PdfObjectId?),
        };
        return id is { } named && _moves.TryGetValue(named, out var move) ? move : null;
    }

    /// <summary>Gives what the change does to the page <paramref name="value"/> names.</summary>
    private PagePosition PositionOf(PdfObject value) => MoveOf(value) ?? PagePosition.Unmoved;

    // ---- Annotations ----

    private PdfDictionary Page(PdfDictionary dictionary, PagePosition page)
    {
        var edit = new Edit(dictionary);

        if (page is PageMove move)
        {
            if (dictionary.GetRaw(Viewports).AsArray() is { Count: > 0 })
            {
                Report(move, "The page's viewports, which measure what is drawn on it, keep the coordinates they had.");
            }

            if (dictionary.GetRaw(Registration)?.Resolve() is PdfDictionary or PdfArray)
            {
                Report(move, "The page's geographic registration keeps the coordinates it had.");
            }

            edit = edit.Set(PdfName.Resources, Resources(dictionary, move));
        }

        if (dictionary.GetRaw(PdfName.Annots) is PdfReference list && !IsFirst(list, page) && list.Resolve() is PdfArray { Count: > 0 })
        {
            Report(page, "The page shares its list of annotations with another page: what pages share moves once, with that one, and lies where it puts it.");
        }

        return edit
            .Follow(this, PdfName.Annots, Kind.Annotations, page)
            .Follow(this, AdditionalActions, Kind.Events).Result;
    }

    /// <summary>
    /// Gives the page resources of its own whose patterns move with it, and the bounding boxes of its property lists: both are placed in the
    /// page's own space, whatever transformation its content sets (ISO 32000-1, 8.7.2 and 14.8.2.2). A pattern that a form names is placed in
    /// the form's, and follows it.
    /// </summary>
    private PdfObject? Resources(PdfDictionary page, PageMove move)
    {
        return move.Inherited is { } given && given.Value is not PdfReference
            ? _shared.Move(new PdfObjectId(given.Node), given.Value, Shape.NodeResources, move.Matrix, Moved)
            : _shared.Move(move.Inherited?.Value ?? page.GetRaw(PdfName.Resources), Shape.Resources, move.Matrix, Moved);

        PdfObject? Moved(PdfObject raw)
        {
            if (raw.AsDictionary() is not { } resources)
            {
                return null;
            }

            var patterns = _shared.Move(resources.GetRaw(Pattern), Shape.Patterns, move.Matrix, Patterns);
            var lists = _shared.Move(resources.GetRaw(Properties), Shape.PropertyLists, move.Matrix, PropertyLists);

            if (patterns is null && lists is null)
            {
                return null;
            }

            _shared.Count(resources);
            return new Edit(resources).Set(Pattern, patterns).Set(Properties, lists).Result;
        }

        PdfDictionary? Patterns(PdfObject raw) => raw.AsDictionary() is { Count: > 0 } patterns
            ? EachShared(patterns, Shape.Pattern, move.Matrix, pattern => Followed(pattern, move.Matrix))
            : null;

        PdfDictionary? PropertyLists(PdfObject raw) =>
            raw.AsDictionary() is { } lists && EachShared(lists, Shape.PropertyList, move.Matrix, PropertyList) is var moved && !ReferenceEquals(moved, lists) ? moved : null;

        // A layer is known by its object, which a copy would not be.
        PdfDictionary? PropertyList(PdfObject raw)
        {
            if (raw.Resolve() is not PdfDictionary list || list.GetName(PdfName.Type) is { Value: "OCG" or "OCMD" } || Box(list.GetRaw(BBox), move.Matrix) is not { } box)
            {
                return null;
            }

            _shared.Count(list);
            return new Edit(list).Set(BBox, box).Result;
        }
    }

    /// <summary>Gives a pattern, or an appearance, whose matrix is followed by <paramref name="matrix"/>; null for what is neither.</summary>
    private PdfObject? Followed(PdfObject raw, PageMatrix matrix)
    {
        var value = raw.Resolve();

        if (((value as PdfStream)?.Dictionary ?? value as PdfDictionary) is not { } original)
        {
            return null;
        }

        var written = original.GetArray(Matrix) is { Count: 6 } array && Numbers(array) is [var a, var b, var c, var d, var e, var f]
            ? new PageMatrix(a, b, c, d, e, f)
            : PageMatrix.Identity;
        var followed = written.Then(matrix);
        _shared.Count(original, (value as PdfStream)?.Data.Length ?? 0);
        _shared.Count(SharedMoves.ContainerValues + 6);
        var dictionary = original.Clone();

        // Not rounded as a coordinate is: a scale multiplies them. Plus zero, for a turn writes no -0.
        dictionary.Set(Matrix, new PdfArray(
            ((double[])[followed.A, followed.B, followed.C, followed.D, followed.E, followed.F]).Select(number => PdfPageCollection.Number(Math.Round(PageMatrix.Held(number), 10) + 0.0))));
        return value is PdfStream stream ? new PdfStream(dictionary, stream.Data) : dictionary;
    }

    /// <summary>Gives a dictionary whose values that move are written moved, each once for all that share it.</summary>
    private PdfDictionary EachShared(PdfDictionary values, Shape shape, PageMatrix matrix, Func<PdfObject, PdfObject?> move)
    {
        _shared.Count(values);
        var edit = new Edit(values);

        foreach (var (key, value) in values)
        {
            edit = edit.Set(key, _shared.Move(value, shape, matrix, move));
        }

        return edit.Result;
    }

    /// <summary>Moves the annotations of a page, and reports those that moved otherwise, with another page that lists them.</summary>
    private PdfArray Annotations(PdfArray annotations, PagePosition page)
    {
        var isTold = false;

        foreach (var annotation in annotations)
        {
            // Each is looked at, for the page to be the first of those no other lists; the entry names one of the others.
            if (annotation is PdfReference reference && !IsFirst(reference, page) && !isTold && reference.Resolve() is PdfDictionary)
            {
                isTold = true;
                Report(page, "The page shares this annotation, at least, with another page: what pages share moves once, with that one, and lies where it puts it.", _ends.Of(reference));
            }
        }

        return Each(annotations, Kind.Annotation, page);
    }

    /// <summary>
    /// Whether <paramref name="page"/> is the first to list an annotation, or a list of them, or moves as the first does: an object moves once.
    /// </summary>
    private bool IsFirst(PdfReference listed, PagePosition page)
    {
        var id = _ends.Of(listed);
        var matrix = page is PageMove { Matrix: var own } ? own : PageMatrix.Identity;

        if (_entered.Contains(id))
        {
            return matrix == (_listed.TryGetValue(id, out var first) ? first.Matrix : PageMatrix.Identity);
        }

        if (page is PageMove move)
        {
            _ = _listed.TryAdd(id, move);
        }

        return true;
    }

    private PdfDictionary Annotation(PdfDictionary annotation, PagePosition page)
    {
        var edit = new Edit(annotation)
            .Follow(this, A, Kind.Action)
            .Follow(this, AdditionalActions, Kind.Events)
            .Follow(this, Dest, Kind.Destination);

        if (page is not PageMove move)
        {
            Show(annotation);
            return edit.Result;
        }

        var matrix = move.Matrix;
        var quarters = matrix.Quarters;

        if (quarters != 0 && UprightAnnotation.Is(annotation) && Corners(annotation.GetRaw(Rect)) is { } upright)
        {
            // A viewer keeps it upright, hung from its upper left corner: only that corner moves, and the rest keeps its distance to it.
            var (x, y) = matrix.Apply(upright.Left, upright.Top);
            matrix = PageMatrix.Translation(x - upright.Left, y - upright.Top);
            quarters = 0;
        }

        Show(annotation, quarters, move.Index);

        if (quarters != 0)
        {
            edit = edit
                .Set(Appearances, TurnedAppearances(annotation.GetRaw(Appearances), quarters))
                .Set(AppearanceCharacteristics, TurnedCharacteristics(annotation, quarters))
                .Set(Rotate, TurnedText(annotation, quarters));
        }

        edit = edit.Set(Rect, Box(annotation.GetRaw(Rect), matrix));

        foreach (var key in PointKeys)
        {
            edit = edit.Set(key, Points(annotation.GetRaw(key), matrix));
        }

        foreach (var key in PathKeys)
        {
            edit = edit.Set(key, Paths(annotation.GetRaw(key), matrix));
        }

        edit = edit.Set(RectDifferences, Differences(annotation.GetRaw(RectDifferences), matrix));

        if (Scales(matrix))
        {
            // A border left to its default stays so: 1 point by ISO 32000-1, none in Acrobat and pdf.js, where one written would show.
            edit = edit.Set(Border, Lengths(annotation.GetRaw(Border), matrix.Scale)).Set(BorderStyle, Style(annotation.GetRaw(BorderStyle), matrix.Scale));

            foreach (var key in LengthKeys)
            {
                edit = edit.Set(key, Lengths(annotation.GetRaw(key), matrix.Scale));
            }
        }

        NotMoved(annotation, move);
        return edit.Result;
    }

    // ---- Appearances ----

    /// <summary>Notes that <paramref name="annotation"/> shows its appearances turned by <paramref name="quarters"/>.</summary>
    private void Show(PdfDictionary annotation, int quarters = 0, int? page = null)
    {
        if (!_turns)
        {
            return;
        }

        Note(annotation.GetRaw(Appearances), states: false);

        // An appearance dictionary holds appearances, or dictionaries of the appearances of its states, and no deeper.
        void Note(PdfObject? raw, bool states)
        {
            if (raw.AsDictionary() is not { } uses || (raw is PdfReference shared && !_gone.Add((_ends.Of(shared).Number, quarters))))
            {
                return;
            }

            foreach (var (_, use) in uses)
            {
                if (use.Resolve() is PdfDictionary)
                {
                    if (!states)
                    {
                        Note(use, states: true);
                    }
                }
                else if (use is PdfReference appearance)
                {
                    var id = _ends.Of(appearance);
                    var known = _shown.GetValueOrDefault(id);
                    _shown[id] = (known.Turns | (1 << quarters), quarters == 0 ? known.Page : known.Page ?? page);
                }
            }
        }
    }

    /// <summary>
    /// Gives the appearances of an annotation turned with it, each in a copy: a viewer puts the box its matrix gives onto the annotation's
    /// rectangle (ISO 32000-1, 12.5.5). Null where it has none.
    /// </summary>
    private PdfObject? TurnedAppearances(PdfObject? raw, int quarters)
    {
        var turn = PageMatrix.Turn(quarters);
        return _shared.Move(raw, Shape.Appearances, turn, uses => Each(uses, use => use.Resolve() is PdfDictionary
            ? _shared.Move(use, Shape.States, turn, states => Each(states, Turned))
            : Turned(use)));

        PdfDictionary? Each(PdfObject value, Func<PdfObject, PdfObject?> turned)
        {
            if (value.AsDictionary() is not { } appearances)
            {
                return null;
            }

            _shared.Count(appearances);
            var edit = new Edit(appearances);

            foreach (var (key, appearance) in appearances)
            {
                edit = edit.Set(key, turned(appearance));
            }

            return edit.Result;
        }

        PdfObject? Turned(PdfObject appearance)
        {
            var turned = appearance.Resolve() is PdfStream ? _shared.Move(appearance, Shape.Appearance, turn, stream => Followed(stream, turn)) : null;

            // One the save has yet to draw: it draws the copy too, and keeps the matrix the copy is given.
            if (turned is PdfReference copy && appearance is PdfReference reference && _document.Changes?.TryGetAppearance(_ends.Of(reference).Number, out var pending) == true)
            {
                _document.Changes.Draw(copy.Id.Number, pending);
            }

            return turned;
        }
    }

    /// <summary>
    /// Gives what a viewer draws a field again from, turned: its <c>/R</c> counts degrees counterclockwise, from an upright page. Null for an
    /// annotation that is drawn from none.
    /// </summary>
    private PdfObject? TurnedCharacteristics(PdfDictionary annotation, int quarters)
    {
        if (annotation.GetDictionary(AppearanceCharacteristics) is null)
        {
            return annotation.GetName(PdfName.Subtype) == Widget ? Turned(new PdfDictionary()) : null;
        }

        return _shared.Move(annotation.GetRaw(AppearanceCharacteristics), Shape.Characteristics, PageMatrix.Turn(quarters), raw => Turned(raw.AsDictionary()!));

        PdfDictionary Turned(PdfDictionary characteristics)
        {
            _shared.Count(characteristics);
            var turned = characteristics.Clone();
            turned.Set(R, PdfInteger.Create((((characteristics.GetInteger(R, 0) % 360) + 720) - (90 * quarters)) % 360));
            return turned;
        }
    }

    /// <summary>
    /// Gives how far a viewer turns a free text it draws again, which counts as a field's <c>/R</c> does: of no edition of ISO 32000, it is what pdf.js,
    /// MuPDF and the library write. Null where the text says nothing of it.
    /// </summary>
    private static PdfInteger? TurnedText(PdfDictionary annotation, int quarters) =>
        annotation.GetName(PdfName.Subtype) == FreeText && annotation.Get(Rotate) is PdfInteger { Value: var degrees }
            ? PdfInteger.Create((((degrees % 360) + 720) - (90 * quarters)) % 360)
            : null;

    // ---- What does not move ----

    /// <summary>Reports what of <paramref name="annotation"/> holds coordinates, or a size, the library leaves.</summary>
    private void NotMoved(PdfDictionary annotation, PageMove move)
    {
        // An annotation is named by its own number where it has one: the object being entered.
        if (annotation.GetRaw(Measure).AsDictionary() is not null)
        {
            Report(move, "An annotation's measure keeps the scale and the coordinates it had.", _current);
        }

        var subtype = annotation.GetName(PdfName.Subtype);

        if (subtype == ThreeD && Scales(move.Matrix))
        {
            Report(move, "A 3D annotation moves with its page, and its views keep the coordinates they had.", _current);
        }

        if (!Scales(move.Matrix))
        {
            return;
        }

        if (subtype == Widget && _drawnAnew)
        {
            Report(move, "A viewer draws the form's fields again (/NeedAppearances): this one's text keeps the size it had, but for one sized to its field.", _current);
        }
        else if (SeenAnnotation.Is(annotation) && Corners(annotation.GetRaw(Rect)) is { IsEmpty: false } && (subtype == Widget ? _texts.Has(annotation) : subtype == FreeText && HasText(annotation)) && !HasAppearance(annotation))
        {
            Report(move, "An annotation has text and no appearance: a viewer draws it at the size its default appearance (/DA) gives, which it had, but for one sized to its rectangle.", _current);
        }
    }

    private static bool HasText(PdfDictionary annotation) =>
        FieldTexts.IsText(annotation.GetRaw(Contents)?.Resolve()) || FieldTexts.IsText(annotation.GetRaw(RichContents)?.Resolve());

    private static bool HasAppearance(PdfDictionary annotation) =>
        annotation.GetDictionary(Appearances).GetRaw(N)?.Resolve() is PdfStream or PdfDictionary;

    private static bool Scales(PageMatrix matrix) => Math.Abs(matrix.Scale - 1) > 1e-9;

    // ---- Logical structure ----

    private PdfDictionary Element(PdfDictionary element, PagePosition inherited)
    {
        // Content, by its marked-content identifier or by its object, is no element and has no attribute.
        if (element.GetName(PdfName.Type) is { Value: "MCR" or "OBJR" })
        {
            return element;
        }

        var edit = new Edit(element);

        if (element.GetRaw(A) is not null)
        {
            var page = _pages.Of(element);
            edit = edit.Follow(this, A, Kind.Attributes, page is null ? inherited : PositionOf(page));
        }

        return edit.Follow(this, K, Kind.Element, element.GetRaw(Pg) is { } own ? PositionOf(own) : inherited).Result;
    }

    private PdfDictionary Attributes(PdfDictionary attributes, PagePosition page) =>
        page is PageMove move && attributes.GetName(O) == Layout
            ? new Edit(attributes).Set(BBox, Box(attributes.GetRaw(BBox), move.Matrix)).Result
            : attributes;

    // ---- Values ----

    /// <summary>Gives a rectangle moved; null for one that is none, left as it is.</summary>
    private PdfArray? Box(PdfObject? raw, PageMatrix matrix)
    {
        if (Corners(raw) is not { } corners)
        {
            return null;
        }

        var box = matrix.Apply(corners);
        return new PdfArray([Coordinate(box.Left), Coordinate(box.Bottom), Coordinate(box.Right), Coordinate(box.Top)]);
    }

    /// <summary>Reads a rectangle; null for what is none.</summary>
    private PdfRectangle? Corners(PdfObject? raw) =>
        raw.AsArray() is { Count: 4 } array && Numbers(array) is [var x1, var y1, var x2, var y2]
            ? new PdfRectangle(x1, y1, x2, y2)
            : null;

    /// <summary>Gives points moved, in their order; null for what is no list of points.</summary>
    private PdfObject? Points(PdfObject? raw, PageMatrix matrix) => _shared.Move(raw, Shape.Points, matrix, points =>
    {
        if (points.AsArray() is not { Count: > 0 } array || array.Count % 2 != 0 || Numbers(array) is not { } numbers)
        {
            return null;
        }

        var moved = new PdfArray(numbers.Length);

        for (var at = 0; at < numbers.Length; at += 2)
        {
            var (x, y) = matrix.Apply(numbers[at], numbers[at + 1]);
            moved.Add(Coordinate(x));
            moved.Add(Coordinate(y));
        }

        return moved;
    });

    private PdfObject? Paths(PdfObject? raw, PageMatrix matrix) => _shared.Move(raw, Shape.Paths, matrix, value =>
    {
        if (value.AsArray() is not { } paths)
        {
            return null;
        }

        _shared.Count(paths);
        var copy = paths.Clone();

        for (var at = 0; at < paths.Count; at++)
        {
            if (Points(paths[at], matrix) is { } moved)
            {
                copy.Set(at, moved);
            }
        }

        return copy;
    });

    /// <summary>
    /// Gives the distances between a rectangle and the one drawn in it, from its left, its top, its right and its bottom: longer or shorter,
    /// and each at the side its own side becomes.
    /// </summary>
    private PdfArray? Differences(PdfObject? raw, PageMatrix matrix)
    {
        if (raw.AsArray() is not { Count: 4 } array || Numbers(array) is not { } from)
        {
            return null;
        }

        // The sides in the order written, clockwise: a clockwise turn by one quarter takes each to the next.
        var quarters = matrix.Quarters;
        var moved = new PdfArray(4);

        for (var side = 0; side < 4; side++)
        {
            moved.Add(Coordinate(from[(side + 4 - quarters) % 4] * matrix.Scale));
        }

        return moved;
    }

    /// <summary>Gives a length, or the lengths of a list and of the lists in it, times <paramref name="scale"/>.</summary>
    private PdfObject? Lengths(PdfObject? raw, double scale) => _shared.Move(raw, Shape.Lengths, PageMatrix.Scaling(scale), value =>
    {
        if (value.AsNumber() is { } length)
        {
            return Coordinate(length * scale);
        }

        if (value.AsArray() is not { } array)
        {
            return null;
        }

        _shared.Count(array);
        var copy = array.Clone();

        for (var at = 0; at < array.Count; at++)
        {
            // A border's dash pattern is a list in the list, and holds no other.
            var moved = array[at].AsNumber() is { } item ? Coordinate(item * scale) : Dashes(array[at], scale);

            if (moved is not null)
            {
                copy.Set(at, moved);
            }
        }

        return copy;
    });

    private PdfObject? Dashes(PdfObject? raw, double scale) => _shared.Move(raw, Shape.Dashes, PageMatrix.Scaling(scale), value =>
        value.AsArray() is { } array && Numbers(array) is { } dashes ? new PdfArray(dashes.Select(dash => Coordinate(dash * scale))) : null);

    private PdfObject? Style(PdfObject? raw, double scale) => _shared.Move(raw, Shape.Style, PageMatrix.Scaling(scale), value =>
    {
        if (value.AsDictionary() is not { } style)
        {
            return null;
        }

        _shared.Count(style);
        return new Edit(style).Set(W, Lengths(style.GetRaw(W) ?? PdfInteger.Create(1), scale)).Set(D, Dashes(style.GetRaw(D), scale)).Result;
    });

    private double[]? Numbers(PdfArray array)
    {
        _shared.Count(array.Count);
        var numbers = new double[array.Count];

        for (var at = 0; at < numbers.Length; at++)
        {
            if (array[at].AsNumber() is not { } number)
            {
                return null;
            }

            numbers[at] = number;
        }

        return numbers;
    }

    /// <summary>Gives a coordinate as it is written: four decimals at most, and no larger than a reader holds.</summary>
    internal static PdfObject Coordinate(double value) =>
        PdfPageCollection.Number(Math.Round(PageMatrix.Held(value), 4));

    private void Report(PagePosition page, string message, PdfObjectId? owner = null)
    {
        PdfPageIndex? index = page switch
        {
            PageMove { Index: var moved } => PdfPageIndex.Create(moved),
            PagePosition.Still { Index: var still } => PdfPageIndex.Create(still),
            PagePosition.None => null,
        };
        _document.ReportOnce(new PdfOperationEntry(PdfOperationCode.AnnotationNotTransformed, message, index, owner));
    }

    /// <summary>A dictionary, copied when a value of it first changes.</summary>
    private readonly struct Edit(PdfDictionary original, PdfDictionary? copy = null)
    {
        /// <summary>Gets the dictionary: the one given where nothing changed.</summary>
        public PdfDictionary Result => copy ?? original;

        /// <summary>Follows what the dictionary holds under <paramref name="key"/>, which lies on no page of its own, and writes what it becomes.</summary>
        public Edit Follow(PageCoordinateMover mover, PdfName key, Kind kind) => Follow(mover, key, kind, PagePosition.Unmoved);

        /// <summary>Follows what the dictionary holds under <paramref name="key"/>, on <paramref name="page"/>, and writes what it becomes.</summary>
        public Edit Follow(PageCoordinateMover mover, PdfName key, Kind kind, PagePosition page) =>
            original.GetRaw(key) is { } raw && mover.Follow(raw, kind, page) is var moved && !ReferenceEquals(moved, raw) ? Set(key, moved) : this;

        /// <summary>Writes <paramref name="value"/> under <paramref name="key"/>; null leaves what is there.</summary>
        public Edit Set(PdfName key, PdfObject? value)
        {
            if (value is null)
            {
                return this;
            }

            var changed = copy ?? original.Clone();
            changed.Set(key, value);
            return new Edit(original, changed);
        }
    }
}
