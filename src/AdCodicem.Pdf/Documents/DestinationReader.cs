using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads the destinations of a document as values a caller reads (<see cref="PdfDestination"/>): what it opens at
/// (<see cref="OpenActionReader"/>) and what its outline leads to (<see cref="OutlineReader"/>).
/// </summary>
/// <remarks>
/// <para>
/// Every step is bounded: a named destination's value, and that value's <c>/D</c>, are read once each, never a chain of
/// names; the <c>/Dests</c> name tree is walked as <see cref="NameTreeReader"/> walks every tree, once.
/// </para>
/// <para>
/// One reader serves one read of a document, during which nothing changes it: it keeps the index of each page, the names the
/// document gives, and where each name asked for leads, each worked out the first time it is needed, so that many
/// destinations cost no more than what each says. A value many names lead to as an object of its own is read once
/// (<see cref="ReferenceChain"/>), and so is a fit or an operand many destinations share (<see cref="DestinationOperands"/>).
/// </para>
/// </remarks>
/// <param name="document">The document read.</param>
/// <param name="admit">
/// Weighs the catalog's <c>/Dests</c> and each object read of the <c>/Dests</c> name tree, whose keys are held for the read, and of its values, and tells
/// whether the walk of the tree goes on (<see cref="NameTreeReader"/>); null weighs nothing.
/// </param>
/// <param name="weigh">Weighs each object a destination's fit or operand is; null weighs nothing.</param>
internal sealed class DestinationReader(PdfDocument document, Func<PdfObject, bool>? admit = null, Action<PdfObject>? weigh = null)
{
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Sd = PdfName.Get("SD");

    /// <summary>The longest name whose answer is held, in bytes.</summary>
    private const int MaxHeld = 512;

    /// <summary>Where each name asked for leads, a name object's key apart from a string's.</summary>
    private readonly Dictionary<(bool Name, string Key), PdfDestination?> _landed = [];

    private readonly ReferenceChain _chain = new();

    /// <summary>What the fits and the operands that are objects of their own are.</summary>
    private readonly DestinationOperands _operands = new(weigh);

    /// <summary>Where each object a name's value is leads, and each a value's <c>/D</c> is.</summary>
    private readonly Dictionary<PdfObjectId, PdfDestination?> _values = [];

    private readonly Dictionary<PdfObjectId, PdfDestination?> _explicit = [];

    /// <summary>Whether each object a name's value is gives a structure destination beside its page's.</summary>
    private readonly Dictionary<PdfObjectId, bool> _structured = [];

    /// <summary>The index of each page object, the first where the page tree lists it twice.</summary>
    private Dictionary<PdfObjectId, int>? _pages;

    /// <summary>The names of the catalog's <c>/Dests</c>, by their bytes.</summary>
    private Dictionary<string, PdfObject>? _names;

    /// <summary>The keys of the <c>/Dests</c> name tree, by their bytes.</summary>
    private Dictionary<string, PdfObject>? _strings;

    /// <summary>
    /// The key of each text the document's names read as, null for a text several of them read as; null until one is asked
    /// for.
    /// </summary>
    private Dictionary<string, PdfString?>? _sole;

    /// <summary>The same two by the text each key reads as, the key whose bytes come first where several read as one text.</summary>
    private Dictionary<string, (string Key, PdfObject Value)>? _namesByText;

    private Dictionary<string, (string Key, PdfObject Value)>? _stringsByText;

    /// <summary>
    /// Gives where <paramref name="value"/>, a go-to action's <c>/D</c> or an item's <c>/Dest</c>, leads: an explicit
    /// destination, or a named one looked up — its value an explicit destination, or a dictionary whose <c>/D</c> is one.
    /// </summary>
    public PdfDestination? Read(PdfObject value) => value.Resolve() switch
    {
        PdfArray array => Explicit(array),
        PdfName name => Named(name),
        PdfString name => Named(name),
        _ => null,
    };

    /// <summary>
    /// Gives the explicit destination <paramref name="array"/>: null where it is none ISO 32000 defines (<see cref="Fits"/>), or
    /// where its page is none the page tree lists, a reference to a page object or an index within the document; or, for one
    /// in another file (<paramref name="remote"/>), where its page is no index.
    /// </summary>
    public PdfDestination? Explicit(PdfArray array, bool remote = false)
    {
        if (!HasFit(array, _operands, out var fit) || (remote ? RemotePage(array[0], _operands) : PageOf(array[0])) is not { } page)
        {
            return null;
        }

        return Viewed(array, _operands, page, fit);
    }

    /// <summary>Gives the explicit destination <paramref name="array"/> of another file, as <see cref="Explicit"/> does, where no document is at hand.</summary>
    /// <param name="array">The destination.</param>
    /// <param name="operands">What reads its page, its fit and its operands.</param>
    public static PdfDestination? Remote(PdfArray array, DestinationOperands operands) =>
        HasFit(array, operands, out var fit) && RemotePage(array[0], operands) is { } page ? Viewed(array, operands, page, fit) : null;

    private static bool HasFit(PdfArray array, DestinationOperands operands, out PdfDestinationFit fit)
    {
        fit = default;
        return array.Count >= 2 && operands.Read(array[1]) is PdfName name && PdfDestinationFit.TryCreate(name.Value, out fit) && Fits(fit.Value, array, operands);
    }

    private static PdfDestination Viewed(PdfArray array, DestinationOperands operands, PdfPageIndex page, PdfDestinationFit fit)
    {
        var read = new PdfDestination(page) { Fit = fit };
        return fit.Value switch
        {
            "XYZ" => read with { Left = Number(array, 2), Top = Number(array, 3), Zoom = PdfMagnification.TryCreate(Number(array, 4) ?? 0, out var zoom) ? zoom : null },
            "FitH" or "FitBH" => read with { Top = Number(array, 2) },
            "FitV" or "FitBV" => read with { Left = Number(array, 2) },
            "FitR" => read with { Left = Number(array, 2), Bottom = Number(array, 3), Right = Number(array, 4), Top = Number(array, 5) },
            _ => read,
        };

        // Null for an operand the array does not give, gives as null, or gives as no finite number.
        double? Number(PdfArray array, int index) =>
            index < array.Count && operands.Read(array[index]).AsNumber() is { } value && double.IsFinite(value) ? value : null;
    }

    /// <summary>Gives the key a name or a string names a destination by: its bytes, a character each.</summary>
    public static string KeyOf(PdfObject name) => name is PdfName named ? named.Value : DestinationMap.Key((PdfString)name);

    /// <summary>
    /// Gives what names the destination whose name reads as <paramref name="text"/>, as the document holds it: a string of the
    /// bytes the <c>/Dests</c> name tree has, which a viewer compares, or else the name the catalog's <c>/Dests</c> has. One the
    /// document lacks is named by the text itself.
    /// </summary>
    public PdfObject KeyFor(string text)
    {
        _stringsByText ??= ByText(_strings ??= Strings());

        if (_stringsByText.TryGetValue(text, out var read))
        {
            return new PdfString(System.Text.Encoding.Latin1.GetBytes(read.Key));
        }

        _namesByText ??= ByText(_names ??= Names());
        return _namesByText.TryGetValue(text, out read) ? PdfName.Get(read.Key) : PdfString.FromText(text);
    }

    /// <summary>
    /// Tells whether the destination <paramref name="name"/>, a name or a string, names leads to a page, and gives no
    /// structure destination (<c>/SD</c>, PDF 2.0) beside it.
    /// </summary>
    public bool LacksElement(PdfObject name)
    {
        if (Named(name) is null || Value(name is PdfName, KeyOf(name)) is not { } value)
        {
            return false;
        }

        if (value is not PdfReference reference)
        {
            return !IsStructured(value);
        }

        if (!_chain.TryRecall(reference, _structured, out var key, out var structured))
        {
            structured = IsStructured(_chain.Value(reference, key));
            ReferenceChain.Remember(reference, _structured, key, structured);
        }

        return !structured;

        static bool IsStructured(PdfObject held) => held is PdfDictionary dictionary && dictionary.GetRaw(Sd) is not (null or PdfNull);
    }

    /// <summary>
    /// Gives the key of the one name that reads as <paramref name="text"/>, as a string of its bytes, which a copy that holds
    /// its page writes as it is (<see cref="DestinationsMerge"/>); null where the document has none, or several.
    /// </summary>
    public PdfString? SoleKey(string text) => Sole().GetValueOrDefault(text);

    /// <summary>Tells whether a name of the document reads as <paramref name="text"/>.</summary>
    public bool Holds(string text) => Sole().ContainsKey(text);

    private Dictionary<string, PdfString?> Sole()
    {
        if (_sole is not null)
        {
            return _sole;
        }

        _sole = new Dictionary<string, PdfString?>(StringComparer.Ordinal);

        foreach (var key in (_strings ??= Strings()).Keys.Concat((_names ??= Names()).Keys))
        {
            var text = NameKeys.TextOf(key);
            _sole[text] = _sole.ContainsKey(text) ? null : new PdfString(System.Text.Encoding.Latin1.GetBytes(key));
        }

        return _sole;
    }

    /// <summary>
    /// Gives where the named destination <paramref name="name"/>, a name or a string, leads; null for nowhere.
    /// </summary>
    private PdfDestination? Named(PdfObject name)
    {
        var key = (name is PdfName, KeyOf(name));

        if (!_landed.TryGetValue(key, out var landed))
        {
            landed = Value(key.Item1, key.Item2) is { } named
                ? Memoized(named, _values, static (reader, value) => value is PdfDictionary dictionary ? reader.OfDictionary(dictionary) : reader.ExplicitOf(value))
                : null;

            // A long name is looked up again rather than held: a file compresses thousands of them to nothing.
            if (key.Item2.Length <= MaxHeld)
            {
                _landed.Add(key, landed);
            }
        }

        return landed;
    }

    private PdfDestination? OfDictionary(PdfDictionary dictionary) =>
        dictionary.GetRaw(D) is { } value ? Memoized(value, _explicit, static (reader, held) => reader.ExplicitOf(held)) : null;

    private PdfDestination? ExplicitOf(PdfObject value) => value is PdfArray array ? Explicit(array) : null;

    /// <summary>Reads where <paramref name="value"/>, resolved, leads: once for each object it is read from.</summary>
    private PdfDestination? Memoized(
        PdfObject value, Dictionary<PdfObjectId, PdfDestination?> memo, Func<DestinationReader, PdfObject, PdfDestination?> read)
    {
        if (value is not PdfReference reference)
        {
            return read(this, value);
        }

        if (!_chain.TryRecall(reference, memo, out var key, out var landed))
        {
            var held = _chain.Value(reference, key);
            _ = admit?.Invoke(held);
            landed = read(this, held);
            ReferenceChain.Remember(reference, memo, key, landed);
        }

        return landed;
    }

    /// <summary>
    /// Gives the value of the named destination whose bytes are <paramref name="key"/>, as an assembly lands it
    /// (<see cref="DestinationMap"/>): by its bytes among the keys of its kind — the catalog's <c>/Dests</c> for a name, the
    /// <c>/Dests</c> name tree for a string —, then of the other kind; then by the text it reads as, a string's key before a
    /// name's, and among keys of one kind the one whose bytes come first. The tree is walked for a string, and for a name only
    /// where <c>/Dests</c> lacks its bytes.
    /// </summary>
    private PdfObject? Value(bool isName, string key)
    {
        _names ??= Names();

        if (isName && _names.TryGetValue(key, out var found))
        {
            return found;
        }

        _strings ??= Strings();

        if (_strings.TryGetValue(key, out found) || (!isName && _names.TryGetValue(key, out found)))
        {
            return found;
        }

        var text = NameKeys.TextOf(key);
        _stringsByText ??= ByText(_strings);
        _namesByText ??= ByText(_names);
        return _stringsByText.TryGetValue(text, out var read) || _namesByText.TryGetValue(text, out read) ? read.Value : null;
    }

    /// <summary>Gives the names of <c>/Dests</c>. A key looked for is never made a name: a name made is held for the process's life.</summary>
    private Dictionary<string, PdfObject> Names()
    {
        var names = new Dictionary<string, PdfObject>(StringComparer.Ordinal);

        if (document.Catalog.GetDictionary(PdfName.Dests) is { } held && admit?.Invoke(held) != false)
        {
            foreach (var (name, value) in held)
            {
                names[name.Value] = value;
            }
        }

        return names;
    }

    private Dictionary<string, PdfObject> Strings()
    {
        var strings = new Dictionary<string, PdfObject>(StringComparer.Ordinal);

        if (document.Catalog.GetDictionary(PdfName.Names)?.GetRaw(PdfName.Dests) is { } root)
        {
            foreach (var (key, value) in NameTreeReader.Read(document, root, PdfName.Dests, admit))
            {
                strings[DestinationMap.Key(key)] = value;
            }
        }

        return strings;
    }

    private static Dictionary<string, (string Key, PdfObject Value)> ByText(Dictionary<string, PdfObject> keys)
    {
        var texts = new Dictionary<string, (string Key, PdfObject Value)>(StringComparer.Ordinal);

        foreach (var (key, value) in keys)
        {
            var text = NameKeys.TextOf(key);

            if (!texts.TryGetValue(text, out var first) || string.CompareOrdinal(key, first.Key) < 0)
            {
                texts[text] = (key, value);
            }
        }

        return texts;
    }

    /// <summary>
    /// Tells whether <paramref name="array"/> gives its fit the operands ISO 32000-1 has it take (Table 151), as pdf.js checks
    /// a destination before it opens one: <c>/XYZ</c> two or three, <c>/FitH</c>, <c>/FitBH</c>, <c>/FitV</c> and
    /// <c>/FitBV</c> one at most, <c>/FitR</c> four, <c>/Fit</c> and <c>/FitB</c> none; each a number, or null but for
    /// <c>/FitR</c>'s. Each may be an object of its own, which pdf.js does not read and ISO 32000-1 (7.3.10) allows. They are counted before one is read: an array of a million references has one read, its fit.
    /// </summary>
    private static bool Fits(string fit, PdfArray array, DestinationOperands operands)
    {
        var (fewest, most) = fit switch
        {
            "XYZ" => (2, 3),
            "FitH" or "FitBH" or "FitV" or "FitBV" => (0, 1),
            "FitR" => (4, 4),
            _ => (0, 0),
        };

        if (array.Count - 2 < fewest || array.Count - 2 > most)
        {
            return false;
        }

        for (var index = 2; index < array.Count; index++)
        {
            var operand = operands.Read(array[index]);

            if (operand is not (PdfInteger or PdfReal) && (fit == "FitR" || operand is not PdfNull))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gives the index of the page <paramref name="value"/> names, by its object or by its index; null for none.</summary>
    private PdfPageIndex? PageOf(PdfObject value)
    {
        var list = document.Pages.Listed();

        if (value is not PdfReference reference)
        {
            return value is PdfInteger { Value: >= 0 } integer && integer.Value < list.Count ? PdfPageIndex.Create((int)integer.Value) : null;
        }

        if (_pages is null)
        {
            _pages = new Dictionary<PdfObjectId, int>(list.Count);

            for (var index = 0; index < list.Count; index++)
            {
                if (list[index].Id is { Number: > 0 } id)
                {
                    _ = _pages.TryAdd(id, index);
                }
            }
        }

        return _pages.TryGetValue(reference.Id, out var page) ? PdfPageIndex.Create(page) : null;
    }

    private static PdfPageIndex? RemotePage(PdfObject value, DestinationOperands operands) =>
        operands.Read(value) is PdfInteger { Value: >= 0 and <= int.MaxValue } integer ? PdfPageIndex.Create((int)integer.Value) : null;
}
