using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Parameters of the graphics state set together by one operator (ISO 32000-1, 8.4.5): the opacity and the blend mode, which
/// have no operator of their own, and those of lines. A parameter that is null is left as it is.
/// </summary>
/// <remarks>
/// A value: two states that say the same are written once in what uses them (<see cref="PdfContentWriter.UseGraphicsState"/>).
/// PDF/A-1 forbids opacity and blending.
/// </remarks>
public sealed record PdfGraphicsState
{
    /// <summary>Gets the opacity of what is filled, text and images included, from 0, invisible, to 1, opaque.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 1.</exception>
    public double? FillOpacity { get; init => field = Checked(value, 0, 1, nameof(FillOpacity)); }

    /// <summary>Gets the opacity of what is stroked, from 0, invisible, to 1, opaque.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 1.</exception>
    public double? StrokeOpacity { get; init => field = Checked(value, 0, 1, nameof(StrokeOpacity)); }

    /// <summary>Gets how what is painted mixes with what is behind it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no blend mode.</exception>
    public PdfBlendMode? BlendMode
    {
        get;
        init => field = value is null || Enum.IsDefined(value.Value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(BlendMode), value, "The value is no blend mode.");
    }

    /// <summary>Gets the width of lines, in units of user space; 0 is the thinnest a device draws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or no finite number.</exception>
    public double? LineWidth { get; init => field = Checked(value, 0, float.MaxValue, nameof(LineWidth)); }

    /// <summary>Gets the shape at the ends of open lines.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no line cap.</exception>
    public PdfLineCap? LineCap
    {
        get;
        init => field = value is null || Enum.IsDefined(value.Value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(LineCap), value, "The value is no line cap.");
    }

    /// <summary>Gets the shape at the corners of paths.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no line join.</exception>
    public PdfLineJoin? LineJoin
    {
        get;
        init => field = value is null || Enum.IsDefined(value.Value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(LineJoin), value, "The value is no line join.");
    }

    /// <summary>Gets the most a mitered corner may be as long as, in widths of the line: past it, the corner is a bevel.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or no finite number.</exception>
    public double? MiterLimit { get; init => field = Checked(value, 1, float.MaxValue, nameof(MiterLimit)); }

    /// <inheritdoc/>
    /// <remarks>Through the hash .NET seeds for each process: states told apart by their numbers alone spread in a table keyed by them.</remarks>
    public override int GetHashCode() => HashCode.Combine(FillOpacity, StrokeOpacity, BlendMode, LineWidth, LineCap, LineJoin, MiterLimit);

    /// <summary>Gives the graphics state parameter dictionary (ISO 32000-1, Table 58).</summary>
    internal PdfDictionary ToParameters()
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Type, PdfName.Get("ExtGState"));
        Set("LW", LineWidth);
        Set("LC", (int?)LineCap);
        Set("LJ", (int?)LineJoin);
        Set("ML", MiterLimit);
        Set("CA", StrokeOpacity);
        Set("ca", FillOpacity);

        if (BlendMode is { } mode)
        {
            dictionary.Set(PdfName.Get("BM"), PdfName.Get(mode.ToString()));
        }

        return dictionary;

        void Set(string key, double? value)
        {
            if (value is { } given)
            {
                dictionary.Set(PdfName.Get(key), double.IsInteger(given) && Math.Abs(given) < int.MaxValue ? PdfInteger.Create((long)given) : new PdfReal(given));
            }
        }
    }

    private static double? Checked(double? value, double least, double most, string name) =>
        value is null || (value >= least && value <= most)
            ? value
            : throw new ArgumentOutOfRangeException(name, value, $"The value is not from {least} to {most}.");
}
