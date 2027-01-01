namespace AdCodicem.Pdf.Html.Css;

/// <summary>The kinds of token CSS Syntax 3 has (section 4), one for each character that opens or closes a block.</summary>
internal enum CssTokenKind : byte
{
    /// <summary>The text has no more tokens.</summary>
    EndOfText,

    /// <summary>A name: <c>color</c>.</summary>
    Ident,

    /// <summary>A name and the parenthesis that follows it: <c>calc(</c>.</summary>
    Function,

    /// <summary>A name after an at sign: <c>@media</c>.</summary>
    AtKeyword,

    /// <summary>A name after a number sign: <c>#logo</c>, <c>#0af</c>.</summary>
    Hash,

    /// <summary>A quoted text, ended by its quote or by the end of the text.</summary>
    String,

    /// <summary>A quoted text that a line break ends.</summary>
    BadString,

    /// <summary>An address without quotes: <c>url(logo.png)</c>.</summary>
    Url,

    /// <summary>An address without quotes that has a character none may have.</summary>
    BadUrl,

    /// <summary>A character that is no other token.</summary>
    Delim,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A number and a percent sign.</summary>
    Percentage,

    /// <summary>A number and its unit: <c>2cm</c>.</summary>
    Dimension,

    /// <summary>A range of characters, read in the value of the <c>unicode-range</c> descriptor alone (section 5.5.11).</summary>
    UnicodeRange,

    /// <summary>White space, however long.</summary>
    WhiteSpace,

    /// <summary><c>&lt;!--</c>.</summary>
    Cdo,

    /// <summary><c>--&gt;</c>.</summary>
    Cdc,

    /// <summary>A colon.</summary>
    Colon,

    /// <summary>A semicolon.</summary>
    Semicolon,

    /// <summary>A comma.</summary>
    Comma,

    /// <summary><c>[</c>.</summary>
    OpenBracket,

    /// <summary><c>]</c>.</summary>
    CloseBracket,

    /// <summary><c>(</c>.</summary>
    OpenParenthesis,

    /// <summary><c>)</c>.</summary>
    CloseParenthesis,

    /// <summary><c>{</c>.</summary>
    OpenBrace,

    /// <summary><c>}</c>.</summary>
    CloseBrace,
}
