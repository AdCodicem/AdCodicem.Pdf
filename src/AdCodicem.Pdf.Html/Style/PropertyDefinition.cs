namespace AdCodicem.Pdf.Html.Style;

/// <summary>A property of CSS the engine knows, as <c>properties.json</c> describes it.</summary>
/// <param name="Name">Its name.</param>
internal closed record PropertyDefinition(string Name);

/// <summary>A property that an element has a computed value of.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Id">Which it is.</param>
/// <param name="GrammarText">What it takes.</param>
/// <param name="InitialText">Its initial value.</param>
/// <param name="IsInherited">Whether an element takes its parent's value where nothing says otherwise.</param>
/// <param name="Group">The group of the computed style it is in.</param>
/// <param name="Slot">Its place in the group.</param>
/// <param name="Status">How much of it the declared level has.</param>
/// <param name="Milestone">The part of M12 that brings its effect.</param>
internal sealed record LonghandProperty(
    string Name, PropertyId Id, string GrammarText, string InitialText, bool IsInherited, StyleGroupId Group, int Slot, PropertyStatus Status, string Milestone)
    : PropertyDefinition(Name)
{
    private GrammarNode? _grammar;

    /// <summary>Gets what it takes. Made when it is first asked for, a document using a few dozen properties of the table.</summary>
    internal GrammarNode Grammar => _grammar ??= GrammarCompiler.Compile(GrammarText);
}

/// <summary>A property that stands for a longhand by the direction of the text, which is the element's own.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Id">Which it is.</param>
/// <param name="LeftToRight">The longhand where the text goes from left to right.</param>
/// <param name="RightToLeft">The longhand where the text goes from right to left.</param>
internal sealed record LogicalProperty(string Name, PropertyId Id, PropertyId LeftToRight, PropertyId RightToLeft) : PropertyDefinition(Name);

/// <summary>A property that sets several.</summary>
/// <param name="Name">Its name.</param>
/// <param name="GrammarText">What it takes.</param>
/// <param name="Expansion">How its value is shared out.</param>
/// <param name="Longhands">What it sets, in the order its value names them.</param>
/// <param name="Resets">What it sets to the initial value besides.</param>
internal sealed record ShorthandProperty(string Name, string GrammarText, ShorthandExpansion Expansion, PropertyId[] Longhands, PropertyId[] Resets) : PropertyDefinition(Name)
{
    private GrammarNode? _grammar;

    /// <summary>Gets what it takes.</summary>
    internal GrammarNode Grammar => _grammar ??= GrammarCompiler.Compile(GrammarText);
}

/// <summary>A property that is accepted and does nothing in print.</summary>
/// <param name="Name">Its name.</param>
/// <param name="GrammarText">What it takes.</param>
internal sealed record ParsedProperty(string Name, string GrammarText) : PropertyDefinition(Name)
{
    private GrammarNode? _grammar;

    /// <summary>Gets what it takes.</summary>
    internal GrammarNode Grammar => _grammar ??= GrammarCompiler.Compile(GrammarText);
}
