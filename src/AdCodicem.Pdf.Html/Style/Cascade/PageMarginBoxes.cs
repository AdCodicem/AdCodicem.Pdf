using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>What is known of each box of the margins of a page before any stylesheet is read.</summary>
internal static class PageMarginBoxes
{
    /// <summary>How many there are.</summary>
    internal const int Count = 16;

    /// <summary>The name of the rule of each, in the order of <see cref="PageMarginBox"/>.</summary>
    private static readonly string[] Names =
    [
        "top-left-corner", "top-left", "top-center", "top-right", "top-right-corner", "right-top", "right-middle", "right-bottom",
        "bottom-right-corner", "bottom-right", "bottom-center", "bottom-left", "bottom-left-corner", "left-bottom", "left-middle", "left-top",
    ];

    /// <summary>How the content of each is aligned where nothing says otherwise (CSS Paged Media 3, section 6.2).</summary>
    private static readonly DeclarationBlock[] Defaults =
    [
        Aligned(Keyword.Right, Keyword.Middle), Aligned(Keyword.Left, Keyword.Middle), Aligned(Keyword.Center, Keyword.Middle), Aligned(Keyword.Right, Keyword.Middle),
        Aligned(Keyword.Left, Keyword.Middle), Aligned(Keyword.Center, Keyword.Top), Aligned(Keyword.Center, Keyword.Middle), Aligned(Keyword.Center, Keyword.Bottom),
        Aligned(Keyword.Left, Keyword.Middle), Aligned(Keyword.Right, Keyword.Middle), Aligned(Keyword.Center, Keyword.Middle), Aligned(Keyword.Left, Keyword.Middle),
        Aligned(Keyword.Right, Keyword.Middle), Aligned(Keyword.Center, Keyword.Bottom), Aligned(Keyword.Center, Keyword.Middle), Aligned(Keyword.Center, Keyword.Top),
    ];

    /// <summary>Gives what the engine says of a box, before any stylesheet.</summary>
    /// <param name="box">The box.</param>
    /// <returns>How its content is aligned.</returns>
    internal static DeclarationBlock DefaultOf(PageMarginBox box) => Defaults[(int)box];

    /// <summary>Finds the box an at-rule is of.</summary>
    /// <param name="tokens">The stylesheet's tokens.</param>
    /// <param name="name">The name of the at-rule.</param>
    /// <returns>The box; null where the name is that of none.</returns>
    internal static PageMarginBox? Find(CssTokenList tokens, in CssToken name)
    {
        for (var index = 0; index < Count; index++)
        {
            if (tokens.ValueIsKeyword(name, Names[index]))
            {
                return (PageMarginBox)index;
            }
        }

        return null;
    }

    private static DeclarationBlock Aligned(Keyword across, Keyword down) => DeclarationBlock.Of(
    [
        new PropertyDeclaration(PropertyId.TextAlign, Keywords.ValueOf(across), IsImportant: false),
        new PropertyDeclaration(PropertyId.VerticalAlign, Keywords.ValueOf(down), IsImportant: false),
    ]);
}
