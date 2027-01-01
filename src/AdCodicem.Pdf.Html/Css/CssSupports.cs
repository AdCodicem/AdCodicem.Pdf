namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Answers the conditions of <c>@supports</c> (CSS Conditional Rules 3, section 6, with the functions of its levels 4 and 5: <c>selector()</c>,
/// <c>font-format()</c> and <c>font-tech()</c>). What it does not know is not supported, which is an answer: there is no unknown here.
/// </summary>
/// <param name="support">What the engine applies.</param>
/// <param name="namespaces">The namespaces of the stylesheet that asks.</param>
internal sealed class CssSupports(ICssSupport support, CssNamespaces namespaces) : CssConditionReader
{
    /// <inheritdoc/>
    protected override CssTruth AnswerToUnreadable => CssTruth.False;

    /// <summary>Gives whether what <c>supports()</c> asks in an <c>@import</c> holds: a condition, or a declaration with no parentheses of its own.</summary>
    /// <param name="values">What is between its parentheses.</param>
    /// <returns>Whether it does.</returns>
    internal bool MatchImport(CssComponentValues values) => Read(values) is { } answer ? answer == CssTruth.True : SupportsDeclaration(values);

    /// <inheritdoc/>
    protected override CssTruth Answer(CssComponentValues values)
    {
        var (tokens, token) = (values.Tokens, values.Current);
        var inside = values.Inside;

        var isSupported = token.Kind == CssTokenKind.OpenParenthesis ? SupportsDeclaration(inside)
            : tokens.ValueIsKeyword(token, "selector") ? support.SupportsSelector(inside, namespaces)
            : tokens.ValueIsKeyword(token, "font-format") ? SupportsFontFormat(inside)
            : tokens.ValueIsKeyword(token, "font-tech") && SupportsFontTechnology(inside);

        return isSupported ? CssTruth.True : CssTruth.False;
    }

    private bool SupportsDeclaration(CssComponentValues values)
    {
        if (values.IsEmpty)
        {
            return false;
        }

        var (tokens, start) = (values.Tokens, values.Current.Start);
        using var tree = CssParser.ParseDeclaration(tokens.Text[start..tokens[values.End - 1].End], new CssSource(nameof(CssSupports)));

        return tree.Count == 1 && support.SupportsDeclaration(tree, tree[0]);
    }

    /// <summary>The formats <see cref="Fonts.PdfFontProgram"/> and its web font source read (CSS Fonts 4, section 11.2).</summary>
    private static bool SupportsFontFormat(CssComponentValues values) =>
        values.TryReadOnly(out var format)
        && (IsKeyword(format, "opentype") || IsKeyword(format, "truetype") || IsKeyword(format, "woff") || IsKeyword(format, "woff2") || IsKeyword(format, "collection"));

    /// <summary>The features of a font the engine draws with (CSS Fonts 4, section 11.1).</summary>
    private static bool SupportsFontTechnology(CssComponentValues values) => values.TryReadOnly(out var technology) && IsKeyword(technology, "features-opentype");
}
