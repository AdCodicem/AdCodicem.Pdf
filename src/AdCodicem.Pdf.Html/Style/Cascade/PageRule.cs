using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>A selector of a <c>@page</c> rule.</summary>
internal readonly record struct PageRule
{
    /// <summary>How many characters of a name are compared in a step.</summary>
    private const int CharactersPerStep = 64;

    /// <summary>Makes one.</summary>
    /// <param name="selector">The selector.</param>
    /// <param name="body">The index of what its rule declares, which the other selectors of the rule share.</param>
    internal PageRule(CssPageSelector selector, int body)
    {
        (Selector, Body) = (selector, body);
        Steps = 1 + (selector.Name.Length / CharactersPerStep) + selector.Places.Count;
        StepsPerGroup = selector.Places.Sum(place => 1L + ((place.Group.Length > 0 ? place.Group.Length : selector.Name.Length) / CharactersPerStep));
    }

    /// <summary>Gets the selector.</summary>
    internal CssPageSelector Selector { get; }

    /// <summary>Gets the index of what its rule declares.</summary>
    internal int Body { get; }

    /// <summary>Gets how many steps it takes to ask whether a page in no group is one of its own.</summary>
    internal long Steps { get; }

    /// <summary>Gets how many more it takes for each group the page is in.</summary>
    internal long StepsPerGroup { get; }
}

/// <summary>What a <c>@page</c> rule declares, whatever its selectors.</summary>
/// <param name="Context">What it declares of the page.</param>
/// <param name="Boxes">What it declares of the boxes of its margins, each once.</param>
/// <param name="Level">Where it is in the cascade.</param>
/// <param name="Place">Where it is written.</param>
internal sealed record PageRuleBody(DeclarationBlock Context, IReadOnlyList<PageMarginRule> Boxes, CascadeLevel Level, CssPlace Place)
{
    /// <summary>Gets how many declarations it has.</summary>
    internal int Weight { get; } = WeightOf(Context) + Boxes.Sum(rule => WeightOf(rule.Block));

    /// <summary>Gets whether it says, without importance, something of the size of the sheet or of what is around the content.</summary>
    internal bool IsOfSheet { get; } = AreOfSheet(Context.Normal);

    /// <summary>Gets whether it says so with importance.</summary>
    internal bool IsImportantOfSheet { get; } = AreOfSheet(Context.Important);

    private static bool AreOfSheet(StyleDeclaration[] declarations) => declarations.Any(declaration => declaration switch
    {
        PropertyDeclaration(var property, _, _) => PropertyTable.GrammarOf(property).Group is StyleGroupId.Sheet or StyleGroupId.Box or StyleGroupId.Border,
        AllDeclaration => true,
        CustomDeclaration => false,
    });

    private static int WeightOf(DeclarationBlock block) => block.Normal.Length + block.Important.Length;
}

/// <summary>What a <c>@page</c> rule declares of a box of the margins.</summary>
/// <param name="Box">The box.</param>
/// <param name="Block">The declarations.</param>
internal readonly record struct PageMarginRule(PageMarginBox Box, DeclarationBlock Block);
