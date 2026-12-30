namespace AdCodicem.Pdf.Documents;

/// <summary>What an operation makes of one page: its boxes, and where what is drawn on it goes.</summary>
internal sealed record PageGeometryChange
{
    public PdfBoxChange Media { get; init; } = PdfBoxChange.Keep;

    public PdfBoxChange Crop { get; init; } = PdfBoxChange.Keep;

    public PdfBoxChange Bleed { get; init; } = PdfBoxChange.Keep;

    public PdfBoxChange Trim { get; init; } = PdfBoxChange.Keep;

    public PdfBoxChange Art { get; init; } = PdfBoxChange.Keep;

    /// <summary>Gets a value indicating whether the page's user unit becomes 1, its entry taken away.</summary>
    public bool DropsUserUnit { get; init; }

    /// <summary>Gets a value indicating whether the page is shown as it is written, its rotation 0.</summary>
    public bool Unrotates { get; init; }

    /// <summary>Gets where a point of the page goes.</summary>
    public PageMatrix Matrix { get; init; } = PageMatrix.Identity;

    /// <summary>
    /// Gets the part of the page drawn, in the coordinates it had, where the change would otherwise show what lay outside; null where it
    /// shows no more than before.
    /// </summary>
    public PdfRectangle? Clip { get; init; }

    /// <summary>Gets what the page showed before the change, in the coordinates it had, where the change shows more; null where it does not.</summary>
    public PdfRectangle? Seen { get; init; }

    /// <summary>Gets the keys of the boxes cut, or taken away for having nothing in common with the media box.</summary>
    public string Clipped { get; init; } = "";

    /// <summary>Gets a value indicating whether something goes before the page's content: it moves, or a part of it is no longer drawn.</summary>
    public bool Draws => Matrix != PageMatrix.Identity || Clip is not null;

    /// <summary>Gets a value indicating whether the page is written.</summary>
    public bool Changes =>
        (Media, Crop, Bleed, Trim, Art) is not (PdfKeptBox, PdfKeptBox, PdfKeptBox, PdfKeptBox, PdfKeptBox) || DropsUserUnit || Unrotates || Draws;
}
