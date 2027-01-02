namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>How a box is placed in what is around it (CSS 2.2, section 9.3).</summary>
internal enum BoxPlacing
{
    /// <summary>In the flow: after what comes before it, in a line or among blocks.</summary>
    InFlow,

    /// <summary>To one side, what comes after it going along it.</summary>
    Float,

    /// <summary>In the block that contains it, whatever else is there.</summary>
    Absolute,
}
