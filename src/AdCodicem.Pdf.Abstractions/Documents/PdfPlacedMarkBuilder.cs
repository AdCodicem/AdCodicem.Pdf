namespace AdCodicem.Pdf.Documents;

/// <summary>What the builders of the marks that have a place have, beside what every mark's has (<see cref="PdfMarkPlace"/>).</summary>
/// <remarks>
/// Distances are in points on paper, from the mark's own edge, inward. A place given again replaces the one before it; what it is
/// counted from is apart, and stays.
/// </remarks>
/// <typeparam name="TBuilder">The builder, which each call gives back.</typeparam>
public abstract class PdfPlacedMarkBuilder<TBuilder> : PdfMarkBuilder<TBuilder>
    where TBuilder : PdfPlacedMarkBuilder<TBuilder>
{
    private protected PdfPlacedMarkBuilder(PdfMarkId id, PdfMarkPlace place)
        : base(id) => Place = place;

    private protected PdfPlacedMarkBuilder(PdfMark mark, PdfMarkPlace place)
        : base(mark) => Place = place;

    private protected PdfMarkPlace Place { get; private set; }

    /// <summary>Puts the mark in the top left corner.</summary>
    /// <param name="fromLeft">How far from the left edge, in points.</param>
    /// <param name="fromTop">How far from the top edge, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtTopLeft(double fromLeft = 24, double fromTop = 24) => At(PdfMarkAnchor.TopLeft, fromLeft, fromTop);

    /// <summary>Puts the mark in the middle of the top edge.</summary>
    /// <param name="right">How far right of the middle, in points; negative to the left.</param>
    /// <param name="fromTop">How far from the top edge, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtTopCenter(double right = 0, double fromTop = 24) => At(PdfMarkAnchor.TopCenter, right, fromTop);

    /// <summary>Puts the mark in the top right corner.</summary>
    /// <param name="fromRight">How far from the right edge, in points.</param>
    /// <param name="fromTop">How far from the top edge, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtTopRight(double fromRight = 24, double fromTop = 24) => At(PdfMarkAnchor.TopRight, fromRight, fromTop);

    /// <summary>Puts the mark in the middle of the left edge.</summary>
    /// <param name="fromLeft">How far from the left edge, in points.</param>
    /// <param name="up">How far above the middle, in points; negative below.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtMiddleLeft(double fromLeft = 24, double up = 0) => At(PdfMarkAnchor.MiddleLeft, fromLeft, up);

    /// <summary>Puts the mark in the middle of the page.</summary>
    /// <param name="right">How far right of the middle, in points; negative to the left.</param>
    /// <param name="up">How far above the middle, in points; negative below.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtCenter(double right = 0, double up = 0) => At(PdfMarkAnchor.Center, right, up);

    /// <summary>Puts the mark in the middle of the right edge.</summary>
    /// <param name="fromRight">How far from the right edge, in points.</param>
    /// <param name="up">How far above the middle, in points; negative below.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtMiddleRight(double fromRight = 24, double up = 0) => At(PdfMarkAnchor.MiddleRight, fromRight, up);

    /// <summary>Puts the mark in the bottom left corner.</summary>
    /// <param name="fromLeft">How far from the left edge, in points.</param>
    /// <param name="fromBottom">How far from the bottom edge, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtBottomLeft(double fromLeft = 24, double fromBottom = 24) => At(PdfMarkAnchor.BottomLeft, fromLeft, fromBottom);

    /// <summary>Puts the mark in the middle of the bottom edge.</summary>
    /// <param name="right">How far right of the middle, in points; negative to the left.</param>
    /// <param name="fromBottom">How far from the bottom edge, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtBottomCenter(double right = 0, double fromBottom = 24) => At(PdfMarkAnchor.BottomCenter, right, fromBottom);

    /// <summary>Puts the mark in the bottom right corner.</summary>
    /// <param name="fromRight">How far from the right edge, in points.</param>
    /// <param name="fromBottom">How far from the bottom edge, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A distance is no finite number a reader holds.</exception>
    public TBuilder AtBottomRight(double fromRight = 24, double fromBottom = 24) => At(PdfMarkAnchor.BottomRight, fromRight, fromBottom);

    /// <summary>Counts the place from what a reader sees of the page (<see cref="PdfMarkArea.VisibleArea"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder FromVisibleArea() => From(PdfMarkArea.VisibleArea);

    /// <summary>Counts the place from the page once trimmed (<see cref="PdfMarkArea.TrimBox"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder FromTrimBox() => From(PdfMarkArea.TrimBox);

    /// <summary>Counts the place from the whole medium (<see cref="PdfMarkArea.MediaBox"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public TBuilder FromMediaBox() => From(PdfMarkArea.MediaBox);

    private TBuilder At(PdfMarkAnchor anchor, double horizontal, double vertical)
    {
        Place = Place with { Anchor = anchor, HorizontalOffset = horizontal, VerticalOffset = vertical };
        return Self;
    }

    private TBuilder From(PdfMarkArea area)
    {
        Place = Place with { Area = area };
        return Self;
    }
}
