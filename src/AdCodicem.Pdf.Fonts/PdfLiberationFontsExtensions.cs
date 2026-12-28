namespace AdCodicem.Pdf.Fonts;

/// <summary>Registers the fonts this package holds.</summary>
public static class PdfLiberationFontsExtensions
{
    /// <summary>Registers the Liberation fonts: Sans, Serif and Mono, each regular, bold, italic and bold italic.</summary>
    /// <remarks>
    /// <para>
    /// They have the widths of Arial, Times New Roman and Courier New, and stand for them, for Helvetica, Times and Courier, and for the
    /// generic families, where no other font registered answers to the name. They cover the Latin, Greek and Cyrillic scripts,
    /// and have the letters of Hebrew.
    /// </para>
    /// <para>
    /// Each call decompresses the twelve files, 4.4 MB, which the options and the registry built with them hold: build one registry, and keep it.
    /// </para>
    /// </remarks>
    /// <param name="builder">The options of the registry.</param>
    /// <returns><paramref name="builder"/>, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    public static PdfFontRegistryOptionsBuilder AddLiberationFonts(this PdfFontRegistryOptionsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        foreach (var face in LiberationFace.All)
        {
            builder.AddFont(face.Read());
        }

        return builder;
    }
}
