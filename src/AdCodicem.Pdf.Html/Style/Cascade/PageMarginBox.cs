namespace AdCodicem.Pdf.Html.Style;

/// <summary>The boxes of the margins of a page, clockwise from the top left (CSS Paged Media 3, section 5). Each name is that of the rule inside <c>@page</c>.</summary>
internal enum PageMarginBox
{
    /// <summary><c>@top-left-corner</c>.</summary>
    TopLeftCorner,

    /// <summary><c>@top-left</c>.</summary>
    TopLeft,

    /// <summary><c>@top-center</c>.</summary>
    TopCenter,

    /// <summary><c>@top-right</c>.</summary>
    TopRight,

    /// <summary><c>@top-right-corner</c>.</summary>
    TopRightCorner,

    /// <summary><c>@right-top</c>.</summary>
    RightTop,

    /// <summary><c>@right-middle</c>.</summary>
    RightMiddle,

    /// <summary><c>@right-bottom</c>.</summary>
    RightBottom,

    /// <summary><c>@bottom-right-corner</c>.</summary>
    BottomRightCorner,

    /// <summary><c>@bottom-right</c>.</summary>
    BottomRight,

    /// <summary><c>@bottom-center</c>.</summary>
    BottomCenter,

    /// <summary><c>@bottom-left</c>.</summary>
    BottomLeft,

    /// <summary><c>@bottom-left-corner</c>.</summary>
    BottomLeftCorner,

    /// <summary><c>@left-bottom</c>.</summary>
    LeftBottom,

    /// <summary><c>@left-middle</c>.</summary>
    LeftMiddle,

    /// <summary><c>@left-top</c>.</summary>
    LeftTop,
}
