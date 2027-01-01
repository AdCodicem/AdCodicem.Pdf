namespace AdCodicem.Pdf.Html.Style;

/// <summary>How much of a property the declared level has.</summary>
internal enum PropertyStatus
{
    /// <summary>All of what its grammar takes.</summary>
    Supported,

    /// <summary>Less than its specification has: what its grammar takes.</summary>
    Partial,

    /// <summary>Accepted, and nothing done of it, which is right in print.</summary>
    Parsed,
}
