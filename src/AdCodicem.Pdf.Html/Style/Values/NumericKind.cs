namespace AdCodicem.Pdf.Html.Style;

/// <summary>What a numeric value measures, where a grammar asks for one.</summary>
internal enum NumericKind : byte
{
    /// <summary>Nothing: a number.</summary>
    Number,

    /// <summary>Nothing, without a fraction.</summary>
    Integer,

    /// <summary>A share of what the property says.</summary>
    Percentage,

    /// <summary>A length.</summary>
    Length,

    /// <summary>A length, of which a part may be a share of another.</summary>
    LengthPercentage,

    /// <summary>An angle.</summary>
    Angle,

    /// <summary>A duration.</summary>
    Time,

    /// <summary>Dots for a length.</summary>
    Resolution,

    /// <summary>A share of the free space of a grid.</summary>
    Flex,
}
