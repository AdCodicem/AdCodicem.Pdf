using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Writes a content stream (ISO 32000-1, 7.8): what a page, a form or a pattern draws, said in PDF's own operators, each a
/// method that gives the writer back.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> Content is a sequence of graphics objects (ISO 32000-2, figure 9): a path is begun, then painted; text is shown
/// between <see cref="BeginText"/> and <see cref="EndText"/>; the coordinates are transformed, and a form drawn, outside either. A
/// call out of place throws <see cref="InvalidOperationException"/> and writes nothing, and so does <see cref="Finish"/> where
/// something is left open: what is written always reads back as it was said.
/// </para>
/// <para>
/// <b>Coordinates</b> are points from the bottom left corner, until <see cref="Transform"/> says otherwise. Numbers are written
/// with four decimals at most, and with ten where they multiply coordinates, in the first four elements of a matrix.
/// </para>
/// <para>
/// <b>Resources</b> — a font, a form, an image — are given as references to objects of the document the content goes into, and
/// named by the writer. <see cref="Finish"/> gives the dictionary that says what the names mean, which whatever holds the
/// content has as its <c>/Resources</c>.
/// </para>
/// <para>
/// An operator allocates nothing, but the first time a resource is named, and where a buffer the writer keeps grows. A writer is not thread-safe.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// content.Save()
///     .Transform(1, 0, 0, 1, 72, 720)
///     .SetFillColor(new PdfRgbColor(0.9, 0.9, 1))
///     .Rectangle(0, 0, 200, 40)
///     .Fill()
///     .Restore();
/// </code>
/// </example>
public sealed class PdfContentWriter
{
    /// <summary>The room an operator with numbers and a name the writer gave is written in: six numbers, the most one takes, and its name.</summary>
    private const int OperationRoom = (6 * (ContentNumber.MaxLength + 1)) + 48;

    /// <summary>How many bytes of the codes of two bytes are written at a time.</summary>
    private const int PieceRoom = 512;

    /// <summary>A literal string's bytes that are written escaped: a parenthesis, a backslash and a carriage return.</summary>
    private static readonly SearchValues<byte> LiteralEscaped = SearchValues.Create("()\\\r"u8);

    private readonly IBufferWriter<byte> _output;
    private readonly PdfResourceScope _resources;
    private readonly PdfObjectSerializer _serializer = new();

    /// <summary>What an operand the caller builds is written into first, so that one refused leaves nothing in the output.</summary>
    private ArrayBufferWriter<byte>? _prepared;

    private ContentPlaces _place = ContentPlaces.Page;

    /// <summary>What the graphics state in force has, then what each state saved had, the first saved first.</summary>
    private ContentSettings _settings;
    private ContentSettings[] _savedSettings = new ContentSettings[16];

    /// <summary>How many graphics states are saved.</summary>
    private int _saved;

    /// <summary>How many marked-content sequences are open, and how many of them opened in the text object open.</summary>
    private int _marked;
    private int _markedInText;

    /// <summary>Initializes a writer of one content stream.</summary>
    /// <param name="output">What receives the content, as it is said.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
    public PdfContentWriter(IBufferWriter<byte> output)
        : this(output, new PdfResourceScope())
    {
    }

    /// <summary>Initializes a writer that names its resources in a scope others may share.</summary>
    internal PdfContentWriter(IBufferWriter<byte> output, PdfResourceScope resources)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(resources);
        _output = output;
        _resources = resources;
    }

    /// <summary>Gets what judges the content as it is said; null, as for every content but a caller's drawing on a document that claims a conformance, where nothing does.</summary>
    internal IContentJudge? Judge { get; set; }

    /// <summary>
    /// Gives a writer of a content of its own within this one, which names its resources in the same scope: it can neither end what is around it nor, once finished, leave
    /// anything open. Nothing is written here until it is.
    /// </summary>
    /// <param name="judge">What judges it as it is said.</param>
    internal PdfContentWriter Nest(IContentJudge judge) => new(_output, _resources) { Judge = judge };

    /// <summary>Gets a value indicating whether the content is finished.</summary>
    internal bool IsFinished => _place == ContentPlaces.Finished;

    // The graphics state (ISO 32000-1, 8.4).

    /// <summary>Saves the graphics state, which <see cref="Restore"/> gives back (<c>q</c>).</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">A path or a text object is open, or the content is finished.</exception>
    public PdfContentWriter Save()
    {
        Require(ContentPlaces.Page);
        Write("q"u8);

        if (_saved == _savedSettings.Length)
        {
            Array.Resize(ref _savedSettings, _saved * 2);
        }

        _savedSettings[_saved++] = _settings;
        return this;
    }

    /// <summary>Gives back the graphics state the last <see cref="Save"/> saved (<c>Q</c>): the transformation, the clipping path, the colors, the font.</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">
    /// No state is saved, a path or a text object is open, or the content is finished.
    /// </exception>
    public PdfContentWriter Restore()
    {
        Require(ContentPlaces.Page);

        if (_saved == 0)
        {
            throw new InvalidOperationException("Restore is called with no graphics state saved: each Restore answers a Save.");
        }

        Write("Q"u8);
        _settings = _savedSettings[--_saved];
        return this;
    }

    /// <summary>Transforms the coordinates of what is drawn after (<c>cm</c>), before the transformation in force: (x, y) lies at (a·x + c·y + e, b·x + d·y + f).</summary>
    /// <param name="a">The first element of the matrix, the horizontal scale where nothing is turned.</param>
    /// <param name="b">The second element.</param>
    /// <param name="c">The third element.</param>
    /// <param name="d">The fourth element, the vertical scale where nothing is turned.</param>
    /// <param name="e">The horizontal translation.</param>
    /// <param name="f">The vertical translation.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An element is no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path or a text object is open, or the content is finished.</exception>
    public PdfContentWriter Transform(double a, double b, double c, double d, double e, double f)
    {
        Require(ContentPlaces.Page);
        return Matrix("cm"u8, a, b, c, d, e, f);
    }

    /// <summary>Sets the width of lines (<c>w</c>); 0 is the thinnest a device draws.</summary>
    /// <param name="width">The width, in units of user space.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetLineWidth(double width)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 0);
        return Write("w"u8, width);
    }

    /// <summary>Sets the shape at the ends of open lines (<c>J</c>).</summary>
    /// <param name="cap">The shape.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cap"/> is no line cap.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetLineCap(PdfLineCap cap)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        return Write("J"u8, Defined((int)cap, 2, nameof(cap)));
    }

    /// <summary>Sets the shape at the corners of paths (<c>j</c>).</summary>
    /// <param name="join">The shape.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="join"/> is no line join.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetLineJoin(PdfLineJoin join)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        return Write("j"u8, Defined((int)join, 2, nameof(join)));
    }

    /// <summary>Sets the most a mitered corner may be as long as, in widths of the line (<c>M</c>): past it, the corner is a bevel.</summary>
    /// <param name="limit">The limit.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is less than 1 or no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetMiterLimit(double limit)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        return Write("M"u8, limit);
    }

    /// <summary>Sets the dashes lines are drawn in (<c>d</c>).</summary>
    /// <param name="pattern">The lengths of the dashes and of the gaps between them, in turn, repeated along the line; none for a solid line.</param>
    /// <param name="phase">How far into the pattern the line starts.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException">Every length is 0, once written with four decimals, which draws nothing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A length or <paramref name="phase"/> is negative or no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetDash(ReadOnlySpan<double> pattern, double phase = 0)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        ArgumentOutOfRangeException.ThrowIfLessThan(phase, 0);
        CheckNumber(phase, nameof(phase));
        var any = pattern.IsEmpty;

        foreach (var length in pattern)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(length, 0, nameof(pattern));
            CheckNumber(length, nameof(pattern));
            any |= !ContentNumber.IsWrittenZero(length);
        }

        if (!any)
        {
            throw new ArgumentException("A dash pattern whose lengths are all 0 draws nothing.", nameof(pattern));
        }

        Text("["u8);

        for (var i = 0; i < pattern.Length; i++)
        {
            Number(pattern[i], spaced: i > 0);
        }

        Text("]"u8);
        return Write("d"u8, phase);
    }

    /// <summary>Sets what is kept first of a color an output device cannot reproduce (<c>ri</c>).</summary>
    /// <param name="intent">The rendering intent.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="intent"/> is no rendering intent.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetRenderingIntent(PdfRenderingIntent intent)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        Write(intent switch
        {
            PdfRenderingIntent.AbsoluteColorimetric => "/AbsoluteColorimetric ri"u8,
            PdfRenderingIntent.RelativeColorimetric => "/RelativeColorimetric ri"u8,
            PdfRenderingIntent.Saturation => "/Saturation ri"u8,
            PdfRenderingIntent.Perceptual => "/Perceptual ri"u8,
            _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, "The value is no rendering intent."),
        });
        return this;
    }

    /// <summary>Sets several parameters together, the opacity and the blend mode among them, which nothing else sets (<c>gs</c>).</summary>
    /// <param name="state">The parameters.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter UseGraphicsState(PdfGraphicsState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        Judge?.State(state);
        return Write(_resources.GraphicsState(state), "gs"u8);
    }

    /// <summary>Sets the parameters of <paramref name="state"/>, a graphics state parameter dictionary that is an object of the document.</summary>
    internal PdfContentWriter UseSharedGraphicsState(PdfReference state)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        return Write(_resources.GraphicsState(state), "gs"u8);
    }

    // Paths (ISO 32000-1, 8.5).

    /// <summary>Begins a subpath at a point (<c>m</c>), and a path where none is open.</summary>
    /// <param name="x">The point's horizontal coordinate.</param>
    /// <param name="y">The point's vertical coordinate.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is no finite number.</exception>
    /// <exception cref="InvalidOperationException">A text object is open, the path clips and waits to be painted, or the content is finished.</exception>
    public PdfContentWriter MoveTo(double x, double y)
    {
        Require(ContentPlaces.Page | ContentPlaces.Path);
        Write("m"u8, x, y);
        _place = ContentPlaces.Path;
        return this;
    }

    /// <summary>Draws a straight line to a point (<c>l</c>).</summary>
    /// <param name="x">The point's horizontal coordinate.</param>
    /// <param name="y">The point's vertical coordinate.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is no finite number.</exception>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter LineTo(double x, double y)
    {
        Require(ContentPlaces.Path);
        return Write("l"u8, x, y);
    }

    /// <summary>Draws a cubic Bézier curve to a point (<c>c</c>).</summary>
    /// <param name="x1">The first control point's horizontal coordinate.</param>
    /// <param name="y1">The first control point's vertical coordinate.</param>
    /// <param name="x2">The second control point's horizontal coordinate.</param>
    /// <param name="y2">The second control point's vertical coordinate.</param>
    /// <param name="x3">The horizontal coordinate of the point the curve ends at.</param>
    /// <param name="y3">The vertical coordinate of the point the curve ends at.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is no finite number.</exception>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter CurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
    {
        Require(ContentPlaces.Path);
        return Write("c"u8, x1, y1, x2, y2, x3, y3);
    }

    /// <summary>Closes the subpath with a straight line to where it began (<c>h</c>).</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter ClosePath()
    {
        Require(ContentPlaces.Path);
        return Write("h"u8);
    }

    /// <summary>Adds a rectangle, a closed subpath of its own, to the path (<c>re</c>), and begins a path where none is open.</summary>
    /// <param name="x">The horizontal coordinate of its lower-left corner.</param>
    /// <param name="y">The vertical coordinate of its lower-left corner.</param>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite.</exception>
    /// <exception cref="InvalidOperationException">A text object is open, the path clips and waits to be painted, or the content is finished.</exception>
    public PdfContentWriter Rectangle(double x, double y, double width, double height)
    {
        Require(ContentPlaces.Page | ContentPlaces.Path);
        Write("re"u8, x, y, width, height);
        _place = ContentPlaces.Path;
        return this;
    }

    /// <summary>Strokes the path, which ends it (<c>S</c>).</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter Stroke() => Paint("S"u8);

    /// <summary>Fills the path, which ends it (<c>f</c>): what it winds around a number of times other than zero.</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter Fill() => Paint("f"u8);

    /// <summary>Fills the path, which ends it (<c>f*</c>): what it goes around an odd number of times, so that a shape within another is a hole.</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter FillEvenOdd() => Paint("f*"u8);

    /// <summary>Fills the path as <see cref="Fill"/> does, then strokes it, which ends it (<c>B</c>).</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter FillAndStroke() => Paint("B"u8);

    /// <summary>Fills the path as <see cref="FillEvenOdd"/> does, then strokes it, which ends it (<c>B*</c>).</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter FillEvenOddAndStroke() => Paint("B*"u8);

    /// <summary>Ends the path without painting it (<c>n</c>), as one that only clips is.</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public PdfContentWriter EndPath() => Paint("n"u8);

    /// <summary>
    /// Has what is drawn after the path confined within it, until the graphics state is restored (<c>W</c>): what it winds around a
    /// number of times other than zero. The path is painted, or ended by <see cref="EndPath"/>, next.
    /// </summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open, or it clips already.</exception>
    public PdfContentWriter Clip() => ClipBy("W"u8);

    /// <summary>
    /// Has what is drawn after the path confined within it, until the graphics state is restored (<c>W*</c>): what it goes around an
    /// odd number of times. The path is painted, or ended by <see cref="EndPath"/>, next.
    /// </summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No path is open, or it clips already.</exception>
    public PdfContentWriter ClipEvenOdd() => ClipBy("W*"u8);

    // Color (ISO 32000-1, 8.6 and 8.7).

    /// <summary>Sets the color areas and text are filled in (<c>g</c>, <c>rg</c> or <c>k</c>).</summary>
    /// <param name="color">The color.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetFillColor(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        Judge?.Color(color);
        _settings &= ~ContentSettings.FillSpace;
        return color switch
        {
            PdfGrayColor gray => Write("g"u8, gray.Level),
            PdfRgbColor rgb => Write("rg"u8, rgb.Red, rgb.Green, rgb.Blue),
            PdfCmykColor cmyk => Write("k"u8, cmyk.Cyan, cmyk.Magenta, cmyk.Yellow, cmyk.Black),
        };
    }

    /// <summary>Sets the color lines are stroked in (<c>G</c>, <c>RG</c> or <c>K</c>).</summary>
    /// <param name="color">The color.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetStrokeColor(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        Judge?.Color(color);
        _settings &= ~ContentSettings.StrokeSpace;
        return color switch
        {
            PdfGrayColor gray => Write("G"u8, gray.Level),
            PdfRgbColor rgb => Write("RG"u8, rgb.Red, rgb.Green, rgb.Blue),
            PdfCmykColor cmyk => Write("K"u8, cmyk.Cyan, cmyk.Magenta, cmyk.Yellow, cmyk.Black),
        };
    }

    /// <summary>Fills in the colors of another color space than the device's — a spot color, one an ICC profile gives (<c>cs</c>).</summary>
    /// <param name="space">The color space, an object of the document; <see cref="SetFillComponents"/> gives the color in it.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="space"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetFillColorSpace(PdfReference space)
    {
        ArgumentNullException.ThrowIfNull(space);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        _settings |= ContentSettings.FillSpace;
        return Write(_resources.ColorSpace(space), "cs"u8);
    }

    /// <summary>Strokes in the colors of another color space than the device's — a spot color, one an ICC profile gives (<c>CS</c>).</summary>
    /// <param name="space">The color space, an object of the document; <see cref="SetStrokeComponents"/> gives the color in it.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="space"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetStrokeColorSpace(PdfReference space)
    {
        ArgumentNullException.ThrowIfNull(space);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        _settings |= ContentSettings.StrokeSpace;
        return Write(_resources.ColorSpace(space), "CS"u8);
    }

    /// <summary>Sets the color areas and text are filled in, in the color space <see cref="SetFillColorSpace"/> set (<c>scn</c>).</summary>
    /// <param name="components">The color's components, as many as the space has: 1 to 32.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException">There is none, or more than 32.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A component is no finite number.</exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="SetFillColorSpace"/> set no color space, or another color, a pattern or a <see cref="Restore"/> took it back; a path is
    /// open; or the content is finished.
    /// </exception>
    public PdfContentWriter SetFillComponents(params ReadOnlySpan<double> components) => Components("scn"u8, ContentSettings.FillSpace, components);

    /// <summary>Sets the color lines are stroked in, in the color space <see cref="SetStrokeColorSpace"/> set (<c>SCN</c>).</summary>
    /// <param name="components">The color's components, as many as the space has: 1 to 32.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException">There is none, or more than 32.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A component is no finite number.</exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="SetStrokeColorSpace"/> set no color space, or another color, a pattern or a <see cref="Restore"/> took it back; a path is
    /// open; or the content is finished.
    /// </exception>
    public PdfContentWriter SetStrokeComponents(params ReadOnlySpan<double> components) => Components("SCN"u8, ContentSettings.StrokeSpace, components);

    /// <summary>Fills areas and text with a pattern: a tile repeated, or a gradient (<c>scn</c> in the <c>Pattern</c> color space).</summary>
    /// <param name="pattern">The pattern, an object of the document that gives its own colors.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetFillPattern(PdfReference pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        _settings &= ~ContentSettings.FillSpace;
        return Write("/Pattern cs"u8).Write(_resources.Pattern(pattern), "scn"u8);
    }

    /// <summary>Strokes lines with a pattern: a tile repeated, or a gradient (<c>SCN</c> in the <c>Pattern</c> color space).</summary>
    /// <param name="pattern">The pattern, an object of the document that gives its own colors.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetStrokePattern(PdfReference pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        _settings &= ~ContentSettings.StrokeSpace;
        return Write("/Pattern CS"u8).Write(_resources.Pattern(pattern), "SCN"u8);
    }

    /// <summary>Paints a gradient over everything the clipping path lets through (<c>sh</c>).</summary>
    /// <param name="shading">The shading, an object of the document.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shading"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path or a text object is open, or the content is finished.</exception>
    public PdfContentWriter DrawShading(PdfReference shading)
    {
        ArgumentNullException.ThrowIfNull(shading);
        Require(ContentPlaces.Page);
        return Write(_resources.Shading(shading), "sh"u8);
    }

    // External objects and inline images (ISO 32000-1, 8.8 to 8.10).

    /// <summary>Draws a form (<c>Do</c>), where its own matrix and the transformation in force put it.</summary>
    /// <param name="form">The form, an object of the document (<see cref="PdfFormWriter"/>).</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="form"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path or a text object is open, or the content is finished.</exception>
    public PdfContentWriter DrawForm(PdfFormReference form)
    {
        ArgumentNullException.ThrowIfNull(form);
        Require(ContentPlaces.Page);
        return Write(_resources.XObject(form.Reference), "Do"u8);
    }

    /// <summary>
    /// Draws an image over the unit square (<c>Do</c>): <see cref="Transform"/> gives it its place and its size first,
    /// <c>Transform(width, 0, 0, height, x, y)</c>.
    /// </summary>
    /// <param name="image">The image, an object of the document.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A path or a text object is open, or the content is finished.</exception>
    public PdfContentWriter DrawImage(PdfImageReference image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Require(ContentPlaces.Page);
        return Write(_resources.XObject(image.Reference), "Do"u8);
    }

    /// <summary>
    /// Draws an image written in the content itself over the unit square (<c>BI</c>, <c>ID</c>, <c>EI</c>), for one of a few
    /// kilobytes used once. The length of its data is written with it (ISO 32000-2, 8.9.7), so that a reader does
    /// not have to look for where it ends. Some look all the same, and may take an <c>EI</c> between white space in the data for its end:
    /// an image whose data may hold one, uncompressed most of all, is safer as an object (<see cref="DrawImage"/>).
    /// </summary>
    /// <param name="parameters">
    /// The image's entries (ISO 32000-1, Table 93) — its width, its height, its color space, its filter… —, the names in full or
    /// abbreviated, and every value direct.
    /// </param>
    /// <param name="data">The image's data, encoded as its filter says.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="parameters"/> gives the length, which the writer gives.</exception>
    /// <exception cref="PdfWriteException">An entry holds a reference, a stream or another value content cannot.</exception>
    /// <exception cref="InvalidOperationException">A path or a text object is open, or the content is finished.</exception>
    public PdfContentWriter DrawInlineImage(PdfDictionary parameters, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        Require(ContentPlaces.Page);

        if (parameters.ContainsKey(PdfName.Length) || parameters.ContainsKey(PdfName.Get("L")))
        {
            throw new ArgumentException("The writer gives an inline image's length itself.", nameof(parameters));
        }

        Judge?.InlineImage(parameters);
        var prepared = BeginOperand();
        prepared.Write("BI\n"u8);

        foreach (var (key, value) in parameters)
        {
            Prepare(key);
            prepared.Write(" "u8);
            Prepare(value);
            prepared.Write("\n"u8);
        }

        prepared.Write("/L "u8);
        var room = prepared.GetSpan(11);
        _ = Utf8Formatter.TryFormat(data.Length, room, out var written);
        prepared.Advance(written);
        prepared.Write("\nID "u8);
        _output.Write(prepared.WrittenSpan);
        _output.Write(data);
        return Write("\nEI"u8);
    }

    // Text (ISO 32000-1, clause 9).

    /// <summary>Begins a text object (<c>BT</c>), its first line at the origin.</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">A path or a text object is open, or the content is finished.</exception>
    public PdfContentWriter BeginText()
    {
        Require(ContentPlaces.Page);
        Write("BT"u8);
        _place = ContentPlaces.Text;
        return this;
    }

    /// <summary>Ends the text object (<c>ET</c>).</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No text object is open, or marked content begun in it is.</exception>
    public PdfContentWriter EndText()
    {
        Require(ContentPlaces.Text);

        if (_markedInText > 0)
        {
            throw new InvalidOperationException("EndText is called with marked content open that the text object began: it ends there.");
        }

        Write("ET"u8);
        _place = ContentPlaces.Page;
        return this;
    }

    /// <summary>Sets the font text is shown in and its size (<c>Tf</c>).</summary>
    /// <param name="font">The font, an object of the document.</param>
    /// <param name="size">The size, in units of text space: points, where nothing is transformed.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetFont(PdfFontReference font, double size)
    {
        ArgumentNullException.ThrowIfNull(font);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        CheckNumber(size, nameof(size));
        Write(_resources.Font(font.Reference), size, "Tf"u8);
        _settings |= ContentSettings.Font;

        return this;
    }

    /// <summary>Sets the space added after each character (<c>Tc</c>).</summary>
    /// <param name="spacing">The space, in units of text space; negative brings characters together.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="spacing"/> is no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetCharacterSpacing(double spacing)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        return Write("Tc"u8, spacing);
    }

    /// <summary>Sets the space added after each space (<c>Tw</c>): the one-byte code 32 alone, never a code of two bytes.</summary>
    /// <param name="spacing">The space, in units of text space; negative brings words together.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="spacing"/> is no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetWordSpacing(double spacing)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        return Write("Tw"u8, spacing);
    }

    /// <summary>Sets how wide characters are drawn (<c>Tz</c>).</summary>
    /// <param name="percentage">A percentage of their width: 100 is the font's own.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="percentage"/> is no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetHorizontalScaling(double percentage)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        return Write("Tz"u8, percentage);
    }

    /// <summary>Sets the distance between the baselines of two lines, which <see cref="NextLine"/> moves down by (<c>TL</c>).</summary>
    /// <param name="leading">The distance, in units of text space.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="leading"/> is no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetLeading(double leading)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        return Write("TL"u8, leading);
    }

    /// <summary>Sets how text is painted (<c>Tr</c>).</summary>
    /// <param name="mode">The rendering mode.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is no rendering mode.</exception>
    /// <exception cref="InvalidOperationException">
    /// The text object open clips by what it shows, which it does to its end, and <paramref name="mode"/> does not clip; a path is
    /// open; or the content is finished.
    /// </exception>
    public PdfContentWriter SetTextRenderingMode(PdfTextRenderingMode mode)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        var written = Defined((int)mode, 7, nameof(mode));
        var clips = mode >= PdfTextRenderingMode.FillAndClip;

        if (_place == ContentPlaces.Text && !clips && (_settings & ContentSettings.TextClips) != 0)
        {
            throw new InvalidOperationException("SetTextRenderingMode is called in a text object that clips by what it shows, which it does to its end: EndText ends it first.");
        }

        _settings = clips ? _settings | ContentSettings.TextClips : _settings & ~ContentSettings.TextClips;
        return Write("Tr"u8, written);
    }

    /// <summary>Sets how far above the baseline text is shown (<c>Ts</c>): a superscript, or below it where negative.</summary>
    /// <param name="rise">The distance, in units of text space.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rise"/> is no finite number.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter SetTextRise(double rise)
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);
        return Write("Ts"u8, rise);
    }

    /// <summary>Begins a line of text, offset from the start of the one before (<c>Td</c>).</summary>
    /// <param name="x">How far right of it.</param>
    /// <param name="y">How far above it: negative for the line below.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number.</exception>
    /// <exception cref="InvalidOperationException">No text object is open.</exception>
    public PdfContentWriter MoveText(double x, double y)
    {
        Require(ContentPlaces.Text);
        return Write("Td"u8, x, y);
    }

    /// <summary>Begins a line of text where a matrix puts it, in place of the lines before (<c>Tm</c>).</summary>
    /// <param name="a">The first element of the matrix, the horizontal scale where nothing is turned.</param>
    /// <param name="b">The second element.</param>
    /// <param name="c">The third element.</param>
    /// <param name="d">The fourth element, the vertical scale where nothing is turned.</param>
    /// <param name="e">The horizontal coordinate of the line's start.</param>
    /// <param name="f">The vertical coordinate of the line's start.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An element is no finite number.</exception>
    /// <exception cref="InvalidOperationException">No text object is open.</exception>
    public PdfContentWriter SetTextMatrix(double a, double b, double c, double d, double e, double f)
    {
        Require(ContentPlaces.Text);
        return Matrix("Tm"u8, a, b, c, d, e, f);
    }

    /// <summary>Begins the next line of text, below the one before by the leading (<c>T*</c>, <see cref="SetLeading"/>).</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No text object is open.</exception>
    public PdfContentWriter NextLine()
    {
        Require(ContentPlaces.Text);
        return Write("T*"u8);
    }

    /// <summary>Shows text in the font in force (<c>Tj</c>).</summary>
    /// <param name="codes">The character codes, as the font encodes them: not text.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No text object is open, or no font is set.</exception>
    public PdfContentWriter ShowText(ReadOnlySpan<byte> codes)
    {
        RequireFont();
        Literal(codes);
        return Write(" Tj"u8);
    }

    /// <summary>Shows text in the font in force, a composite one whose codes are two bytes long (<c>Tj</c>).</summary>
    /// <param name="codes">The character codes: the glyphs' identifiers, where the font's encoding is <c>Identity-H</c>.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No text object is open, or no font is set.</exception>
    public PdfContentWriter ShowText(ReadOnlySpan<ushort> codes)
    {
        RequireFont();
        Span<byte> bytes = stackalloc byte[PieceRoom];
        Text("("u8);

        while (!codes.IsEmpty)
        {
            var count = Math.Min(codes.Length, PieceRoom / 2);

            for (var i = 0; i < count; i++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes[(2 * i)..], codes[i]);
            }

            Escaped(bytes[..(2 * count)]);
            codes = codes[count..];
        }

        return Write(") Tj"u8);
    }

    /// <summary>Shows text in the font in force, the position adjusted between its pieces (<c>TJ</c>): kerning, or a line justified.</summary>
    /// <param name="pieces">The pieces, in order.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An adjustment is no finite number.</exception>
    /// <exception cref="InvalidOperationException">No text object is open, or no font is set.</exception>
    public PdfContentWriter ShowText(params ReadOnlySpan<PdfTextPiece> pieces)
    {
        RequireFont();

        foreach (ref readonly var piece in pieces)
        {
            CheckNumber(piece.Adjustment, nameof(pieces));
        }

        Text("["u8);

        foreach (ref readonly var piece in pieces)
        {
            if (!piece.Codes.IsEmpty)
            {
                Literal(piece.Codes.Span);
            }

            if (piece.Adjustment != 0)
            {
                Number(piece.Adjustment, spaced: true);
            }
        }

        return Write("] TJ"u8);
    }

    // Marked content (ISO 32000-1, 14.6).

    /// <summary>Begins a sequence of content marked with a tag (<c>BMC</c>), which <see cref="EndMarkedContent"/> ends.</summary>
    /// <param name="tag">What the content is: <c>Artifact</c>, or a tag of the caller's.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is null.</exception>
    /// <exception cref="PdfWriteException">The tag holds a character no byte carries.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter BeginMarkedContent(PdfName tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        Marked(tag, "BMC"u8);
        return Began();
    }

    /// <summary>
    /// Begins a sequence of content marked with a tag and properties written in the content (<c>BDC</c>) — a <c>Span</c> with the
    /// text it stands for, <c>/ActualText</c>, or its language, <c>/Lang</c> —, which <see cref="EndMarkedContent"/> ends.
    /// </summary>
    /// <param name="tag">What the content is.</param>
    /// <param name="properties">Its properties, every value direct.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> or <paramref name="properties"/> is null.</exception>
    /// <exception cref="PdfWriteException">The properties hold a reference, a stream or another value content cannot.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter BeginMarkedContent(PdfName tag, PdfDictionary properties)
    {
        Mark(tag, properties, "BDC"u8);
        return Began();
    }

    /// <summary>
    /// Begins a sequence of content marked with a tag and properties an object of the document holds (<c>BDC</c>) — the layer it
    /// lies on, <c>OC</c> —, which <see cref="EndMarkedContent"/> ends.
    /// </summary>
    /// <param name="tag">What the content is.</param>
    /// <param name="properties">Its properties, an object of the document.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> or <paramref name="properties"/> is null.</exception>
    /// <exception cref="PdfWriteException">The tag holds a character no byte carries.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter BeginMarkedContent(PdfName tag, PdfReference properties)
    {
        Mark(tag, properties, "BDC"u8);
        return Began();
    }

    /// <summary>Ends the sequence of marked content begun last (<c>EMC</c>).</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">
    /// None is open, or the one that is began outside the text object open; or a path is open.
    /// </exception>
    public PdfContentWriter EndMarkedContent()
    {
        Require(ContentPlaces.Page | ContentPlaces.Text);

        if (_marked == 0)
        {
            throw new InvalidOperationException("EndMarkedContent is called with no marked content open.");
        }

        if (_place == ContentPlaces.Text && _markedInText == 0)
        {
            throw new InvalidOperationException("EndMarkedContent is called in a text object the marked content began before: it ends after the text object does.");
        }

        Write("EMC"u8);
        _marked--;
        _markedInText -= _place == ContentPlaces.Text ? 1 : 0;
        return this;
    }

    /// <summary>Marks a point of the content with a tag (<c>MP</c>).</summary>
    /// <param name="tag">What the point is.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is null.</exception>
    /// <exception cref="PdfWriteException">The tag holds a character no byte carries.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter MarkPoint(PdfName tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        Require(ContentPlaces.Page | ContentPlaces.Text);
        Marked(tag, "MP"u8);
        return this;
    }

    /// <summary>Marks a point of the content with a tag and properties written in the content (<c>DP</c>).</summary>
    /// <param name="tag">What the point is.</param>
    /// <param name="properties">Its properties, every value direct.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> or <paramref name="properties"/> is null.</exception>
    /// <exception cref="PdfWriteException">The properties hold a reference, a stream or another value content cannot.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter MarkPoint(PdfName tag, PdfDictionary properties)
    {
        Mark(tag, properties, "DP"u8);
        return this;
    }

    /// <summary>Marks a point of the content with a tag and properties that are an object of the document (<c>DP</c>).</summary>
    /// <param name="tag">What the point is.</param>
    /// <param name="properties">The object that holds its properties.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> or <paramref name="properties"/> is null.</exception>
    /// <exception cref="PdfWriteException">The tag holds a character no byte carries.</exception>
    /// <exception cref="InvalidOperationException">A path is open, or the content is finished.</exception>
    public PdfContentWriter MarkPoint(PdfName tag, PdfReference properties)
    {
        Mark(tag, properties, "DP"u8);
        return this;
    }

    /// <summary>Finishes the content: nothing is written to it after.</summary>
    /// <returns>
    /// The resources the content names, for the <c>/Resources</c> of the page or the form that holds it; empty where it names none.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The content is finished already, or something is left open: a path, a text object, marked content or a graphics state saved.
    /// </exception>
    public PdfDictionary Finish()
    {
        Require(ContentPlaces.Page);

        if (_marked > 0 || _saved > 0)
        {
            throw new InvalidOperationException(_marked > 0
                ? "The content is finished with marked content open: EndMarkedContent ends it."
                : "The content is finished with a graphics state saved: Restore answers each Save.");
        }

        _place = ContentPlaces.Finished;
        return _resources.ToResources();
    }

    private static double Defined(int value, int last, string name) =>
        value >= 0 && value <= last ? value : throw new ArgumentOutOfRangeException(name, value, "The enumeration has no such value.");

    /// <summary>Refuses a number no reader holds; <paramref name="name"/> is the parameter that gave it, left out where several verbs share the check.</summary>
    internal static void CheckNumber(double value, string? name = null)
    {
        if (!ContentNumber.IsWritable(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value is no finite number a reader holds.");
        }
    }

    /// <summary>Refuses an operator called where the content does not take it.</summary>
    private void Require(ContentPlaces allowed, [CallerMemberName] string verb = "")
    {
        if ((_place & allowed) == 0)
        {
            throw new InvalidOperationException(_place switch
            {
                ContentPlaces.Finished => $"{verb} is called on content that is finished.",
                ContentPlaces.Text => $"{verb} is called in a text object: EndText ends it first.",
                ContentPlaces.Clipping => $"{verb} is called on a path that clips: a painting operator, or EndPath, ends it first.",
                ContentPlaces.Path => $"{verb} is called with a path open: a painting operator, or EndPath, ends it first.",
                _ when allowed == ContentPlaces.Text => $"{verb} is called outside a text object: BeginText begins one.",
                _ => $"{verb} is called with no path open: MoveTo or Rectangle begins one.",
            });
        }
    }

    private void RequireFont([CallerMemberName] string verb = "")
    {
        Require(ContentPlaces.Text, verb);

        if ((_settings & ContentSettings.Font) == 0)
        {
            throw new InvalidOperationException($"{verb} is called with no font set: a graphics state restored takes back the one set since it was saved.");
        }
    }

    private PdfContentWriter Paint(ReadOnlySpan<byte> operation, [CallerMemberName] string verb = "")
    {
        Require(ContentPlaces.Path | ContentPlaces.Clipping, verb);
        Write(operation);
        _place = ContentPlaces.Page;
        return this;
    }

    private PdfContentWriter ClipBy(ReadOnlySpan<byte> operation, [CallerMemberName] string verb = "")
    {
        Require(ContentPlaces.Path, verb);
        Write(operation);
        _place = ContentPlaces.Clipping;
        return this;
    }

    private PdfContentWriter Components(ReadOnlySpan<byte> operation, ContentSettings space, ReadOnlySpan<double> components, [CallerMemberName] string verb = "")
    {
        Require(ContentPlaces.Page | ContentPlaces.Text, verb);

        if ((_settings & space) == 0)
        {
            throw new InvalidOperationException($"{verb} is called with no color space set: a color, a pattern, or a graphics state restored, takes back the one set before.");
        }

        if (components.Length is 0 or > 32)
        {
            throw new ArgumentException("A color has 1 to 32 components.", nameof(components));
        }

        foreach (var component in components)
        {
            CheckNumber(component, nameof(components));
        }

        for (var i = 0; i < components.Length; i++)
        {
            Number(components[i], spaced: i > 0);
        }

        Text(" "u8);
        return Write(operation);
    }

    private void Mark(PdfName tag, PdfObject properties, ReadOnlySpan<byte> operation, [CallerMemberName] string verb = "")
    {
        ArgumentNullException.ThrowIfNull(tag);
        ArgumentNullException.ThrowIfNull(properties);
        Require(ContentPlaces.Page | ContentPlaces.Text, verb);
        var prepared = BeginOperand();
        Prepare(tag);
        prepared.Write(" "u8);
        Prepare(properties is PdfReference reference ? _resources.Properties(reference) : properties);
        prepared.Write(" "u8);
        _output.Write(prepared.WrittenSpan);
        Write(operation);
    }

    private void Marked(PdfName tag, ReadOnlySpan<byte> operation)
    {
        var prepared = BeginOperand();
        Prepare(tag);
        prepared.Write(" "u8);
        _output.Write(prepared.WrittenSpan);
        Write(operation);
    }

    private PdfContentWriter Began()
    {
        _marked++;
        _markedInText += _place == ContentPlaces.Text ? 1 : 0;
        return this;
    }

    /// <summary>Gives the buffer the operands of the next operator are prepared in, empty.</summary>
    private ArrayBufferWriter<byte> BeginOperand()
    {
        _prepared ??= new ArrayBufferWriter<byte>();
        _prepared.ResetWrittenCount();
        return _prepared;
    }

    private void Prepare(PdfObject value) => _serializer.Write(value, _prepared!, DirectValues.Instance);

    /// <summary>Writes an operator and its numbers, all or, where one cannot be written, none.</summary>
    private PdfContentWriter Write(ReadOnlySpan<byte> operation, params ReadOnlySpan<double> operands)
    {
        var room = _output.GetSpan(OperationRoom);
        var written = 0;

        foreach (var operand in operands)
        {
            CheckNumber(operand);
            written += ContentNumber.Format(operand, room[written..]);
            room[written++] = (byte)' ';
        }

        operation.CopyTo(room[written..]);
        written += operation.Length;
        room[written++] = (byte)'\n';
        _output.Advance(written);
        return this;
    }

    /// <summary>Writes an operator and the matrix it takes, whose first four elements multiply coordinates.</summary>
    private PdfContentWriter Matrix(ReadOnlySpan<byte> operation, double a, double b, double c, double d, double e, double f)
    {
        CheckNumber(a, nameof(a));
        CheckNumber(b, nameof(b));
        CheckNumber(c, nameof(c));
        CheckNumber(d, nameof(d));
        CheckNumber(e, nameof(e));
        CheckNumber(f, nameof(f));
        var room = _output.GetSpan(OperationRoom);
        var written = 0;

        foreach (var element in (ReadOnlySpan<double>)[a, b, c, d])
        {
            written += ContentNumber.FormatScale(element, room[written..]);
            room[written++] = (byte)' ';
        }

        _output.Advance(written);
        return Write(operation, e, f);
    }

    private PdfContentWriter Write(PdfName resource, ReadOnlySpan<byte> operation)
    {
        Name(resource);
        return Write(operation);
    }

    private void Write(PdfName resource, double operand, ReadOnlySpan<byte> operation)
    {
        Name(resource);
        Write(operation, operand);
    }

    /// <summary>Writes a name the scope gave, which is letters and digits, and a space.</summary>
    private void Name(PdfName name)
    {
        var characters = name.Value;
        var room = _output.GetSpan(characters.Length + 2);
        room[0] = (byte)'/';

        for (var i = 0; i < characters.Length; i++)
        {
            room[i + 1] = (byte)characters[i];
        }

        room[characters.Length + 1] = (byte)' ';
        _output.Advance(characters.Length + 2);
    }

    private void Number(double value, bool spaced)
    {
        var room = _output.GetSpan(ContentNumber.MaxLength + 1);
        room[0] = (byte)' ';
        var start = spaced ? 1 : 0;
        _output.Advance(start + ContentNumber.Format(value, room[start..]));
    }

    private void Text(ReadOnlySpan<byte> bytes) => _output.Write(bytes);

    /// <summary>Writes a literal string, its parentheses, backslashes and carriage returns escaped.</summary>
    private void Literal(ReadOnlySpan<byte> bytes)
    {
        Text("("u8);
        Escaped(bytes);
        Text(")"u8);
    }

    private void Escaped(ReadOnlySpan<byte> bytes)
    {
        while (bytes.IndexOfAny(LiteralEscaped) is >= 0 and var at)
        {
            Text(bytes[..at]);
            Text(bytes[at] switch
            {
                (byte)'(' => "\\("u8,
                (byte)')' => "\\)"u8,
                (byte)'\\' => "\\\\"u8,
                _ => "\\r"u8,
            });
            bytes = bytes[(at + 1)..];
        }

        Text(bytes);
    }

    /// <summary>Refuses what a content stream cannot hold in an operand: a reference, or a stream.</summary>
    private sealed class DirectValues : IPdfReferenceMap
    {
        public static readonly DirectValues Instance = new();

        public bool TryMap(PdfReference reference, out PdfObjectId mapped) => throw Refusal();

        // Asked for the references a repair appends to an array alone, which no operand has.
        public bool TryMap(PdfObjectId id, out PdfObjectId mapped) => throw Refusal();

        public PdfObjectId MapNothing(PdfObjectId id) => throw Refusal();

        public PdfObjectId MapStream(PdfStream stream) => throw Refusal();

        private static PdfWriteException Refusal() =>
            new("An operand of a content stream holds its values directly, and no reference nor stream (ISO 32000-1, 7.8.2).");
    }
}
