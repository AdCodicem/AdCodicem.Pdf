namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// One rule or declaration of a <see cref="CssSyntaxTree"/>: which of its tokens are its name, its prelude or value, and its block, and
/// where the items its block has end.
/// </summary>
/// <remarks>
/// One structure for the three kinds rather than a union, which would box each: a tree keeps one for every rule and declaration, in one
/// array (ADR 70, hot paths). Each kind is made by its own method, with what it has.
/// </remarks>
internal readonly struct CssNode
{
    private CssNode(CssNodeKind kind, int start, int valueStart, int valueEnd, int end, bool hasBlock = false, bool isImportant = false)
    {
        Kind = kind;
        Start = start;
        ValueStart = valueStart;
        ValueEnd = valueEnd;
        End = end;
        HasBlock = hasBlock;
        IsImportant = isImportant;
    }

    /// <summary>Gets its kind.</summary>
    internal CssNodeKind Kind { get; }

    /// <summary>Gets the index of its first token: an at-rule's and a declaration's name.</summary>
    internal int Start { get; }

    /// <summary>Gets the index of the first token of its prelude, or of a declaration's value.</summary>
    internal int ValueStart { get; }

    /// <summary>Gets the index past the last token of its prelude or value: where it has a block, that of the brace that opens it.</summary>
    internal int ValueEnd { get; }

    /// <summary>
    /// Gets the index past the last of the items its block has, blocks within blocks included: the next item beside it. While its block
    /// is read, the index of the rule around it, or -1 (<see cref="CssParser"/>).
    /// </summary>
    internal int End { get; }

    /// <summary>Gets whether it is a rule that has a block: a qualified rule has one, and an at-rule may end with a semicolon.</summary>
    internal bool HasBlock { get; }

    /// <summary>Gets whether it is a declaration that ends with <c>!important</c>, which its value does not have.</summary>
    internal bool IsImportant { get; }

    /// <summary>Makes an at-rule without a block.</summary>
    /// <param name="start">Its name.</param>
    /// <param name="valueEnd">Past its prelude.</param>
    /// <param name="end">The next item.</param>
    /// <returns>The item.</returns>
    internal static CssNode AtRule(int start, int valueEnd, int end) => new(CssNodeKind.AtRule, start, start + 1, valueEnd, end);

    /// <summary>Makes an at-rule whose block is to be read.</summary>
    /// <param name="start">Its name.</param>
    /// <param name="brace">The brace that opens its block.</param>
    /// <param name="parent">The rule around it, or -1.</param>
    /// <returns>The item.</returns>
    internal static CssNode AtRuleWithBlock(int start, int brace, int parent) => new(CssNodeKind.AtRule, start, start + 1, brace, parent, hasBlock: true);

    /// <summary>Makes a qualified rule, whose block is to be read.</summary>
    /// <param name="start">Its first token.</param>
    /// <param name="brace">The brace that opens its block.</param>
    /// <param name="parent">The rule around it, or -1.</param>
    /// <returns>The item.</returns>
    internal static CssNode QualifiedRule(int start, int brace, int parent) => new(CssNodeKind.QualifiedRule, start, start, brace, parent, hasBlock: true);

    /// <summary>Makes a declaration.</summary>
    /// <param name="start">Its name.</param>
    /// <param name="valueStart">Its value's first token.</param>
    /// <param name="valueEnd">Past its value's last token.</param>
    /// <param name="isImportant">Whether it ends with <c>!important</c>.</param>
    /// <param name="end">The next item.</param>
    /// <returns>The item.</returns>
    internal static CssNode Declaration(int start, int valueStart, int valueEnd, bool isImportant, int end) =>
        new(CssNodeKind.Declaration, start, valueStart, valueEnd, end, isImportant: isImportant);

    /// <summary>Gives the same item once its block was read.</summary>
    /// <param name="end">The next item.</param>
    /// <returns>The item.</returns>
    internal CssNode EndingAt(int end) => new(Kind, Start, ValueStart, ValueEnd, end, HasBlock, IsImportant);
}
