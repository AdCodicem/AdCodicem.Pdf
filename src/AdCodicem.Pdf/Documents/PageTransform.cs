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
        return new PageTransform(Matrix.Then(matrix), Within(Clip, clip));
    }

    /// <summary>Gives what this does to the page as <paramref name="before"/>, which it follows, left it.</summary>
    public PageTransform Since(PageTransform before) => this == before ? None
        : new PageTransform(before.Matrix.Inverse().Then(Matrix), Clip is { } clip && Clip != before.Clip ? before.Matrix.Apply(clip) : null);

    /// <summary>Gives what a part of the content and a part of the page, as this leaves it, have in common, in the content's own coordinates; null for all.</summary>
    /// <param name="part">A part of the content; null for all of it.</param>
    /// <param name="ofPage">A part of the page; null for all of it.</param>
    public PdfRectangle? Within(PdfRectangle? part, PdfRectangle? ofPage) => (part, ofPage) switch
    {
        (_, null) => part,
        (null, { } after) => Matrix.Inverse().Apply(after),

        // Parts with nothing in common leave nothing: a rectangle without a surface.
        ({ } before, { } after) => before.IntersectionWith(Matrix.Inverse().Apply(after)) ?? new PdfRectangle(before.Left, before.Bottom, before.Left, before.Bottom),
    };
}
