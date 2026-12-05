using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The document's navigation, walked once: the destinations its outline, its actions and its link annotations go to, and
/// the widget annotations its pages list, against its interactive form's fields.
/// </summary>
/// <remarks>
/// <para>
/// It reads what a viewer reads to navigate: the outline from the catalog's <c>/Outlines</c>, each item's <c>/First</c> and
/// <c>/Next</c> (12.3.3); the catalog's <c>/OpenAction</c> and <c>/AA</c>; each page's <c>/AA</c> and <c>/Annots</c>, and each
/// annotation's <c>/Dest</c>, <c>/A</c> and <c>/AA</c> (12.5); each action's <c>/Next</c>, a dictionary or an array of them
/// (12.6.2); the interactive form's fields from its <c>/Fields</c>, each field's <c>/Kids</c> and <c>/AA</c> (12.7.3); and the
/// named destinations, from the catalog's <c>/Dests</c> (PDF 1.1) and its <c>/Names</c> dictionary's <c>/Dests</c> name tree
/// (7.9.6), its keys read once, the first time a named destination is met. A go-to action's <c>/D</c> is judged; a remote or embedded
/// go-to's goes to another file, and is not.
/// </para>
/// <para>
/// Every walk is iterative, over a stack the walk keeps on the heap, and reads each indirect object once — an outline
/// item, an action, an annotation, a field, a name tree's node —, a set of the object numbers met stopping every loop a
/// file writes: an outline whose <c>/Next</c> leads back, an action that is its own <c>/Next</c>, a field among its own
/// <c>/Kids</c>, a name tree's node among its kids. A direct dictionary or array nests no deeper than the parser let it
/// (<see cref="PdfReaderLimits.MaxNestingDepth"/>), and is walked from the same stack. What it keeps is the set of numbers,
/// the fields' numbers, and each key of the catalog's <c>/Dests</c> and of the <c>/Dests</c> name tree with what it keeps of
/// the destination: a reference, or a value as small as a destination is, which costs about what the key does; any other,
/// which no viewer takes, is read again where it is written when a reference names it, within a bound
/// (<see cref="MaxReadAgain"/>). It resolves every object through the reader, so that its cache, not the walk, holds what
/// was read (#168, #575).
/// </para>
/// <para>
/// What one of the reader's limits cut or left out of the index is the guard's, not the file's (ADR 34): a destination that
/// names such an object, a page tree, a form or a name tree read in part leaves what it would have said unjudged — the page a
/// destination goes to, whether a widget's field is among those unread, whether a name is among the keys unread. A reference
/// to an object the file lacks is <c>object.reference-missing</c>'s, and judged by nothing here. An encrypted document's
/// strings are ciphertext before M16 decrypts them, so its named destinations, given as strings and keyed by strings in the
/// name tree, are not judged.
/// </para>
/// </remarks>
internal sealed class NavigationWalk
{
    private static readonly PdfName First = PdfName.Get("First");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AA = PdfName.Get("AA");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName Widget = PdfName.Get("Widget");

    private readonly PdfDocument _document;
    private readonly PdfFileReader _reader;
    private readonly PageTreeWalk _pages;
    private readonly bool _encrypted;
    private readonly HashSet<int> _visited = new(SeededComparer.Instance);

    /// <summary>
    /// The indirect arrays and dictionaries the walk opened — a page's <c>/Annots</c>, an <c>/AA</c>, an action's <c>/Next</c>,
    /// the form's <c>/Fields</c>, a field's or a name tree node's <c>/Kids</c> and <c>/Names</c> —, each opened once: one many
    /// objects share is walked once, not once for each, which would cost the square of the objects (<see cref="Open"/>).
    /// </summary>
    private readonly HashSet<int> _opened = new(SeededComparer.Instance);
    private readonly Stack<Pending> _work = new();
    private HashSet<int>? _fields;
    private bool _fieldsPartial;
    private Dictionary<string, NamedEntry>? _named;

    /// <summary>
    /// The name tree's <c>/Names</c> arrays written inside no indirect object of their own — in a node or a dictionary written
    /// directly in the one that holds it —, which hold a destination read again, and which the walk can find again only by
    /// holding them, as their holder does.
    /// </summary>
    private List<PdfArray>? _directPairs;

    /// <summary>How many values the walk has read again to find destinations it did not keep (<see cref="MaxReadAgain"/>).</summary>
    private long _readAgain;

    /// <summary>
    /// The values the walk reads again, in all, to find the destinations it did not keep, past which a reference to one is
    /// left unjudged. An internal constant: only a destination no viewer takes is read again — a dictionary whose /D is no
    /// destination, an array of more than six values or of containers, a string —, which no valid file writes, and each
    /// reading again costs the array or dictionary that holds it, so that references cycling through more of them than the
    /// reader's cache holds would cost their count times the arrays' length.
    /// </summary>
    private const long MaxReadAgain = 1L << 20;
    private bool _namedPartial;
    private bool _hasForm;

    private NavigationWalk(PdfDocument document, PageTreeWalk pages, int room)
    {
        _document = document;
        _reader = document.Reader;
        _pages = pages;
        _encrypted = document.IsEncrypted || _reader.EncryptFoundAfterOpening;
        WidgetsWithoutField = new(room);
        InvalidTargets = new(room);
        UnresolvedNames = new(room);
    }

    /// <summary>Gets the widget annotations, one finding each, that belong to no field of the interactive form.</summary>
    public ProbeFindings WidgetsWithoutField { get; }

    /// <summary>Gets the destinations, one finding each, that go to no page of the page tree or to no view ISO 32000 defines.</summary>
    public ProbeFindings InvalidTargets { get; }

    /// <summary>Gets the named destinations, one finding each, that name no destination the document gives.</summary>
    public ProbeFindings UnresolvedNames { get; }

    /// <summary>Walks the navigation of <paramref name="document"/>, writing of each kind of fault the first <paramref name="room"/>.</summary>
    public static NavigationWalk Run(PdfDocument document, PageTreeWalk pages, int room = int.MaxValue)
    {
        var walk = new NavigationWalk(document, pages, room);
        walk.Walk();
        return walk;
    }

    private void Walk()
    {
        if (_document.Catalog is not { } catalog)
        {
            return;
        }

        var catalogPlace = _document.Trailer.GetRaw(PdfName.Root) is PdfReference root ? Holder.Of(root.Target(), "catalog") : new Holder(default, "the catalog");

        // A catalog a guard cut may give its /AcroForm, /Dests or /Names past the cut.
        if (catalogPlace.Id.Number > 0 && _reader.IsCutAtLimit(catalogPlace.Id.Number))
        {
            _fieldsPartial = true;
            _namedPartial = true;
        }

        if (catalog.GetRaw(OpenAction) is { } open)
        {
            Push(open, catalogPlace, "/OpenAction", Kind.ActionOrDestination);
        }

        PushActions(catalog.GetRaw(AA), catalogPlace, "/AA");

        if (catalog.GetRaw(PdfName.Outlines)?.Resolve() is PdfDictionary outlines)
        {
            Push(outlines.GetRaw(First), catalogPlace, "/Outlines/First", Kind.OutlineItem);
        }

        Drain();
        WalkFields(catalog);
        Drain();

        foreach (var (number, _) in PagesInOrder())
        {
            if (_reader.GetObject(new PdfObjectId(number)) is not PdfDictionary page)
            {
                continue;
            }

            var place = Holder.Of(new PdfObjectId(number), "page");
            PushActions(page.GetRaw(AA), place, "/AA");

            var unused = false;

            if (Open(page.GetRaw(PdfName.Annots), ref unused, out var listed) && listed is PdfArray annotations)
            {
                // Pushed last first, so that they are walked, and their findings written, in the order the page lists them.
                for (var index = annotations.Count - 1; index >= 0; index--)
                {
                    Push(annotations[index], place, string.Create(CultureInfo.InvariantCulture, $"/Annots[{index}]"), Kind.Annotation);
                }
            }

            Drain();
        }
    }

    /// <summary>Gives the pages of the tree, ordered by the index each is first listed at.</summary>
    private List<KeyValuePair<int, int>> PagesInOrder()
    {
        var pages = new List<KeyValuePair<int, int>>(_pages.PageIndexes);
        pages.Sort(static (a, b) => a.Value.CompareTo(b.Value));
        return pages;
    }

    private void Push(PdfObject? value, Holder holder, string path, Kind kind)
    {
        if (value is not null)
        {
            _work.Push(new Pending(value, holder, path, kind));
        }
    }

    private void PushActions(PdfObject? additional, Holder holder, string path)
    {
        var unused = false;

        if (!Open(additional, ref unused, out var opened) || opened is not PdfDictionary actions)
        {
            return;
        }

        foreach (var (key, value) in actions)
        {
            Push(value, holder, path + IO.FileQuote.Name(key), Kind.Action);
        }
    }

    private void Drain()
    {
        while (_work.TryPop(out var pending))
        {
            var value = pending.Value;

            if (value is PdfReference reference)
            {
                // Each indirect object is walked once, whatever names it: the set stops every loop. A destination holds no
                // link to walk, and is judged wherever it is named.
                if (pending.Kind != Kind.Destination && (_reader.LeftByGuard(reference) || !_visited.Add(reference.Target().Number)))
                {
                    continue;
                }
            }

            switch (pending.Kind)
            {
                case Kind.OutlineItem:
                    Outline(pending);
                    break;
                case Kind.Annotation:
                    Annotation(pending);
                    break;
                case Kind.Action:
                    Action(pending);
                    break;
                case Kind.ActionOrDestination:
                    if (value.Resolve() is PdfDictionary)
                    {
                        Action(pending);
                    }
                    else
                    {
                        Destination(pending.Value, pending.Holder, pending.Path);
                    }

                    break;
                default:
                    Destination(pending.Value, pending.Holder, pending.Path);
                    break;
            }
        }
    }

    private void Outline(Pending pending)
    {
        if (pending.Value.Resolve() is not PdfDictionary item)
        {
            return;
        }

        var holder = Here(pending);
        Push(item.GetRaw(Next), holder, "/Next", Kind.OutlineItem);
        Push(item.GetRaw(First), holder, "/First", Kind.OutlineItem);
        Push(item.GetRaw(A), holder, "/A", Kind.Action);
        Push(item.GetRaw(Dest), holder, "/Dest", Kind.Destination);
    }

    private void Annotation(Pending pending)
    {
        if (pending.Value.Resolve() is not PdfDictionary annotation)
        {
            return;
        }

        var holder = Here(pending);
        PushActions(annotation.GetRaw(AA), holder, "/AA");
        Push(annotation.GetRaw(A), holder, "/A", Kind.Action);
        Push(annotation.GetRaw(Dest), holder, "/Dest", Kind.Destination);

        if (annotation.GetRaw(PdfName.Subtype)?.Resolve() is PdfName subtype && subtype == Widget && pending.Value is PdfReference widget)
        {
            JudgeWidget(widget.Target());
        }
    }

    private void Action(Pending pending)
    {
        if (pending.Value.Resolve() is not PdfDictionary action)
        {
            return;
        }

        var holder = Here(pending);

        if (action.GetRaw(S)?.Resolve() is PdfName { Value: "GoTo" })
        {
            Push(action.GetRaw(D), holder, "/D", Kind.Destination);
        }

        var unused = false;
        var written = action.GetRaw(Next);

        // An array of actions is opened, once however many actions share it; an action is walked as one.
        if (written is PdfReference && written.Resolve() is PdfArray && !Open(written, ref unused, out _))
        {
            return;
        }

        switch (written?.Resolve() is PdfArray ? written.Resolve() : written)
        {
            case PdfArray next:
                for (var index = next.Count - 1; index >= 0; index--)
                {
                    Push(next[index], holder, string.Create(CultureInfo.InvariantCulture, $"/Next[{index}]"), Kind.Action);
                }

                break;
            case { } next:
                Push(next, holder, "/Next", Kind.Action);
                break;
        }
    }

    /// <summary>
    /// Gives where a value is written: the object it is when it is one, or the place that holds it, its path grown by the
    /// key or index it is under.
    /// </summary>
    private static Holder Here(Pending pending) =>
        pending.Value is PdfReference reference ? Holder.Of(reference.Target(), null) : pending.Holder.Inside(pending.Path);

    /// <summary>Judges a destination written as <paramref name="written"/>, held by <paramref name="holder"/> under <paramref name="path"/>.</summary>
    private void Destination(PdfObject written, Holder holder, string path)
    {
        if (written is PdfReference reference && (_reader.LeftByGuard(reference) || IsLacked(reference)))
        {
            return;
        }

        switch (written.Resolve())
        {
            case PdfArray explicitly:
                Explicit(explicitly, holder, path, named: null);
                break;
            case PdfName or PdfString when _encrypted:
                // A string is ciphertext, and so are the name tree's keys.
                break;
            case PdfName name:
                Named(Key(name), FileQuote.Name(name), holder, path);
                break;
            case PdfString text:
                Named(Encoding.Latin1.GetString(text.Bytes.Span), "(" + Quote(text) + ")", holder, path);
                break;
            case PdfNull:
                break;
            case var other:
                Invalid(holder, path, $"is {RuleText.Kind(other)}, not a destination");
                break;
        }
    }

    private void Named(string key, string shown, Holder holder, string path)
    {
        PdfObject? target;

        switch (FindNamed(key, out var value))
        {
            case Found.Missing:
                if (!_namedPartial && UnresolvedNames.Take())
                {
                    UnresolvedNames.Keep(new ProbeFinding(
                        Locate(holder),
                        $"{holder.Describe()} gives under {path} the named destination {shown}, which neither the catalog's /Dests nor its /Dests name tree defines: a viewer goes nowhere."));
                }

                return;
            case Found.Unjudged:
                return;
            case Found.Target:
                // The /D of a dictionary written in the tree, kept without the dictionary.
                target = value?.Resolve();
                break;
            default:
                // A named destination is an array, or a dictionary whose /D is one (12.3.2.3).
                if (value is PdfReference reference && (_reader.LeftByGuard(reference) || IsLacked(reference)))
                {
                    return;
                }

                target = value!.Resolve() is PdfDictionary dictionary ? dictionary.GetRaw(D)?.Resolve() : value.Resolve();
                break;
        }

        if (target is PdfArray array)
        {
            Explicit(array, holder, path, shown);
        }
        else if (target is not (null or PdfNull))
        {
            Invalid(holder, path, $"names the destination {shown}, which is {RuleText.Kind(target)}, not a destination");
        }
    }

    /// <summary>
    /// Judges an explicit destination (12.3.2.2): a page of the page tree, by reference, and a view ISO 32000 defines with
    /// the parameters it takes, each a number or null.
    /// </summary>
    private void Explicit(PdfArray destination, Holder holder, string path, string? named)
    {
        var through = named is null ? string.Empty : $" through the named destination {named}";

        if (destination.Count == 0)
        {
            Invalid(holder, path, $"gives{through} an empty destination array, which names no page");
            return;
        }

        switch (destination[0])
        {
            case PdfReference page when _reader.LeftByGuard(page) || IsLacked(page):
                return;
            case PdfReference page when _pages.Partial || _pages.IsPage(page.Target().Number) || (!TreeWhole && IsPageObject(page)):
                break;
            case PdfReference page:
                Invalid(holder, path, string.Create(CultureInfo.InvariantCulture, $"goes{through} to object {page.Target().Number}, which is not a page of the page tree"));
                return;
            case PdfInteger number:
                Invalid(holder, path, string.Create(CultureInfo.InvariantCulture, $"goes{through} to page {number.Value} given as a number, which only a destination in another file is (12.3.2.2)"));
                return;
            case var other:
                Invalid(holder, path, $"goes{through} to {RuleText.Kind(other)}, not a page");
                return;
        }

        var parameters = destination.Count < 2 ? -1 : (destination[1].Resolve() as PdfName)?.Value switch
        {
            "Fit" or "FitB" => 0,
            "FitH" or "FitV" or "FitBH" or "FitBV" => 1,
            "XYZ" => 3,
            "FitR" => 4,
            _ => -1,
        };

        if (parameters < 0)
        {
            Invalid(holder, path, $"gives{through} {(destination.Count < 2 ? "no view" : "the view " + Describe(destination[1]))}, where ISO 32000 defines /XYZ, /Fit, /FitH, /FitV, /FitR, /FitB, /FitBH and /FitBV (Table 151)");
            return;
        }

        if (destination.Count - 2 < parameters)
        {
            Invalid(holder, path, string.Create(CultureInfo.InvariantCulture, $"gives{through} the view {Describe(destination[1])} {destination.Count - 2} parameters, where it takes {parameters} (Table 151)"));
            return;
        }

        for (var index = 2; index < 2 + parameters; index++)
        {
            if (destination[index].Resolve() is not (PdfInteger or PdfReal or PdfNull))
            {
                Invalid(holder, path, string.Create(CultureInfo.InvariantCulture, $"gives{through} the view {Describe(destination[1])} {RuleText.Kind(destination[index].Resolve())} as parameter {index - 2}, where it takes a number or null (Table 151)"));
                return;
            }
        }
    }

    private void Invalid(Holder holder, string path, string what)
    {
        if (InvalidTargets.Take())
        {
            InvalidTargets.Keep(new ProbeFinding(Locate(holder), $"{holder.Describe()} gives under {path} a destination that {what}."));
        }
    }

    private void JudgeWidget(PdfObjectId widget)
    {
        if (_fieldsPartial || _fields!.Contains(widget.Number))
        {
            return;
        }

        if (WidgetsWithoutField.Take())
        {
            WidgetsWithoutField.Keep(new ProbeFinding(
                _pages.Locate(widget),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Object {widget.Number}, a widget annotation, belongs to no field of the interactive form: {(_fields.Count == 0 && !_hasForm ? "the catalog gives no /AcroForm" : "neither its /Fields nor a field's /Kids lists it")}.")));
        }
    }

    /// <summary>
    /// Walks the interactive form's fields from its <c>/Fields</c>, each field's <c>/Kids</c> included, keeping every object
    /// number it meets: a widget is a field's when it is one of them (12.7.3.1). Each field's <c>/AA</c> is walked as an
    /// action.
    /// </summary>
    private void WalkFields(PdfDictionary catalog)
    {
        _fields = new(SeededComparer.Instance);
        var form = catalog.GetRaw(AcroForm);

        if (form is PdfReference formReference && (_reader.LeftByGuard(formReference) || IsLacked(formReference)))
        {
            _fieldsPartial = true;
            return;
        }

        if (form?.Resolve() is not PdfDictionary acroForm)
        {
            return;
        }

        if (!Open(acroForm.GetRaw(Fields), ref _fieldsPartial, out var listed) || listed is not PdfArray roots)
        {
            return;
        }

        _hasForm = true;
        var stack = new Stack<PdfObject>();

        for (var index = roots.Count - 1; index >= 0; index--)
        {
            stack.Push(roots[index]);
        }

        while (stack.TryPop(out var value))
        {
            if (value is PdfReference reference)
            {
                if (_reader.LeftByGuard(reference))
                {
                    _fieldsPartial = true;
                    continue;
                }

                if (!_fields.Add(reference.Target().Number))
                {
                    continue;
                }
            }

            if (value.Resolve() is not PdfDictionary field)
            {
                // A field the file lacks may have listed the widget among its kids.
                _fieldsPartial |= value is PdfReference lost && IsLacked(lost);
                continue;
            }


            // A widget merged with its field has its /AA walked as an annotation's, from its page.
            if (value is PdfReference named && field.GetRaw(PdfName.Subtype)?.Resolve() is not PdfName { Value: "Widget" })
            {
                PushActions(field.GetRaw(AA), Holder.Of(named.Target(), "field"), "/AA");
            }

            if (Open(field.GetRaw(PdfName.Kids), ref _fieldsPartial, out var kidsValue) && kidsValue is PdfArray kids)
            {
                for (var index = kids.Count - 1; index >= 0; index--)
                {
                    stack.Push(kids[index]);
                }
            }
        }
    }

    /// <summary>
    /// Finds the destination the document names <paramref name="key"/>, the first definition met of a key winning, the
    /// catalog's <c>/Dests</c> before the tree's: what was kept of it with its key, or what is read again where it is
    /// written (<see cref="NamedEntry"/>). <see cref="Found.Unjudged"/> where it cannot be read again — what defines it read
    /// otherwise, or the reading again past <see cref="MaxReadAgain"/>.
    /// </summary>
    private Found FindNamed(string key, out PdfObject? value)
    {
        value = null;

        if (!NamedKeys().TryGetValue(key, out var entry))
        {
            return Found.Missing;
        }

        if (entry.Kind != EntryKind.ReadAgain)
        {
            value = entry.Kept;
            return entry.Kind == EntryKind.Target ? Found.Target : Found.Value;
        }

        var place = entry.Place;
        PdfObject? written = null;
        int read;

        if (place.Dests)
        {
            var dictionary = _document.Catalog!.GetRaw(PdfName.Dests)?.Resolve() as PdfDictionary;
            read = dictionary?.Count ?? 0;
            written = dictionary?.GetRaw((PdfName)entry.Kept!);
        }
        else
        {
            var pairs = place.Holder.Number > 0
                ? _reader.GetObject(place.Holder) switch
                {
                    PdfArray array when !place.InNode => array,
                    PdfDictionary node when place.InNode => node.GetRaw(PdfName.Names)?.Resolve() as PdfArray,
                    _ => null,
                }
                : _directPairs![place.Direct];
            read = pairs?.Count ?? 0;
            written = pairs is not null && place.Index + 1 < pairs.Count ? pairs[place.Index + 1] : null;
        }

        // A guard on the object streams decoded may make an object read again read as null, the reader's limit reported.
        _readAgain += read;

        if (written is null || _readAgain > MaxReadAgain)
        {
            return Found.Unjudged;
        }

        value = written;
        return Found.Value;
    }

    /// <summary>
    /// Gives the keys of the catalog's <c>/Dests</c> and of the <c>/Dests</c> name tree (7.9.6), read once, each with what
    /// is kept of its destination — the first definition met of a key winning, the catalog's before the tree's —, and notes
    /// in <see cref="_namedPartial"/> whether a guard or the file's loss hid any of the named destinations.
    /// </summary>
    private Dictionary<string, NamedEntry> NamedKeys()
    {
        if (_named is not null)
        {
            return _named;
        }

        _named = new(StringComparer.Ordinal);
        var catalog = _document.Catalog!;

        if (catalog.GetRaw(PdfName.Dests) is { } dests)
        {
            if (dests is PdfReference reference && (_reader.LeftByGuard(reference) || IsLacked(reference)))
            {
                _namedPartial = true;
            }
            else if (dests.Resolve() is PdfDictionary dictionary)
            {
                foreach (var (key, value) in dictionary)
                {
                    _named.TryAdd(Key(key), Entry(value, new NamedPlace(default, InNode: false, Dests: true, Direct: 0, Index: 0), key));
                }
            }
        }

        if (Open(catalog.GetRaw(PdfName.Names), ref _namedPartial, out var namesValue) && namesValue is PdfDictionary names &&
            names.GetRaw(PdfName.Dests) is { } tree)
        {
            ReadNameTree(tree);
        }

        return _named;
    }

    /// <summary>Reads a name tree's keys, and what is kept of each destination (7.9.6), each node once, iteratively.</summary>
    private void ReadNameTree(PdfObject root)
    {
        var nodes = new Stack<PdfObject>();
        var seen = new HashSet<int>(SeededComparer.Instance);
        nodes.Push(root);

        while (nodes.TryPop(out var value))
        {
            if (value is PdfReference reference)
            {
                if (_reader.LeftByGuard(reference))
                {
                    _namedPartial = true;
                    continue;
                }

                if (!seen.Add(reference.Target().Number))
                {
                    continue;
                }
            }

            if (value.Resolve() is not PdfDictionary node)
            {
                // A node the file lacks may have defined the name: unknown, not lacking.
                _namedPartial |= value is PdfReference lost && IsLacked(lost);
                continue;
            }

            var written = node.GetRaw(PdfName.Names);

            if (Open(written, ref _namedPartial, out var pairsValue) && pairsValue is PdfArray pairs)
            {
                NamedPlace? place = null;

                for (var index = 0; index + 1 < pairs.Count; index += 2)
                {
                    if (pairs[index].Resolve() is PdfString text && Encoding.Latin1.GetString(text.Bytes.Span) is var key && !_named!.ContainsKey(key))
                    {
                        place ??= written is PdfReference array
                            ? new NamedPlace(array.Target(), InNode: false, Dests: false, Direct: 0, Index: 0)
                            : value is PdfReference holder
                                ? new NamedPlace(holder.Target(), InNode: true, Dests: false, Direct: 0, Index: 0)
                                : new NamedPlace(default, InNode: false, Dests: false, Direct: -1, Index: 0);
                        var entry = Entry(pairs[index + 1], place.Value with { Index = index }, name: null);

                        // A /Names array no object of its own holds is found again only by holding it, as its holder does.
                        if (entry.Kind == EntryKind.ReadAgain && place.Value.Direct < 0)
                        {
                            place = place.Value with { Direct = Hold(pairs) };
                            entry = entry with { Place = place.Value with { Index = index } };
                        }

                        _named.Add(key, entry);
                    }
                }
            }

            if (Open(node.GetRaw(PdfName.Kids), ref _namedPartial, out var kidsValue) && kidsValue is PdfArray kids)
            {
                for (var index = kids.Count - 1; index >= 0; index--)
                {
                    nodes.Push(kids[index]);
                }
            }
        }
    }

    /// <summary>
    /// Gives what is kept of a destination written as <paramref name="written"/> at <paramref name="place"/>: a reference,
    /// or a value as small as a destination is, kept as written; a dictionary's <c>/D</c>, where it is such, kept without
    /// the dictionary; anything else — no destination a viewer takes — read again where it is written, under
    /// <paramref name="name"/> in the catalog's <c>/Dests</c>.
    /// </summary>
    private static NamedEntry Entry(PdfObject written, NamedPlace place, PdfName? name)
    {
        if (IsSmall(written))
        {
            return new NamedEntry(written, EntryKind.Value, place);
        }

        if (written is PdfDictionary dictionary && dictionary.GetRaw(D) is var target && (target is null || IsSmall(target)))
        {
            return new NamedEntry(target, EntryKind.Target, place);
        }

        return new NamedEntry(name, EntryKind.ReadAgain, place);
    }

    /// <summary>
    /// Determines whether <paramref name="value"/> is a reference, a value no container holds, or an array of at most six
    /// such — as small as a destination is (12.3.2.2): kept with its key, it costs about what the key does.
    /// </summary>
    private static bool IsSmall(PdfObject value)
    {
        if (value is not PdfArray array)
        {
            return value is not (PdfDictionary or PdfStream or PdfString);
        }

        if (array.Count > 6)
        {
            return false;
        }

        foreach (var item in array)
        {
            if (item is PdfArray or PdfDictionary or PdfStream or PdfString)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Holds a <c>/Names</c> array written in no indirect object of its own, and gives where it is held.</summary>
    private int Hold(PdfArray pairs)
    {
        (_directPairs ??= []).Add(pairs);
        return _directPairs.Count - 1;
    }

    /// <summary>
    /// Opens <paramref name="written"/>, an array or a dictionary the walk is to go through, written directly or as a
    /// reference: false, and nothing to walk, where the reference names an object opened before, or one a guard left out of
    /// the index — which sets <paramref name="partial"/> —; where a guard cut what the reference names, it is walked as read,
    /// and <paramref name="partial"/> is set.
    /// </summary>
    private bool Open(PdfObject? written, ref bool partial, out PdfObject? value)
    {
        value = null;

        if (written is not PdfReference reference)
        {
            value = written;
            return written is not null;
        }

        var number = reference.Target().Number;

        if (_reader.LeftByGuard(reference) || !_opened.Add(number))
        {
            partial |= _reader.LeftByGuard(reference);
            return false;
        }

        value = reference.Resolve();

        // One the file lacks, which a truncated file loses, may have held what the walk looks for.
        partial |= _reader.IsCutAtLimit(number) || IsLacked(reference);
        return true;
    }

    /// <summary>
    /// Gets a value indicating whether the page tree was read whole: its root, and every kid, read as a node or a page. A
    /// truncated file that lost the root, or a node, loses the pages below it, which a destination may still go to.
    /// </summary>
    private bool TreeWhole => _treeWhole ??=
        _pages.InvalidKids.Total == 0 && !(_document.Catalog?.GetRaw(PdfName.Pages) is PdfReference root && IsLacked(root));

    private bool? _treeWhole;

    /// <summary>Determines whether <paramref name="reference"/> leads to a dictionary of <c>/Type /Page</c>.</summary>
    private static bool IsPageObject(PdfReference reference) =>
        reference.Resolve() is PdfDictionary dictionary && dictionary.GetRaw(PdfName.Type)?.Resolve() is PdfName { Value: "Page" };

    /// <summary>Determines whether <paramref name="reference"/> names an object the file lacks: <c>object.reference-missing</c>'s.</summary>
    private bool IsLacked(PdfReference reference) =>
        reference.Resolve() is PdfNull && _reader.GetPresence(reference.Target().Number) is not ObjectPresence.Defined;

    private PdfValidationLocation Locate(Holder holder) =>
        holder.Id.Number > 0 ? _pages.Locate(holder.Id) : default;

    /// <summary>A name's key among the named destinations: its text, as a string's key is its bytes read as Latin-1.</summary>
    private static string Key(PdfName name) => name.Value;

    private static string Describe(PdfObject value) => value.Resolve() is PdfName name ? FileQuote.Name(name) : RuleText.Kind(value.Resolve());

    /// <summary>Quotes a string's bytes read as Latin-1, at most <see cref="FileQuote.MaxBytes"/> of them, as a name is quoted.</summary>
    private static string Quote(PdfString text)
    {
        var bytes = text.Bytes.Span;
        var cut = bytes.Length > FileQuote.MaxBytes;
        bytes = cut ? bytes[..FileQuote.MaxBytes] : bytes;

        // A text string with a byte order mark is UTF-16BE (7.9.2.2); a byte no message can show is written as a dot.
        var quoted = bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(bytes[2..]) : Encoding.Latin1.GetString(bytes);
        var shown = new StringBuilder(quoted.Length);

        foreach (var character in quoted)
        {
            shown.Append(char.IsControl(character) ? '·' : character);
        }

        return cut ? shown.Append('…').ToString() : shown.ToString();
    }

    private enum Kind
    {
        Destination,
        Action,
        ActionOrDestination,
        OutlineItem,
        Annotation,
    }

    private readonly record struct Pending(PdfObject Value, Holder Holder, string Path, Kind Kind);

    /// <summary>What <see cref="FindNamed"/> found of a named destination.</summary>
    private enum Found
    {
        Missing,
        Value,
        Target,
        Unjudged,
    }

    /// <summary>What a named destination's entry keeps of it.</summary>
    private enum EntryKind
    {
        /// <summary>The destination as written: a reference, or a value as small as a destination.</summary>
        Value,

        /// <summary>The <c>/D</c> of a dictionary written in the tree, or null where it gives none.</summary>
        Target,

        /// <summary>Nothing: the destination is read again where <see cref="NamedEntry.Place"/> says.</summary>
        ReadAgain,
    }

    /// <summary>
    /// A named destination's key's entry: what is <paramref name="Kept"/> of it, by <paramref name="Kind"/> — for one read
    /// again from the catalog's <c>/Dests</c>, its key there —, and where it is written.
    /// </summary>
    private readonly record struct NamedEntry(PdfObject? Kept, EntryKind Kind, NamedPlace Place);

    /// <summary>
    /// Where a destination is written: in the catalog's <c>/Dests</c> (<paramref name="Dests"/>), or at the pair at
    /// <paramref name="Index"/> of a <c>/Names</c> array that is object <paramref name="Holder"/>, or that node
    /// <paramref name="Holder"/> writes directly (<paramref name="InNode"/>), or, where no object of its own holds it, the
    /// one the walk holds at <paramref name="Direct"/>.
    /// </summary>
    private readonly record struct NamedPlace(PdfObjectId Holder, bool InNode, bool Dests, int Direct, int Index);

    /// <summary>The object that holds a value, and what a message calls it, with the path to the value inside it.</summary>
    private readonly record struct Holder(PdfObjectId Id, string? What, string Path = "")
    {
        public static Holder Of(PdfObjectId id, string? what) => new(id, what);

        public Holder Inside(string step) => this with { Path = Path + step };

        public string Describe()
        {
            var under = Path.Length == 0 ? string.Empty : " under " + Path;
            return (Id.Number, What) switch
            {
                ( > 0, null) => string.Create(CultureInfo.InvariantCulture, $"Object {Id.Number}{under}"),
                ( > 0, _) => string.Create(CultureInfo.InvariantCulture, $"The {What}, object {Id.Number},{under}"),
                _ => RuleText.Capitalize(What ?? "the catalog") + under,
            };
        }
    }
}
