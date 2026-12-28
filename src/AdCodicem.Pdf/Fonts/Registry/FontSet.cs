using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>The faces registered, by the names they answer to. It does not change once it is filled.</summary>
internal sealed class FontSet
{
    private readonly Dictionary<PdfFontFamily, List<RegisteredFont>> _families = [];

    /// <summary>The families the fallback goes through, one each time a face names a new one its own; the faces without a family are in none.</summary>
    private readonly List<List<RegisteredFont>> _order = [];

    /// <summary>
    /// The family of the Liberation fonts that stands for another where no font registered answers to its name: the generic ones, and those
    /// whose widths it has.
    /// </summary>
    private static readonly Dictionary<PdfFontFamily, PdfFontFamily> Substitutes = new()
    {
        [PdfFontFamily.SansSerif] = (PdfFontFamily)"Liberation Sans",
        [(PdfFontFamily)"Arial"] = (PdfFontFamily)"Liberation Sans",
        [(PdfFontFamily)"Helvetica"] = (PdfFontFamily)"Liberation Sans",
        [PdfFontFamily.Serif] = (PdfFontFamily)"Liberation Serif",
        [(PdfFontFamily)"Times"] = (PdfFontFamily)"Liberation Serif",
        [(PdfFontFamily)"Times New Roman"] = (PdfFontFamily)"Liberation Serif",
        [PdfFontFamily.Monospace] = (PdfFontFamily)"Liberation Mono",
        [(PdfFontFamily)"Courier"] = (PdfFontFamily)"Liberation Mono",
        [(PdfFontFamily)"Courier New"] = (PdfFontFamily)"Liberation Mono",
    };

    /// <summary>The first face of each family, weight, width and slope.</summary>
    private readonly Dictionary<(PdfFontFamily, PdfFontWeight, PdfFontWidth, PdfFontSlope), RegisteredFont> _styles = [];
    private readonly HashSet<PdfFontFamily> _ordered = [];
    private readonly Dictionary<PdfFontFamily, IReadOnlyList<PdfFontFamily>> _generic = [];
    private readonly IReadOnlyList<PdfFontFamily>?[] _scripts = new IReadOnlyList<PdfFontFamily>?[UnicodeScript.Count];

    public FontSet(PdfFontRegistryOptions options)
    {
        _generic.Add(PdfFontFamily.Serif, options.SerifFamilies);
        _generic.Add(PdfFontFamily.SansSerif, options.SansSerifFamilies);
        _generic.Add(PdfFontFamily.Monospace, options.MonospaceFamilies);

        foreach (var (script, families) in options.ScriptFamilies)
        {
            _scripts[UnicodeScript.NumberOf(script.Value)] = families;
        }
    }

    /// <summary>Gets the faces, in the order they were registered.</summary>
    public List<RegisteredFont> Fonts { get; } = [];

    /// <summary>Gets the families, each once, in the order their first faces were registered.</summary>
    public List<List<RegisteredFont>> Families => _order;

    /// <summary>Adds a face; gives the face before it that has the same family, weight, width and slope, which stays the one chosen, or null.</summary>
    public RegisteredFont? Add(RegisteredFont font)
    {
        RegisteredFont? first = null;
        Fonts.Add(font);

        foreach (var name in font.Face.FamilyNames)
        {
            if (!_families.TryGetValue(name, out var family))
            {
                _families.Add(name, family = []);
            }

            // The name may have been another family's second one before it was this one's own.
            if (name == font.Face.Family && _ordered.Add(name))
            {
                _order.Add(family);
            }

            var style = (name, font.Face.Weight, font.Face.Width, font.Face.Slope);

            if (_styles.TryGetValue(style, out var same))
            {
                first ??= same;
                continue;
            }

            _styles.Add(style, font);
            family.Add(font);
        }

        return first;
    }

    /// <summary>Adds the faces of the families <paramref name="name"/> stands for that are registered to <paramref name="families"/>.</summary>
    public void Find(PdfFontFamily name, List<List<RegisteredFont>> families)
    {
        var before = families.Count;

        if (_generic.TryGetValue(name, out var names))
        {
            foreach (var family in names)
            {
                Add(family);
            }
        }

        // A generic family for which the options name none that is registered is a name like another, which a font may have been given.
        if (families.Count == before)
        {
            Add(name);
        }

        void Add(PdfFontFamily family)
        {
            if (_families.TryGetValue(family, out var faces)
                || (Substitutes.TryGetValue(family, out var substitute) && _families.TryGetValue(substitute, out faces)))
            {
                families.Add(faces);
            }
        }
    }

    /// <summary>Gives the families the options name for a script; null where they name none.</summary>
    public IReadOnlyList<PdfFontFamily>? OfScript(int script) => _scripts[script];
}
