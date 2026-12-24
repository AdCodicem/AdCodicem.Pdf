using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Estimates how many bytes each page adds to a part being put together: the objects it leads to that the part does not hold
/// yet, a stream by the length of its data as it is encoded, the others by the text of their values.
/// </summary>
/// <remarks>
/// It follows nearly what the copy follows (<see cref="PdfObjectCopier"/>): not into another page, the page tree or a field's
/// parents. Where it goes further — copies of one resource, which the writer keeps once, the structure a link leads to —, the
/// measures of the parts correct it (<see cref="SplitPacker"/>). An object is read once for each part, whichever pages lead to
/// it, and so are values written in a node of the page tree, which each page that inherits them is written with; the document
/// counts those reads (<see cref="DocumentReads"/>).
/// The walk is a stack of values, never recursion.
/// </remarks>
internal sealed class PageLengths
{
    /// <summary>What an object takes besides its value: its number, its keywords, its row of the cross-reference table.</summary>
    private const int ObjectLength = 40;

    /// <summary>What the delimiters of an array or a dictionary take.</summary>
    private const int DelimitersLength = 4;

    /// <summary>What a number, a reference, a boolean or a null takes, near enough.</summary>
    private const int ScalarLength = 6;

    private static readonly PdfName B = PdfName.Get("B");

    private readonly PdfDocument _document;
    private readonly Action _check;
    private readonly HashSet<PdfObjectId> _apart = [];
    private readonly Dictionary<PdfObjectId, int> _held = [];
    private readonly Stack<PdfObject> _pending = new();

    /// <summary>The objects met, whose values are looked at after those written in the page.</summary>
    private readonly Stack<PdfObject> _met = new();

    /// <summary>What the values inherited come to, written in a page, and the last part they were looked at for.</summary>
    private readonly Dictionary<PdfObject, (int Part, long Length)> _inherited = new(ReferenceEqualityComparer.Instance);
    private int _part;

    /// <summary>Initializes the estimate over <paramref name="document"/>, its first part empty.</summary>
    /// <param name="document">The document.</param>
    /// <param name="check">Called before each page is looked at: throws where the work is to stop.</param>
    public PageLengths(PdfDocument document, Action check)
    {
        _document = document;
        _check = check;
        var list = document.Pages.Listed();

        for (var i = 0; i < list.Count; i++)
        {
            _ = _apart.Add(list[i].Id);
        }

        for (var i = 0; i < list.NodeCount; i++)
        {
            _ = _apart.Add(list.NodeAt(i).Id);
        }

        if (document.Trailer.GetRaw(PdfName.Root) is PdfReference root)
        {
            _ = _apart.Add(root.Id);
        }
    }

    /// <summary>Starts another part, which holds nothing.</summary>
    public void Start() => _part++;

    /// <summary>Gives how many bytes page <paramref name="index"/> adds to the part, which holds what it leads to from now on.</summary>
    public long Add(int index)
    {
        _check();
        var page = _document.Pages[(PdfPageIndex)index];

        // Inherited, they become the page's own.
        var length = ObjectLength + (page.Dictionary.ContainsKey(PdfName.Resources) || page.Resources is not { } inherited ? 0 : Inherited(inherited));

        foreach (var (key, value) in page.Dictionary)
        {
            if (key != B)
            {
                length += Entry(key, value);
            }
        }

        length += Written();

        while (_met.TryPop(out var met))
        {
            _pending.Push(met);
            length += Written();
        }

        return length;
    }

    /// <summary>Gives what the values to look at come to, those of the objects they name left to be looked at.</summary>
    private long Written()
    {
        long length = 0;

        while (_pending.TryPop(out var value))
        {
            length += Length(value);
        }

        return length;
    }

    /// <summary>Gives what <paramref name="value"/>, which a page inherits, comes to written in it.</summary>
    private long Inherited(PdfObject value)
    {
        _document.SplitReads?.CountInherited(value);

        if (!_inherited.TryGetValue(value, out var known) || known.Part != _part)
        {
            _pending.Push(value);
            known = (_part, Written());
            _inherited[value] = known;
        }

        return known.Length;
    }

    private long Length(PdfObject value)
    {
        switch (value)
        {
            case PdfReference reference:
                if (_apart.Contains(reference.Id) || (_held.TryGetValue(reference.Id, out var part) && part == _part))
                {
                    return ScalarLength;
                }

                _held[reference.Id] = _part;
                _met.Push(_document.GetObject(reference.Id));
                return ScalarLength + ObjectLength;
            case PdfStream stream:
                _pending.Push(stream.Dictionary);
                return stream.Data.Length;
            case PdfDictionary dictionary:
                long length = DelimitersLength;

                foreach (var (key, entry) in dictionary)
                {
                    length += Entry(key, entry);
                }

                return length;
            case PdfArray array:
                foreach (var item in array)
                {
                    _pending.Push(item);
                }

                return DelimitersLength;
            case PdfString text:
                return text.Length;
            case PdfName name:
                return name.Value.Length;
            default:
                return ScalarLength;
        }
    }

    private int Entry(PdfName key, PdfObject value)
    {
        if (key == PdfName.Parent)
        {
            return 0;
        }

        _pending.Push(value);
        return key.Value.Length + 1;
    }
}
