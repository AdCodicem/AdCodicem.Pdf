namespace AdCodicem.Pdf.Html.Text;

/// <summary>How strictly a line keeps signs from its ends: the values of <c>line-break</c> (CSS Text 3, 5.2).</summary>
/// <remarks><c>auto</c> is <see cref="Normal"/>, which the specification leaves to the engine.</remarks>
internal enum LineStrictness : byte
{
    /// <summary>The most common rules.</summary>
    Normal,

    /// <summary>The fewest, for short lines.</summary>
    Loose,

    /// <summary>The most.</summary>
    Strict,

    /// <summary>None: a line may end after any character.</summary>
    Anywhere,
}
