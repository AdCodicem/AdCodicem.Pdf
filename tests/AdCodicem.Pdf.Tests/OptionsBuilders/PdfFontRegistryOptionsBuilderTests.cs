using System.Runtime.InteropServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfFontRegistryOptionsBuilderTests() : OptionsBuilderTests<PdfFontRegistryOptions, PdfFontRegistryOptionsBuilder>(
    new("AddFont", builder => builder.AddFont("a.ttf"), options => Adding(options, new PdfFontFile("a.ttf"))),
    new("AddFont", builder => builder.AddFont("a.ttf", font => font.Italic()), options => Adding(options, new PdfFontFile("a.ttf", Italic))),
    new("AddFont", builder => builder.AddFont(Bytes), options => Adding(options, new PdfFontData(Bytes))),
    new("AddFont", builder => builder.AddFont(Bytes, font => font.Italic()), options => Adding(options, new PdfFontData(Bytes, Italic))),
    new("AddFont", builder => builder.AddFont(new MemoryStream([1, 2])), options => Adding(options, new PdfFontData(Bytes))),
    new("AddFont", builder => builder.AddFont(new MemoryStream([1, 2]), font => font.Italic()), options => Adding(options, new PdfFontData(Bytes, Italic))),
    new("AddFolder", builder => builder.AddFolder("fonts"), options => Adding(options, new PdfFontFolder("fonts"))),
    new("UseForSerif", builder => builder.UseForSerif(Family), options => options with { SerifFamilies = [Family] }),
    new("UseForSansSerif", builder => builder.UseForSansSerif(Family), options => options with { SansSerifFamilies = [Family] }),
    new("UseForMonospace", builder => builder.UseForMonospace(Family), options => options with { MonospaceFamilies = [Family] }),
    new(
        "UseForScript",
        builder => builder.UseForScript(PdfScript.Greek, Family),
        options => options with { ScriptFamilies = new Dictionary<PdfScript, IReadOnlyList<PdfFontFamily>>(options.ScriptFamilies) { [PdfScript.Greek] = [Family] } }),
    new("EmbedRestrictedFonts", builder => builder.EmbedRestrictedFonts(), options => options with { EmbedRestrictedFonts = true }),
    new("RefuseRestrictedFonts", builder => builder.RefuseRestrictedFonts(), options => options with { EmbedRestrictedFonts = false }),
    new("Limit", builder => builder.Limit(limits => limits.CapFontLength(100_000)), options => options with { Limits = options.Limits with { MaxFontLength = 100_000 } }),
    new("WithoutLimits", builder => builder.WithoutLimits(), options => options with { Limits = PdfReaderLimits.Unbounded }))
{
    private static readonly PdfFontFamily Family = (PdfFontFamily)"Inter";
    private static readonly PdfFontOptions Italic = new() { Slope = PdfFontSlope.Italic };
    private static readonly ReadOnlyMemory<byte> Bytes = new byte[] { 1, 2 };

    protected override PdfFontRegistryOptionsBuilder Create() => PdfFontRegistryOptions.CreateBuilder();

    protected override PdfFontRegistryOptions Defaults => PdfFontRegistryOptions.Default;

    protected override PdfFontRegistryOptionsBuilder ToBuilder(PdfFontRegistryOptions options) => options.ToBuilder();

    protected override PdfFontRegistryOptions Build(PdfFontRegistryOptionsBuilder builder) => builder.Build();

    private static PdfFontRegistryOptions Adding(PdfFontRegistryOptions options, PdfFontSource source) => options with { Fonts = [.. options.Fonts, source] };
}
