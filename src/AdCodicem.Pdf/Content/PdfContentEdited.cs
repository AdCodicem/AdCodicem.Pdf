namespace AdCodicem.Pdf.Content;

/// <summary>What an edit made of a content stream.</summary>
internal closed record PdfContentEdited
{
    /// <summary>Nothing in it was to change.</summary>
    public sealed record Unchanged : PdfContentEdited
    {
        /// <summary>The one there is.</summary>
        public static readonly Unchanged Instance = new();
    }

    /// <summary>
    /// It cannot be edited for certain: where an inline image ends was guessed (<see cref="PdfContentImage.Guessed"/>) and its data does not say it (<see cref="PdfInlineImageEnd"/>), and what is to be taken out may start or end in it.
    /// </summary>
    public sealed record Uncertain : PdfContentEdited
    {
        /// <summary>The one there is.</summary>
        public static readonly Uncertain Instance = new();
    }

    /// <summary>It was written again.</summary>
    /// <param name="Patch">What makes it of the content edited.</param>
    /// <param name="EmptiedMarks">The numbers of the marked-content sections nothing is left of, in order.</param>
    /// <param name="IsTextGuessed">
    /// Whether text that stays, after text taken out on its line, may have moved: the font of the latter does not say how far it goes.
    /// </param>
    /// <param name="IsClipWidened">Whether something that stays was clipped by text taken out, and is not any more.</param>
    public sealed record Rewritten(PdfContentPatch Patch, IReadOnlyList<int> EmptiedMarks, bool IsTextGuessed, bool IsClipWidened) : PdfContentEdited;
}
