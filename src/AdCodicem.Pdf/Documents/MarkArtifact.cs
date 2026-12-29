using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a mark's content is marked as: a pagination artifact (ISO 32000-1, 14.8.2.2), which is no part of what the document says.</summary>
internal static class MarkArtifact
{
    /// <summary>The first version that has subtypes, ten times its value.</summary>
    private const int Subtyped = 17;

    private static readonly PdfName Pagination = PdfName.Get("Pagination");
    private static readonly PdfName Attached = PdfName.Get("Attached");

    /// <summary>Gets the tag of an artifact.</summary>
    public static PdfName Tag { get; } = PdfName.Get("Artifact");

    /// <summary>
    /// Gives what says what <paramref name="stamp"/> is, by where the reader sees it: a header at the top of the page, a footer at its bottom,
    /// a watermark in its middle; at its sides, or as large as the page as a letterhead is, none of the subtypes PDF names. The edges it
    /// stands by are named too.
    /// </summary>
    /// <param name="stamp">The stamp.</param>
    /// <param name="isFitted">Whether something in it is as large as the page.</param>
    /// <param name="version">The version written, ten times its value: one that has no subtype is given none.</param>
    public static PdfDictionary Of(PdfStamp stamp, bool isFitted, int version)
    {
        var (subtype, edges) = stamp.Place.Anchor switch
        {
            PdfMarkAnchor.TopLeft => ("Header", (string[])["Top", "Left"]),
            PdfMarkAnchor.TopCenter => ("Header", ["Top"]),
            PdfMarkAnchor.TopRight => ("Header", ["Top", "Right"]),
            PdfMarkAnchor.MiddleLeft => (null, ["Left"]),
            PdfMarkAnchor.MiddleRight => (null, ["Right"]),
            PdfMarkAnchor.BottomLeft => ("Footer", ["Bottom", "Left"]),
            PdfMarkAnchor.BottomCenter => ("Footer", ["Bottom"]),
            PdfMarkAnchor.BottomRight => ("Footer", ["Bottom", "Right"]),
            _ => ((string?)"Watermark", []),
        };

        return isFitted ? Of(null, [], version) : Of(subtype, edges, version);
    }

    /// <summary>Gives what says that a line across the page is a header, or a footer, as <paramref name="isHeader"/> says, in the <paramref name="version"/> written.</summary>
    public static PdfDictionary Of(bool isHeader, int version) => isHeader ? Of("Header", ["Top"], version) : Of("Footer", ["Bottom"], version);

    private static PdfDictionary Of(string? subtype, string[] edges, int version)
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
