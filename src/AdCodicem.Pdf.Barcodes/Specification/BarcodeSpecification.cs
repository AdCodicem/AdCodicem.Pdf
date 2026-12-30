namespace AdCodicem.Pdf.Barcodes;

/// <summary>A code and its size, read from a line of text such as <c>qr?data=https%3A%2F%2Fexample.com&amp;correct=high&amp;width=80</c>.</summary>
/// <remarks>
/// <para>
/// For what cannot call <see cref="QrCode.Create(string, QrCodeOptions?)"/> itself: a template, a command line, a setting. The code is made as the text is read,
/// so that a specification can always be drawn.
/// </para>
/// <para>
/// The text is a symbology, <c>code128</c>, <c>ean13</c>, <c>ean8</c>, <c>upca</c>, <c>upce</c>, <c>pdf417</c>, <c>qr</c> or <c>datamatrix</c>; then, after a
/// question mark, options as <c>name=value</c>, an ampersand between two, in any order and each once:
/// </para>
/// <list type="bullet">
/// <item><description><c>data</c>, which every code needs: the content, where <c>%</c> and two hexadecimal digits are a byte of its UTF-8. A percent sign and an
/// ampersand are written so, <c>%25</c> and <c>%26</c>; any other character may be. A plus sign is a plus sign.</description></item>
/// <item><description><c>width</c>, in points, the quiet zone included, 14,400 at most, as the height.</description></item>
/// <item><description><c>height</c>, in points, the text under the bars included, for a linear code; for a PDF417, which is as large as fits it and the width. The
/// height of a QR Code or a Data Matrix follows its width.</description></item>
/// <item><description><c>correct</c>: <c>low</c>, <c>medium</c>, <c>quartile</c> or <c>high</c> for a QR Code, <c>0</c> to <c>8</c> for a PDF417.</description></item>
/// <item><description><c>gs1=yes</c>, for a Code 128, a QR Code or a Data Matrix: the content is GS1 data, as <see cref="Gs1Data.Parse"/> takes it.</description></item>
/// <item><description><c>text=hide</c>, for a linear code: nothing is printed under the bars.</description></item>
/// </list>
/// <para>
/// Without a size, an EAN or a UPC has its nominal one, modules of 0.33 mm; any other code has modules of 1 point, but a GS1-128 that would be wider than its
/// standard allows, which is as wide as it does. The width of a PDF417 given its height alone follows it. Without a height, the bars of a Code 128 are 15 mm high at least, and those of an EAN or a UPC in proportion to its width.
/// </para>
/// </remarks>
public sealed record BarcodeSpecification
{
    internal BarcodeSpecification(Barcode code, double width, double height, bool showsText)
    {
        Code = code;
        Width = width;
        Height = height;
        ShowsText = showsText;
    }

    /// <summary>Gets the code.</summary>
    public Barcode Code { get; }

    /// <summary>Gets the width it is drawn at, in points, its quiet zone included.</summary>
    public double Width { get; }

    /// <summary>Gets the height it is drawn at, in points, its quiet zone or the text under its bars included.</summary>
    public double Height { get; }

    /// <summary>Gets whether a linear code has its text under it; false for a matrix code, which has none.</summary>
    public bool ShowsText { get; }

    /// <summary>Reads a specification.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The code and its size.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="BarcodeSpecificationException">The text is no specification: the exception says why, and where.</exception>
    public static BarcodeSpecification Parse(string text) =>
        Check(text) switch
        {
            BarcodeSpecification specification => specification,
            BarcodeSpecificationFault fault => throw new BarcodeSpecificationException(fault),
            null => throw new InvalidOperationException("A check gives the specification or the fault."),
        };

    /// <summary>Reads a specification that may be wrong, one a template fills with what a user typed most often.</summary>
    /// <param name="text">The text <see cref="Parse"/> takes.</param>
    /// <returns>The code and its size, or what is wrong and where.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static BarcodeSpecificationCheck Check(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return BarcodeSpecificationReader.Read(text);
    }
}
