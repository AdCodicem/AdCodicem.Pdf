namespace AdCodicem.Pdf.Html.Text;

/// <summary>What a line may do after a character of a text.</summary>
internal enum LineBreakKind : byte
{
    /// <summary>It never ends there: what a reader sees as one character goes on.</summary>
    None,

    /// <summary>It ends there only where nothing else would fit it, under <c>overflow-wrap: anywhere</c> or <c>break-word</c>.</summary>
    Emergency,

    /// <summary>It may end there.</summary>
    Opportunity,

    /// <summary>It may end there, and a hyphen is then drawn: the character is a soft hyphen.</summary>
    Hyphen,

    /// <summary>It ends there.</summary>
    Forced,
}
