using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation drawn over pieces of lines of text, where they lie: a highlight, an underline, a strike-out or a zigzag underline.</summary>
public closed record PdfTextMarkup : PdfColoredAnnotationSpec
{
    private protected PdfTextMarkup(IReadOnlyList<PdfQuad> quads, PdfColor color)
        : base(color)
    {
        Quads = Checked(quads);
    }

    /// <summary>Gets the pieces of lines the annotation lies over, one at least, each of some area.</summary>
    public IReadOnlyList<PdfQuad> Quads { get; }

    /// <summary>Gives the one quad that covers an upright area.</summary>
    private protected static PdfQuad[] QuadsOf(PdfRectangle area) =>
        area.IsEmpty ? throw new ArgumentException("The area is empty.", nameof(area)) : [new PdfQuad(area)];

    /// <summary>Gives a copy of <paramref name="quads"/>, one at least, each of some area.</summary>
    internal static ValueList<PdfQuad> Checked(IReadOnlyList<PdfQuad> quads)
    {
        ArgumentNullException.ThrowIfNull(quads);
        var copy = quads.ToArray();

        if (copy.Length == 0)
        {
            throw new ArgumentException("An annotation of text lies over one quad at least.", nameof(quads));
        }

        if (Array.Exists(copy, static quad => quad.IsEmpty))
        {
            throw new ArgumentException("A quad covers no area: its corners are on one line, or two of them were given in each other's place.", nameof(quads));
        }

        return new ValueList<PdfQuad>(copy);
    }

    /// <summary>Gives the rectangle that holds <paramref name="quads"/>, one at least.</summary>
    internal static PdfRectangle BoundsOf(IReadOnlyList<PdfQuad> quads)
    {
        var bounds = quads[0].Bounds;

        foreach (var quad in quads)
        {
            var other = quad.Bounds;
            bounds = new PdfRectangle(
                Math.Min(bounds.Left, other.Left), Math.Min(bounds.Bottom, other.Bottom), Math.Max(bounds.Right, other.Right), Math.Max(bounds.Top, other.Top));
        }

        return bounds;
    }
}
