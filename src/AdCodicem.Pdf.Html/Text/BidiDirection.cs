namespace AdCodicem.Pdf.Html.Text;

/// <summary>The direction a paragraph is read in.</summary>
internal enum BidiDirection : byte
{
    /// <summary>From left to right.</summary>
    LeftToRight,

    /// <summary>From right to left.</summary>
    RightToLeft,

    /// <summary>That of its first letter, from left to right where it has none (UAX #9, P2 and P3): <c>dir="auto"</c>, <c>unicode-bidi: plaintext</c>.</summary>
    FromText,
}
