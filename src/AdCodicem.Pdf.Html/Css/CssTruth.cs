namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The answer to a condition, in the three-valued logic of Media Queries 4 (section 3.1): in this order, <c>and</c> is the least of two, <c>or</c> the most,
/// and <c>not</c> the other end.
/// </summary>
internal enum CssTruth
{
    /// <summary>It does not hold.</summary>
    False,

    /// <summary>It asks for what is not known here, and holds no more than its contrary does.</summary>
    Unknown,

    /// <summary>It holds.</summary>
    True,
}
