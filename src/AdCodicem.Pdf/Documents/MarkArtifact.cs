using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a mark's content is marked as: a pagination artifact (ISO 32000-1, 14.8.2.2), which is no part of what the document says.</summary>
internal static class MarkArtifact
{
    /// <summary>The first version that has subtypes, ten times its value.</summary>
    private const int Subtyped = 17;

    /// <summary>The first version that has a subtype for Bates numbers, ten times its value.</summary>
    private const int NamesBates = 20;

    private static readonly PdfName Pagination = PdfName.Get("Pagination");
    private static readonly PdfName Attached = PdfName.Get("Attached");

    /// <summary>Gets the tag of an artifact.</summary>
    public static PdfName Tag { get; } = PdfName.Get("Artifact");

    /// <summary>
    /// Gives what says what <paramref name="stamp"/> is, by where the reader sees it: a header at the top of the page, a footer at its bottom,
    /// a watermark in its middle, but for what an exhibit stamp puts there; at its sides, or as large as the page as a letterhead is, none of the
    /// subtypes PDF names. The edges it stands by are named too.
    /// </summary>
    /// <param name="stamp">The stamp.</param>
    /// <param name="isFitted">Whether something in it is as large as the page.</param>
    /// <param name="version">The version written, ten times its value: one that has no subtype is given none.</param>
    public static PdfDictionary Of(StampLook stamp, bool isFitted, int version)
    {
        var (subtype, edges) = At(stamp.Place.Anchor);
        return isFitted ? Of(version) : Of(version, subtype ?? (edges.Length == 0 && !stamp.IsExhibit ? "Watermark" : null), edges);
    }

    /// <summary>
    /// Gives what says that <paramref name="numbering"/>'s numbers are Bates numbers, in the versions that name them (ISO 32000-2, 14.8.2.2);
    /// before, a header or a footer, by where the reader sees them.
    /// </summary>
    /// <param name="numbering">The numbering.</param>
    /// <param name="version">The version written, ten times its value.</param>
    public static PdfDictionary Of(PdfBatesNumbering numbering, int version)
    {
        var (subtype, edges) = At(numbering.Place.Anchor);
        return Of(version, version >= NamesBates ? "Bates" : subtype, edges);
    }

    /// <summary>Gives what says that a line across the page is a header, or a footer, as <paramref name="isHeader"/> says, in the <paramref name="version"/> written.</summary>
    public static PdfDictionary Of(bool isHeader, int version) => isHeader ? Of(version, "Header", "Top") : Of(version, "Footer", "Bottom");

    /// <summary>Gives what says what something in the margins of a page of a new document is, by where it stands: every version one is written in has the subtypes.</summary>
    /// <param name="anchor">Where: what stands in a corner is by two edges.</param>
    public static PdfDictionary Of(PdfMarkAnchor anchor)
    {
        var (subtype, edges) = At(anchor);
        return Of(Subtyped, subtype, edges);
    }

    /// <summary>Gives the subtype, header or footer, of what stands at <paramref name="anchor"/>, where it has one, and the edges it stands by: none in the middle.</summary>
    private static (string? Subtype, string[] Edges) At(PdfMarkAnchor anchor) => anchor switch
    {
        PdfMarkAnchor.TopLeft => ("Header", ["Top", "Left"]),
        PdfMarkAnchor.TopCenter => ("Header", ["Top"]),
        PdfMarkAnchor.TopRight => ("Header", ["Top", "Right"]),
        PdfMarkAnchor.MiddleLeft => (null, ["Left"]),
        PdfMarkAnchor.MiddleRight => (null, ["Right"]),
        PdfMarkAnchor.BottomLeft => ("Footer", ["Bottom", "Left"]),
        PdfMarkAnchor.BottomCenter => ("Footer", ["Bottom"]),
        PdfMarkAnchor.BottomRight => ("Footer", ["Bottom", "Right"]),
        _ => (null, []),
    };

    private static PdfDictionary Of(int version, string? subtype = null, params string[] edges)
    {
        var properties = new PdfDictionary(3);
        properties.Set(PdfName.Type, Pagination);

        if (subtype is not null && version >= Subtyped)
        {
            properties.Set(PdfName.Subtype, PdfName.Get(subtype));
        }

        if (edges.Length > 0)
        {
            properties.Set(Attached, new PdfArray([.. edges.Select(PdfName.Get)]));
        }

        return properties;
    }
}
