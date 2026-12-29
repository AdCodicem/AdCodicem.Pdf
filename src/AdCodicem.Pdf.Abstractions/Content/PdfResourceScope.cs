using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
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
    /// <summary>The most digits a name given has, and one skipped for its number to count: one longer is none this scope gives.</summary>
    private const int MaxDigits = 18;

    /// <summary>The last number of <see cref="MaxDigits"/> digits.</summary>
    private const long MaxNumber = 999_999_999_999_999_999;

    private readonly Category[] _categories;

    private readonly Dictionary<PdfGraphicsState, PdfName> _states = [];

    /// <summary>Initializes a scope whose names all start with <paramref name="prefix"/>, before the letters of their category.</summary>
    /// <param name="prefix">What they start with; empty for the letters alone.</param>
    public PdfResourceScope(string prefix = "") => _categories =
    [
        new(PdfName.Font, prefix + "F"),
        new(PdfName.XObject, prefix + "X"),
        new(PdfName.Get("ExtGState"), prefix + "GS"),
        new(PdfName.Get("ColorSpace"), prefix + "CS"),
        new(PdfName.Get("Pattern"), prefix + "P"),
        new(PdfName.Get("Shading"), prefix + "Sh"),
        new(PdfName.Get("Properties"), prefix + "MC"),
    ];

    /// <summary>The categories of resources this scope names, the only ones whose names a name given could be taken for.</summary>
    public IEnumerable<PdfName> Keys => _categories.Select(static category => category.Key);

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

    /// <summary>Gives the name of graphics state parameter dictionary <paramref name="state"/>, an object of the document.</summary>
    public PdfName GraphicsState(PdfReference state) => _categories[2].NameOf(state);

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

    /// <summary>Gets, for each category, the number the names given start past: what a scope given it skips at once.</summary>
    public long[] Taken => Array.ConvertAll(_categories, static category => category.Last);

    /// <summary>Has the names given from now on start past those of another scope of the same prefix.</summary>
    /// <param name="taken">What that scope's <see cref="Taken"/> was.</param>
    public void Skip(ReadOnlySpan<long> taken)
    {
        for (var i = 0; i < taken.Length; i++)
        {
            _categories[i].Last = Math.Max(_categories[i].Last, taken[i]);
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

        public long Last { get; set; }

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

        /// <exception cref="PdfWriteException">Existing content has the last name there is.</exception>
        public PdfName Add(PdfObject resource)
        {
            if (Last == MaxNumber)
            {
                throw new PdfWriteException($"No name is left for a resource: existing content, or its resources, has /{prefix}{MaxNumber}, the last this library gives.");
            }

            var name = PdfName.Get(string.Create(CultureInfo.InvariantCulture, $"{prefix}{++Last}"));
            Entries.Set(name, resource);
            return name;
        }

        public void Skip(ReadOnlySpan<char> name)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal)
                && name[prefix.Length..] is { Length: > 0 and <= MaxDigits } digits
                && !digits.ContainsAnyExceptInRange('0', '9'))
            {
                Last = Math.Max(Last, long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture));
            }
        }
    }
}
