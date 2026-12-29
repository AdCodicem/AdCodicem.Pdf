using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>The nine places of a mark, as far from the edges as the library's builders put one that is given no distance.</summary>
internal static class MarkPlaces
{
    private const double FromEdge = 24;

    /// <summary>The places: the name a plan gives each, the one the command line does, and the place.</summary>
    public static readonly (string Name, string Option, PdfMarkPlace Value)[] All =
    [
        ("topLeft", "top-left", At(PdfMarkAnchor.TopLeft, FromEdge, FromEdge)),
        ("topCenter", "top-center", At(PdfMarkAnchor.TopCenter, 0, FromEdge)),
        ("topRight", "top-right", At(PdfMarkAnchor.TopRight, FromEdge, FromEdge)),
        ("middleLeft", "middle-left", At(PdfMarkAnchor.MiddleLeft, FromEdge, 0)),
        ("center", "center", PdfMarkPlace.Center),
        ("middleRight", "middle-right", At(PdfMarkAnchor.MiddleRight, FromEdge, 0)),
        ("bottomLeft", "bottom-left", At(PdfMarkAnchor.BottomLeft, FromEdge, FromEdge)),
        ("bottomCenter", "bottom-center", At(PdfMarkAnchor.BottomCenter, 0, FromEdge)),
        ("bottomRight", "bottom-right", At(PdfMarkAnchor.BottomRight, FromEdge, FromEdge)),
    ];

    /// <summary>Gives the place <paramref name="value"/> of <paramref name="option"/> names.</summary>
    /// <exception cref="ToolUsageException">It names none.</exception>
    public static PdfMarkPlace Named(string value, ToolOption option)
    {
        foreach (var (_, name, place) in All)
        {
            if (name == value)
            {
                return place;
            }
        }

        throw new ToolUsageException($"Invalid value '{value.Printable()}' of {option.Name}: {string.Join(", ", Array.ConvertAll(All, static place => place.Option))}.");
    }

    private static PdfMarkPlace At(PdfMarkAnchor anchor, double horizontal, double vertical) =>
        new() { Anchor = anchor, HorizontalOffset = horizontal, VerticalOffset = vertical };
}
