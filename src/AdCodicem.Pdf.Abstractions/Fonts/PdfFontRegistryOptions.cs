using System.Collections.ObjectModel;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Fonts;

/// <summary>What an <see cref="IPdfFontRegistry"/> holds, and which of it a text falls back on. Immutable, and safe to share.</summary>
public sealed record PdfFontRegistryOptions
{
    /// <summary>Gets the options of a registry given no font, which holds the library's own alone, Liberation Sans Regular.</summary>
    public static PdfFontRegistryOptions Default { get; } = new();

    /// <summary>
    /// Gets the fonts registered, in order: where nothing else decides, a character is drawn from the first that has it, the face of
    /// each family nearest to the style being asked before the others. None by
    /// default, and none of the machine's: a text must not look otherwise on another one.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">One of the fonts is null.</exception>
    public IReadOnlyList<PdfFontSource> Fonts
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Fonts));
            PdfFontSource[] fonts = [.. value];
            field = Array.TrueForAll(fonts, font => font is not null) ? Array.AsReadOnly(fonts) : throw new ArgumentException("One of the fonts is null.", nameof(Fonts));
        }
    } = [];

    /// <summary>Gets the families that <see cref="PdfFontFamily.Serif"/> stands for, the preferred one first. None by default. Where none of them is registered, it is Liberation Serif, if that one is.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">A family is the default value, or a generic one.</exception>
    public IReadOnlyList<PdfFontFamily> SerifFamilies
    {
        get;
        init => field = Families(value, nameof(SerifFamilies));
    } = [];

    /// <summary>Gets the families that <see cref="PdfFontFamily.SansSerif"/> stands for, the preferred one first. None by default. Where none of them is registered, it is Liberation Sans, if that one is.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">A family is the default value, or a generic one.</exception>
    public IReadOnlyList<PdfFontFamily> SansSerifFamilies
    {
        get;
        init => field = Families(value, nameof(SansSerifFamilies));
    } = [];

    /// <summary>Gets the families that <see cref="PdfFontFamily.Monospace"/> stands for, the preferred one first. None by default. Where none of them is registered, it is Liberation Mono, if that one is.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">A family is the default value, or a generic one.</exception>
    public IReadOnlyList<PdfFontFamily> MonospaceFamilies
    {
        get;
        init => field = Families(value, nameof(MonospaceFamilies));
    } = [];

    /// <summary>
    /// Gets, for a script, the families a character of it is looked for in where those a text asks for lack it, before every other
    /// font registered. None by default.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">
    /// A script is none of the named ones, so that no character is of it; or a script's families are null, or one is the default value.
    /// </exception>
    public IReadOnlyDictionary<PdfScript, IReadOnlyList<PdfFontFamily>> ScriptFamilies
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(ScriptFamilies));
            var families = new Dictionary<PdfScript, IReadOnlyList<PdfFontFamily>>();

            foreach (var (script, names) in value)
            {
                families.Add(
                    PdfScript.KnownValues.Contains(script) ? script : throw new ArgumentException($"No character is of the script '{script}'.", nameof(ScriptFamilies)),
                    Families(names, nameof(ScriptFamilies), takesGeneric: true));
            }

            field = new ReadOnlyDictionary<PdfScript, IReadOnlyList<PdfFontFamily>>(families);
        }
    } = ReadOnlyDictionary<PdfScript, IReadOnlyList<PdfFontFamily>>.Empty;

    /// <summary>
    /// Gets a value indicating whether a font whose license forbids embedding it, as the font states it
    /// (<see cref="PdfFontFace.Permissions"/>), is registered all the same; false by default. When false, it is left out. Either way it is
    /// reported (<see cref="PdfDiagnosticCode.FontProgramEmbeddingRestricted"/>) in <see cref="IPdfFontRegistry.Diagnostics"/>, and in the
    /// report of each document that embeds the font.
    /// </summary>
    public bool EmbedRestrictedFonts { get; init; }

    /// <summary>
    /// Gets the limits the fonts are read under: <see cref="PdfReaderLimits.MaxFontLength"/> and
    /// <see cref="PdfReaderLimits.MaxCharstringOperations"/> count, of all of them.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfReaderLimits Limits
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Limits));
            field = value;
        }
    } = PdfReaderLimits.Default;

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfFontRegistryOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfFontRegistryOptionsBuilder ToBuilder() => new(this);

    private static ReadOnlyCollection<PdfFontFamily> Families(IReadOnlyList<PdfFontFamily> value, string property, bool takesGeneric = false)
    {
        ArgumentNullException.ThrowIfNull(value, property);
        PdfFontFamily[] families = [.. value];

        foreach (var family in families)
        {
            if (family.Value.Length == 0)
            {
                throw new ArgumentException("A family is the default value, which names none.", property);
            }

            if (!takesGeneric && PdfFontFamily.KnownValues.Contains(family))
            {
                throw new ArgumentException($"'{family}' is a generic family, which stands for others and not for a font.", property);
            }
        }

        return Array.AsReadOnly(families);
    }
}
