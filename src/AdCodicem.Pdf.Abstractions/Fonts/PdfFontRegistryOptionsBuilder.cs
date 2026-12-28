using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// Builds a <see cref="PdfFontRegistryOptions"/> a call at a time, from its defaults (<see cref="PdfFontRegistryOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfFontRegistryOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfFontRegistryOptionsBuilder
{
    private PdfFontRegistryOptions _options;

    internal PdfFontRegistryOptionsBuilder(PdfFontRegistryOptions options) => _options = options;

    /// <summary>Registers the font file at <paramref name="path"/>, every face of a collection, which is read when the registry is built and as its glyphs are needed.</summary>
    /// <param name="path">The font file: TrueType, OpenType, a collection, WOFF 1.0 or WOFF 2.0.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public PdfFontRegistryOptionsBuilder AddFont(string path)
    {
        _options = _options with { Fonts = [.. _options.Fonts, new PdfFontFile(path)] };
        return this;
    }

    /// <summary>Registers the font file at <paramref name="path"/> for what <paramref name="configure"/> says it is.</summary>
    /// <param name="path">The font file: TrueType, OpenType, a collection, WOFF 1.0 or WOFF 2.0.</param>
    /// <param name="configure">Says of the font what it is to be taken for, from what it says of itself.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public PdfFontRegistryOptionsBuilder AddFont(string path, Action<PdfFontOptionsBuilder> configure)
    {
        _options = _options with { Fonts = [.. _options.Fonts, new PdfFontFile(path, PdfFontOptionsBuilder.Apply(PdfFontOptions.Default, configure))] };
        return this;
    }

    /// <summary>Registers a font file held in memory, every face of a collection.</summary>
    /// <param name="font">The bytes of the font file, which are not copied and must not change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="font"/> is empty.</exception>
    public PdfFontRegistryOptionsBuilder AddFont(ReadOnlyMemory<byte> font)
    {
        _options = _options with { Fonts = [.. _options.Fonts, new PdfFontData(font)] };
        return this;
    }

    /// <summary>Registers a font file held in memory for what <paramref name="configure"/> says it is.</summary>
    /// <param name="font">The bytes of the font file, which are not copied and must not change.</param>
    /// <param name="configure">Says of the font what it is to be taken for, from what it says of itself.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> is empty.</exception>
    public PdfFontRegistryOptionsBuilder AddFont(ReadOnlyMemory<byte> font, Action<PdfFontOptionsBuilder> configure)
    {
        _options = _options with { Fonts = [.. _options.Fonts, new PdfFontData(font, PdfFontOptionsBuilder.Apply(PdfFontOptions.Default, configure))] };
        return this;
    }

    /// <summary>Registers the font file a stream holds from where it stands, copied into memory: give a path instead where there is one.</summary>
    /// <param name="font">A stream of the font file, read to its end here, and left open.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> holds nothing.</exception>
    public PdfFontRegistryOptionsBuilder AddFont(Stream font)
    {
        _options = _options with { Fonts = [.. _options.Fonts, new PdfFontData(ReadToEnd(font))] };
        return this;
    }

    /// <summary>Registers the font file a stream holds, copied into memory, for what <paramref name="configure"/> says it is.</summary>
    /// <param name="font">A stream of the font file, read to its end here, and left open.</param>
    /// <param name="configure">Says of the font what it is to be taken for, from what it says of itself.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> holds nothing.</exception>
    public PdfFontRegistryOptionsBuilder AddFont(Stream font, Action<PdfFontOptionsBuilder> configure)
    {
        _options = _options with { Fonts = [.. _options.Fonts, new PdfFontData(ReadToEnd(font), PdfFontOptionsBuilder.Apply(PdfFontOptions.Default, configure))] };
        return this;
    }

    /// <summary>Registers every font file of a folder and of those within it, in the order of their paths. What the text is drawn with then depends on what the folder holds.</summary>
    /// <param name="path">The folder.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public PdfFontRegistryOptionsBuilder AddFolder(string path)
    {
        _options = _options with { Fonts = [.. _options.Fonts, new PdfFontFolder(path)] };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontRegistryOptions.SerifFamilies"/>.</summary>
    /// <param name="families">The families, the preferred one first.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException">No family is given, or one is the default value or a generic one.</exception>
    public PdfFontRegistryOptionsBuilder UseForSerif(params ReadOnlySpan<PdfFontFamily> families)
    {
        _options = _options with { SerifFamilies = Named(families) };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontRegistryOptions.SansSerifFamilies"/>.</summary>
    /// <param name="families">The families, the preferred one first.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException">No family is given, or one is the default value or a generic one.</exception>
    public PdfFontRegistryOptionsBuilder UseForSansSerif(params ReadOnlySpan<PdfFontFamily> families)
    {
        _options = _options with { SansSerifFamilies = Named(families) };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontRegistryOptions.MonospaceFamilies"/>.</summary>
    /// <param name="families">The families, the preferred one first.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException">No family is given, or one is the default value or a generic one.</exception>
    public PdfFontRegistryOptionsBuilder UseForMonospace(params ReadOnlySpan<PdfFontFamily> families)
    {
        _options = _options with { MonospaceFamilies = Named(families) };
        return this;
    }

    /// <summary>Sets the families a character of <paramref name="script"/> is looked for in where those a text asks for lack it.</summary>
    /// <param name="script">The script, one of the named ones.</param>
    /// <param name="families">The families, the preferred one first.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException">No family is given, one is the default value, or no character is of <paramref name="script"/>.</exception>
    public PdfFontRegistryOptionsBuilder UseForScript(PdfScript script, params ReadOnlySpan<PdfFontFamily> families)
    {
        _options = _options with
        {
            ScriptFamilies = new Dictionary<PdfScript, IReadOnlyList<PdfFontFamily>>(_options.ScriptFamilies) { [script] = Named(families) },
        };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontRegistryOptions.EmbedRestrictedFonts"/> to true: the application has the right the font does not give.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFontRegistryOptionsBuilder EmbedRestrictedFonts()
    {
        _options = _options with { EmbedRestrictedFonts = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontRegistryOptions.EmbedRestrictedFonts"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFontRegistryOptionsBuilder RefuseRestrictedFonts()
    {
        _options = _options with { EmbedRestrictedFonts = false };
        return this;
    }

    /// <summary>Changes <see cref="PdfFontRegistryOptions.Limits"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the limits to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfFontRegistryOptionsBuilder Limit(Action<PdfReaderLimitsBuilder> configure)
    {
        _options = _options with { Limits = PdfReaderLimitsBuilder.Apply(_options.Limits, configure) };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontRegistryOptions.Limits"/> to <see cref="PdfReaderLimits.Unbounded"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFontRegistryOptionsBuilder WithoutLimits()
    {
        _options = _options with { Limits = PdfReaderLimits.Unbounded };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfFontRegistryOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfFontRegistryOptions Apply(PdfFontRegistryOptions options, Action<PdfFontRegistryOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfFontRegistryOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }

    private static PdfFontFamily[] Named(ReadOnlySpan<PdfFontFamily> families) =>
        families.IsEmpty ? throw new ArgumentException("No family is given.", nameof(families)) : families.ToArray();

    private static byte[] ReadToEnd(Stream font)
    {
        ArgumentNullException.ThrowIfNull(font);
        using var bytes = new MemoryStream();
        font.CopyTo(bytes);
        return bytes.ToArray();
    }
}
