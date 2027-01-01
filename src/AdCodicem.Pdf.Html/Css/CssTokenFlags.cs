namespace AdCodicem.Pdf.Html.Css;

/// <summary>What a token says beside its kind and its text.</summary>
[Flags]
internal enum CssTokenFlags : byte
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The value is not its characters as written: it has an escape, a null character or half a surrogate pair.</summary>
    Encoded = 1,

    /// <summary>A number with no decimal point and no exponent, which CSS Syntax 3 calls an integer.</summary>
    Integer = 2,

    /// <summary>A hash whose value is a name, so that it can select an id.</summary>
    Id = 4,

    /// <summary>A string or an address that the end of the text ended.</summary>
    Unterminated = 8,
}
