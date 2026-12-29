namespace AdCodicem.Pdf.Documents;

/// <summary>What a save writes before a page's own content: where it goes, and the part of it that is drawn.</summary>
/// <param name="Matrix">Where a point of the content goes.</param>
/// <param name="Clip">The part drawn, in the content's own coordinates; null for all of it.</param>
internal sealed record PageTransform(PageMatrix Matrix, PdfRectangle? Clip = null)
{
    /// <summary>Gets the transformation that leaves a page's content as it is.</summary>
    public static PageTransform None { get; } = new(PageMatrix.Identity);

    /// <summary>
    /// Gives this transformation followed by a change of the page as this one leaves it: one matrix, and the part that both draw.
    /// </summary>
    /// <param name="matrix">Where the change takes a point of the page.</param>
    /// <param name="clip">The part of the page the change draws, in the coordinates it had before it; null for all of it.</param>
    public PageTransform Then(PageMatrix matrix, PdfRectangle? clip = null)
    {
        var drawn = clip is { } part ? Matrix.Inverse().Apply(part) : default(PdfRectangle?);

        return new PageTransform(Matrix.Then(matrix), (Clip, drawn) switch
        {
            (null, _) => drawn,
            (_, null) => Clip,

            // Parts with nothing in common draw nothing: a rectangle without a surface.
            ({ } before, { } after) => before.IntersectionWith(after) ?? new PdfRectangle(before.Left, before.Bottom, before.Left, before.Bottom),
        });
    }
}
