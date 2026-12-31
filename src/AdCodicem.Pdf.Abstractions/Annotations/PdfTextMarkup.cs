using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation drawn over pieces of lines of text, where they lie: a highlight, an underline, a strike-out or a zigzag underline.</summary>
public closed record PdfTextMarkup : PdfMarkupAnnotationSpec
{
    private protected PdfTextMarkup(IReadOnlyList<PdfQuad> quads, PdfColor color)
        : base(color)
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

        Quads = new ValueList<PdfQuad>(copy);
    }

    /// <summary>Gets the pieces of lines the annotation lies over, one at least, each of some area.</summary>
    public IReadOnlyList<PdfQuad> Quads { get; }

    /// <summary>Gives the one quad that covers an upright area.</summary>
    private protected static PdfQuad[] QuadsOf(PdfRectangle area) =>
        area.IsEmpty ? throw new ArgumentException("The area is empty.", nameof(area)) : [new PdfQuad(area)];
}
