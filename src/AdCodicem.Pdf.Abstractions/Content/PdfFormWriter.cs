using System.Buffers;
using System.IO.Compression;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Writes a form XObject (ISO 32000-1, 8.10): content of its own, drawn once and shown wherever a page or another form draws it
/// (<see cref="PdfContentWriter.DrawForm"/>) — a letterhead, a stamp, a watermark.
/// </summary>
/// <remarks>
/// <see cref="Finish"/> gives the form as a stream, which a document is given as any object
/// (<see cref="IPdfDocument.AddObject"/>), and <see cref="PdfFormReference"/> says of its reference that it is a form. The form is held in memory until then.
/// </remarks>
/// <example>
/// <code>
/// var form = new PdfFormWriter(new PdfRectangle(0, 0, 200, 50));
/// form.Content.SetFillColor(new PdfRgbColor(0.8, 0, 0)).Rectangle(0, 0, 200, 50).Fill();
/// var stamp = new PdfFormReference(document.AddObject(form.Finish()));
/// </code>
/// </example>
public sealed class PdfFormWriter
{
    private static readonly PdfName S = PdfName.Get("S");

    private readonly ArrayBufferWriter<byte> _content = new();
    private readonly PdfDictionary _dictionary = new();

    /// <summary>Initializes a writer of a form that shows what lies within <paramref name="box"/>.</summary>
    /// <param name="box">The form's bounding box, in its own coordinates: what is drawn past it is not shown.</param>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An edge of <paramref name="box"/> is no finite number.</exception>
    public PdfFormWriter(PdfRectangle box)
        : this(box, null)
    {
    }

    /// <summary>Initializes a writer of a form whose content <paramref name="judge"/> judges as it is said.</summary>
    internal PdfFormWriter(PdfRectangle box, IContentJudge? judge)
    {
        if (box.IsEmpty)
        {
            throw new ArgumentException("A form whose box covers no area shows nothing.", nameof(box));
        }

        foreach (var edge in (ReadOnlySpan<double>)[box.Left, box.Bottom, box.Right, box.Top])
        {
            PdfContentWriter.CheckNumber(edge, nameof(box));
        }

        _dictionary.Set(PdfName.Type, PdfName.XObject);
        _dictionary.Set(PdfName.Subtype, PdfName.Get("Form"));
        _dictionary.Set(PdfName.Get("BBox"), Numbers(box.Left, box.Bottom, box.Right, box.Top));
        Content = new PdfContentWriter(_content) { Judge = judge };
    }

    /// <summary>Gets the writer of what the form draws, which <see cref="Finish"/> finishes: a caller does not.</summary>
    public PdfContentWriter Content { get; }

    /// <summary>
    /// Sets the matrix that takes the form's coordinates to those of what draws it, before the transformation in force there: the
    /// identity unless it is set.
    /// </summary>
    /// <param name="a">The first element of the matrix, the horizontal scale where nothing is turned.</param>
    /// <param name="b">The second element.</param>
    /// <param name="c">The third element.</param>
    /// <param name="d">The fourth element, the vertical scale where nothing is turned.</param>
    /// <param name="e">The horizontal translation.</param>
    /// <param name="f">The vertical translation.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An element is no finite number.</exception>
    /// <exception cref="InvalidOperationException">The form is finished.</exception>
    public PdfFormWriter SetMatrix(double a, double b, double c, double d, double e, double f)
    {
        RefuseFinished();
        PdfContentWriter.CheckNumber(a, nameof(a));
        PdfContentWriter.CheckNumber(b, nameof(b));
        PdfContentWriter.CheckNumber(c, nameof(c));
        PdfContentWriter.CheckNumber(d, nameof(d));
        PdfContentWriter.CheckNumber(e, nameof(e));
        PdfContentWriter.CheckNumber(f, nameof(f));
        _dictionary.Set(PdfName.Get("Matrix"), Numbers(a, b, c, d, e, f));
        return this;
    }

    /// <summary>
    /// Makes the form a transparency group (ISO 32000-1, 11.6.6): what it draws is composed together, then painted as one object
    /// with the opacity and the blend mode in force where it is drawn.
    /// </summary>
    /// <param name="isolated">Whether what it draws is composed apart from what is behind the form, rather than over it.</param>
    /// <param name="knockout">Whether each object it draws replaces those before it, rather than being painted over them.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">The form is finished.</exception>
    public PdfFormWriter AsTransparencyGroup(bool isolated = false, bool knockout = false)
    {
        RefuseFinished();
        var group = new PdfDictionary();
        group.Set(PdfName.Type, PdfName.Get("Group"));
        group.Set(S, PdfName.Get("Transparency"));

        if (isolated)
        {
            group.Set(PdfName.Get("I"), PdfBoolean.True);
        }

        if (knockout)
        {
            group.Set(PdfName.Get("K"), PdfBoolean.True);
        }

        _dictionary.Set(PdfName.Get("Group"), group);
        return this;
    }

    /// <summary>Finishes the form: its content with the resources it names, compressed where that makes it smaller.</summary>
    /// <returns>The form, for a document to be given.</returns>
    /// <exception cref="InvalidOperationException">
    /// The form is finished already, or its content cannot be (<see cref="PdfContentWriter.Finish"/>).
    /// </exception>
    public PdfStream Finish() => FinishAs(compress: true);

    /// <summary>Finishes the form as <see cref="Finish"/> does, its content left as it is unless told to compress it.</summary>
    /// <param name="compress">Whether the content is compressed where that makes it smaller.</param>
    /// <returns>The form.</returns>
    internal PdfStream FinishAs(bool compress)
    {
        _dictionary.Set(PdfName.Resources, Content.Finish());
        var data = _content.WrittenMemory;

        if (!compress)
        {
            return new PdfStream(_dictionary, PdfStreamData.FromMemory(data));
        }

        using var compressed = new MemoryStream();

        using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data.Span);
        }

        if (compressed.Length < data.Length)
        {
            _dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
            data = compressed.ToArray();
        }

        return new PdfStream(_dictionary, PdfStreamData.FromMemory(data));
    }

    private static PdfArray Numbers(params ReadOnlySpan<double> values)
    {
        var numbers = new PdfArray(values.Length);

        foreach (var value in values)
        {
            numbers.Add(double.IsInteger(value) && Math.Abs(value) < int.MaxValue ? PdfInteger.Create((long)value) : new PdfReal(value));
        }

        return numbers;
    }

    private void RefuseFinished()
    {
        if (Content.IsFinished)
        {
            throw new InvalidOperationException("The form is finished.");
        }
    }
}
