using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// The names a content stream calls its resources by (ISO 32000-1, 7.8.3), and the resource dictionary that says what they are:
/// <c>/F1</c>, <c>/X1</c>, <c>/GS1</c>…, one for each resource, whatever number of times it is used.
/// </summary>
/// <remarks>
/// Content appended to a page shares the page's names. <see cref="Skip(ReadOnlySpan{char})"/> is told each one its resources
/// give and its content writes, a name its content writes without a resource included, which a new resource would otherwise
/// answer to: the names given start past the highest of theirs. What is kept of them is a number a category, whatever their count.
/// </remarks>
internal sealed class PdfResourceScope
{
    /// <summary>The most digits a name skipped has for its number to count: one longer is none this scope gives, which stays below 19 digits.</summary>
    private const int MaxDigits = 18;

    private readonly Category[] _categories =
    [
        new(PdfName.Font, "F"),
        new(PdfName.XObject, "X"),
        new(PdfName.Get("ExtGState"), "GS"),
        new(PdfName.Get("ColorSpace"), "CS"),
        new(PdfName.Get("Pattern"), "P"),
        new(PdfName.Get("Shading"), "Sh"),
        new(PdfName.Get("Properties"), "MC"),
    ];

    private readonly Dictionary<PdfGraphicsState, PdfName> _states = [];

    /// <summary>Gives the name of font <paramref name="font"/>.</summary>
    public PdfName Font(PdfReference font) => _categories[0].NameOf(font);

    /// <summary>Gives the name of external object <paramref name="external"/>, a form or an image.</summary>
    public PdfName XObject(PdfReference external) => _categories[1].NameOf(external);

    /// <summary>Gives the name of <paramref name="state"/>, one for every state equal to it.</summary>
    public PdfName GraphicsState(PdfGraphicsState state)
    {
        if (!_states.TryGetValue(state, out var name))
        {
            _states.Add(state, name = _categories[2].Add(state.ToParameters()));
        }

        return name;
    }

    /// <summary>Gives the name of color space <paramref name="space"/>.</summary>
    public PdfName ColorSpace(PdfReference space) => _categories[3].NameOf(space);

    /// <summary>Gives the name of pattern <paramref name="pattern"/>.</summary>
    public PdfName Pattern(PdfReference pattern) => _categories[4].NameOf(pattern);

    /// <summary>Gives the name of shading <paramref name="shading"/>.</summary>
    public PdfName Shading(PdfReference shading) => _categories[5].NameOf(shading);

    /// <summary>Gives the name of property list <paramref name="properties"/>.</summary>
    public PdfName Properties(PdfReference properties) => _categories[6].NameOf(properties);

    /// <summary>Has the names given from now on differ from <paramref name="name"/>, in every category.</summary>
    /// <param name="name">A name existing content uses, or its resources give, its escapes resolved.</param>
    public void Skip(ReadOnlySpan<char> name)
    {
        foreach (var category in _categories)
        {
            category.Skip(name);
        }
    }

    /// <summary>Gives the resource dictionary: a category for each kind of resource named, none for the others.</summary>
    public PdfDictionary ToResources()
    {
        var resources = new PdfDictionary();

        foreach (var category in _categories)
        {
            if (category.Entries.Count > 0)
            {
                resources.Set(category.Key, category.Entries.Clone());
            }
        }

        return resources;
    }

    /// <summary>What a reference leads to, which one of the same number in another document does not; hashed through the process's seed.</summary>
    private readonly record struct Resource(PdfObjectId Id, IPdfObjectSource? Source)
    {
        public override int GetHashCode() => HashCode.Combine(Id, Source);
    }

    private sealed class Category(PdfName key, string prefix)
    {
        private readonly Dictionary<Resource, PdfName> _names = [];
        private long _last;

        public PdfName Key { get; } = key;

        public PdfDictionary Entries { get; } = new();

        public PdfName NameOf(PdfReference resource)
        {
            var key = new Resource(resource.Id, resource.Source);

            if (!_names.TryGetValue(key, out var name))
            {
                _names.Add(key, name = Add(resource));
            }

            return name;
        }

        public PdfName Add(PdfObject resource)
        {
            var name = PdfName.Get(string.Create(CultureInfo.InvariantCulture, $"{prefix}{++_last}"));
            Entries.Set(name, resource);
            return name;
        }

        public void Skip(ReadOnlySpan<char> name)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal)
                && name[prefix.Length..] is { Length: > 0 and <= MaxDigits } digits
                && !digits.ContainsAnyExceptInRange('0', '9'))
            {
                _last = Math.Max(_last, long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture));
            }
        }
    }
}
