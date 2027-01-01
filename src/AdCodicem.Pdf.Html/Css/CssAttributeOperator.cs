namespace AdCodicem.Pdf.Html.Css;

/// <summary>What an attribute's value is to the one of the selector (Selectors 4, section 6).</summary>
internal enum CssAttributeOperator : byte
{
    /// <summary>Anything: <c>[a]</c>.</summary>
    Exists,

    /// <summary>The same: <c>[a=b]</c>.</summary>
    Equals,

    /// <summary>A list with white space between, of which it is one: <c>[a~=b]</c>.</summary>
    Includes,

    /// <summary>The same, or the same and a hyphen first: <c>[a|=b]</c>.</summary>
    DashMatch,

    /// <summary>What starts with it: <c>[a^=b]</c>.</summary>
    Prefix,

    /// <summary>What ends with it: <c>[a$=b]</c>.</summary>
    Suffix,

    /// <summary>What has it in it: <c>[a*=b]</c>.</summary>
    Substring,
}
