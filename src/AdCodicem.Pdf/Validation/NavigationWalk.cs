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
/// the fields' numbers, and each key of the catalog's <c>/Dests</c> and of the <c>/Dests</c> name tree with the verdict its
/// destination earned, judged once when the key is read — the fault and the few values its message quotes —, never the
/// destination; and what each object a destination goes to was found to be, resolved once however
/// many go to it. It resolves every object through the reader, so that its cache, not the walk, holds what was read (#168,
/// #575).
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
    /// What each object a destination goes to was found to be, and the number of the object its reference leads to, keyed
    /// by the number and generation the reference names (<see cref="PageOf"/>): each is resolved once however many
    /// destinations go to it.
    /// </summary>
    private readonly Dictionary<long, (PageCheck Check, int Target)> _pageChecks = new(SeededComparer.Instance);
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
            // A unit of the validation's work: the operation's token is checked before it (ADR 61).
            _reader.Monitor.Check();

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
            // A unit of the validation's work: the operation's token is checked before it (ADR 61).
            _reader.Monitor.Check();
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
        if (!NamedKeys().TryGetValue(key, out var entry))
        {
            if (!_namedPartial && UnresolvedNames.Take())
            {
                UnresolvedNames.Keep(new ProbeFinding(
                    Locate(holder),
                    $"{holder.Describe()} gives under {path} the named destination {shown}, which neither the catalog's /Dests nor its /Dests name tree defines: a viewer goes nowhere."));
            }

            return;
        }

        if (entry.Verdict.Fault != Fault.None)
        {
            Invalid(holder, path, What(entry.Verdict, shown));
        }
    }

    /// <summary>
    /// Judges an explicit destination (12.3.2.2): a page of the page tree, by reference, and a view ISO 32000 defines with
    /// the parameters it takes, each a number or null.
    /// </summary>
    private void Explicit(PdfArray destination, Holder holder, string path, string? named)
    {
        if (Judge(destination) is { Fault: not Fault.None } verdict)
        {
            Invalid(holder, path, What(verdict, named));
        }
    }

    /// <summary>
    /// Judges an explicit destination (12.3.2.2): a page of the page tree, by reference, and a view ISO 32000 defines with
    /// the parameters it takes, each a number or null. <see cref="Fault.None"/> where it is sound, or where it goes to an
    /// object a guard cut or left out, or the file lacks, which leaves it unjudged.
    /// </summary>
    private Verdict Judge(PdfArray destination)
    {
        if (destination.Count == 0)
        {
            return new(Fault.Empty);
        }

        switch (destination[0])
        {
            case PdfReference page:
                var (check, target) = PageOf(page);

                if (check == PageCheck.Unjudged)
                {
                    return default;
                }

                if (check == PageCheck.NotPage)
                {
                    return new(Fault.NotAPage, target);
                }

                break;
            case PdfInteger number:
                return new(Fault.PageNumber, number.Value);
            case var other:
                return new(Fault.NotAPageKind, Kind: RuleText.Kind(other));
        }

        if (destination.Count < 2)
        {
            return new(Fault.NoView);
        }

        var view = destination[1].Resolve();
        var parameters = (view as PdfName)?.Value switch
        {
            "Fit" or "FitB" => 0,
            "FitH" or "FitV" or "FitBH" or "FitBV" => 1,
            "XYZ" => 3,
            "FitR" => 4,
            _ => -1,
        };

        // A view is quoted as its name, or said by its kind.
        var name = view as PdfName;
        var kind = name is null ? RuleText.Kind(view) : null;

        if (parameters < 0)
        {
            return new(Fault.View, View: name, Kind: kind);
        }

        if (destination.Count - 2 < parameters)
        {
            return new(Fault.Parameters, parameters, destination.Count - 2, name, kind);
        }

        for (var index = 2; index < 2 + parameters; index++)
        {
            if (destination[index].Resolve() is not (PdfInteger or PdfReal or PdfNull))
            {
                return new(Fault.Parameter, index - 2, View: name, Kind: kind, Item: RuleText.Kind(destination[index].Resolve()));
            }
        }

        return default;
    }

    /// <summary>
    /// Tells what the object <paramref name="page"/> names is to a destination: a page of the page tree, or one the walk
    /// cannot tell from one — a guard cut or left it out, the file lacks it —, or neither. Resolved once for each reference
    /// — the number and generation it names, not where a chain of references leads —, however many destinations give it,
    /// so that what a destination costs does not follow what it names.
    /// </summary>
    private (PageCheck Check, int Target) PageOf(PdfReference page)
    {
        // The reference's own number keys it: where it leads, through a chain of references, is read only the first time.
        var key = ((long)page.Id.Number << 16) | (uint)(page.Id.Generation & 0xFFFF);

        if (!_pageChecks.TryGetValue(key, out var found))
        {
            var target = page.Target().Number;
            var check = _reader.LeftByGuard(page) || IsLacked(page)
                ? PageCheck.Unjudged
                : _pages.Partial || _pages.IsPage(target) || (!TreeWhole && IsPageObject(page)) ? PageCheck.Page : PageCheck.NotPage;
            found = (check, target);
            _pageChecks.Add(key, found);
        }

        return found;
    }

    /// <summary>Says what a destination that earned <paramref name="verdict"/> does, through <paramref name="named"/> where a name gave it.</summary>
    private static string What(in Verdict verdict, string? named)
    {
        var through = named is null ? string.Empty : $" through the named destination {named}";
        var view = verdict.View is { } name ? FileQuote.Name(name) : verdict.Kind;

        return verdict.Fault switch
        {
            Fault.Empty => $"gives{through} an empty destination array, which names no page",
            Fault.NotAPage => string.Create(CultureInfo.InvariantCulture, $"goes{through} to object {verdict.Number}, which is not a page of the page tree"),
            Fault.PageNumber => string.Create(CultureInfo.InvariantCulture, $"goes{through} to page {verdict.Number} given as a number, which only a destination in another file is (12.3.2.2)"),
            Fault.NotAPageKind => $"goes{through} to {verdict.Kind}, not a page",
            Fault.NoView => $"gives{through} no view, where ISO 32000 defines /XYZ, /Fit, /FitH, /FitV, /FitR, /FitB, /FitBH and /FitBV (Table 151)",
            Fault.View => $"gives{through} the view {view}, where ISO 32000 defines /XYZ, /Fit, /FitH, /FitV, /FitR, /FitB, /FitBH and /FitBV (Table 151)",
            Fault.Parameters => string.Create(CultureInfo.InvariantCulture, $"gives{through} the view {view} {verdict.Count} parameters, where it takes {verdict.Number} (Table 151)"),
            Fault.Parameter => string.Create(CultureInfo.InvariantCulture, $"gives{through} the view {view} {verdict.Item} as parameter {verdict.Number}, where it takes a number or null (Table 151)"),
            _ => $"names the destination {named}, which is {verdict.Kind}, not a destination",
        };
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
    /// Gives the keys of the catalog's <c>/Dests</c> and of the <c>/Dests</c> name tree (7.9.6), read once, each with what
    /// its destination earned — the first definition met of a key winning, the catalog's before the tree's —, and notes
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
                    if (!_named.ContainsKey(Key(key)))
                    {
                        _named.Add(Key(key), Entry(value));
                    }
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

    /// <summary>Reads a name tree's keys, and the verdict each destination earned (7.9.6), each node once, iteratively.</summary>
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

            if (Open(node.GetRaw(PdfName.Names), ref _namedPartial, out var pairsValue) && pairsValue is PdfArray pairs)
            {
                for (var index = 0; index + 1 < pairs.Count; index += 2)
                {
                    if (pairs[index].Resolve() is PdfString text && Encoding.Latin1.GetString(text.Bytes.Span) is var key && !_named!.ContainsKey(key))
                    {
                        _named.Add(key, Entry(pairs[index + 1]));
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
    /// Judges the named destination written as <paramref name="written"/>, once, when its key is read: what a reference to it
    /// reports, kept in place of the destination, and said when a reference names it (#575). A named destination is an
    /// array, or a dictionary whose <c>/D</c> is one (12.3.2.3).
    /// </summary>
    private NamedEntry Entry(PdfObject written)
    {
        if (written is PdfReference reference && (_reader.LeftByGuard(reference) || IsLacked(reference)))
        {
            return default;
        }

        var target = written.Resolve() is PdfDictionary dictionary ? dictionary.GetRaw(D)?.Resolve() : written.Resolve();

        return target switch
        {
            PdfArray array => new NamedEntry(Judge(array)),
            null or PdfNull => default,
            _ => new NamedEntry(new Verdict(Fault.NotADestination, Kind: RuleText.Kind(target))),
        };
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

    /// <summary>What is wrong with a destination, if anything (<see cref="What"/>).</summary>
    private enum Fault : byte
    {
        None,
        Empty,
        NotAPage,
        PageNumber,
        NotAPageKind,
        NoView,
        View,
        Parameters,
        Parameter,
        NotADestination,
    }

    /// <summary>What an object a destination goes to is to it (<see cref="PageOf"/>).</summary>
    private enum PageCheck : byte
    {
        Unjudged,
        Page,
        NotPage,
    }

    /// <summary>
    /// What a destination earned, as little as says it: its <paramref name="Fault"/>, and what the message quotes — a number,
    /// an object's or a page's or the parameters a view takes, or the parameter's index; a count of parameters; the view,
    /// by name; kinds, as <see cref="RuleText.Kind"/> says them, its texts shared.
    /// </summary>
    private readonly record struct Verdict(Fault Fault, long Number = 0, int Count = 0, PdfName? View = null, string? Kind = null, string? Item = null);

    /// <summary>A named destination's key's entry: the verdict its destination earned, <see cref="Fault.None"/> where it is sound or unjudged.</summary>
    private readonly record struct NamedEntry(Verdict Verdict);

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
