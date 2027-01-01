namespace AdCodicem.Pdf.Html.Css;

/// <summary>One simple selector, as numbers: what it asks, and the name, the place or the list it asks it with.</summary>
/// <remarks>
/// One structure for every kind rather than a union, which would box each: matching reads them in one array (ADR 70, hot paths). Each
/// method that makes one says which kinds it is for, and the parser alone calls them; what a kind has not is zero.
/// </remarks>
internal readonly struct CssSimpleSelector
{
    /// <summary>The <see cref="Namespace"/> of an attribute that may be in any.</summary>
    internal const int AnyNamespace = -1;

    private CssSimpleSelector(CssSimpleKind kind) => Kind = kind;

    /// <summary>Gets what it asks.</summary>
    internal CssSimpleKind Kind { get; }

    /// <summary>Gets what an attribute's value is to <see cref="Value"/>.</summary>
    internal CssAttributeOperator Operator { get; private init; }

    /// <summary>Gets how the case of an attribute's value counts.</summary>
    internal CssAttributeCase Case { get; private init; }

    /// <summary>Gets the state asked.</summary>
    internal CssElementState State { get; private init; }

    /// <summary>Gets the name of a type, an id, a class or an attribute, as it is written.</summary>
    internal int Name { get; private init; }

    /// <summary>Gets the name in lowercase, which an element of HTML is compared with, and an id or a class in quirks mode.</summary>
    internal int LowercaseName { get; private init; }

    /// <summary>Gets a namespace, or for an attribute <see cref="AnyNamespace"/>.</summary>
    internal int Namespace { get; private init; }

    /// <summary>Gets the first of its selectors, or of its languages: an index in the lists of its <see cref="CssSelectors"/>.</summary>
    internal int ListStart { get; private init; }

    /// <summary>Gets how many selectors or languages it has.</summary>
    internal int ListCount { get; private init; }

    /// <summary>Gets the index of an attribute's value in its <see cref="CssSelectors"/>, of the memory of a place among selected elements, or 1 for the direction from right to left.</summary>
    internal int Value { get; private init; }

    /// <summary>Gets the places asked.</summary>
    internal CssNth Nth { get; private init; }

    /// <summary>Gets whether matching it is matching other selectors, which costs more than reading the element.</summary>
    internal bool HasSelectors => Kind is CssSimpleKind.Is or CssSimpleKind.Not or CssSimpleKind.Has || (ListCount > 0 && Kind != CssSimpleKind.Language);

    /// <summary>
    /// Gets how few elements have the name it asks, from 4 for an id to 1 for an attribute, and 0 where it asks none that is the same on every element:
    /// what <see cref="CssRuleIndex"/> finds its selector by.
    /// </summary>
    internal int Rarity => Kind switch
    {
        CssSimpleKind.Id => 4,
        CssSimpleKind.Class => 3,
        CssSimpleKind.Type => 2,
        CssSimpleKind.Attribute when Namespace == CssNames.None && Name == LowercaseName => 1,
        _ => 0,
    };

    /// <summary>Makes one that matches nothing.</summary>
    internal static CssSimpleSelector Never => new(CssSimpleKind.Never);

    /// <summary>Makes one that asks nothing more than its kind says: <c>:root</c>, <c>:empty</c>.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector Of(CssSimpleKind kind) => new(kind);

    /// <summary>Makes one that asks a name: a type, an id, a class.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    /// <param name="lowercaseName">The name in lowercase.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector Named(CssSimpleKind kind, int name, int lowercaseName) => new(kind) { Name = name, LowercaseName = lowercaseName };

    /// <summary>Makes one that asks a namespace.</summary>
    /// <param name="number">The namespace.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector InNamespace(int number) => new(CssSimpleKind.Namespace) { Namespace = number };

    /// <summary>Makes one that asks an attribute.</summary>
    /// <param name="space">Its namespace, or <see cref="AnyNamespace"/>.</param>
    /// <param name="name">Its name.</param>
    /// <param name="lowercaseName">Its name in lowercase.</param>
    /// <param name="operation">What its value is to the one asked.</param>
    /// <param name="value">The index of the value asked.</param>
    /// <param name="letterCase">How case counts.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector Attribute(int space, int name, int lowercaseName, CssAttributeOperator operation, int value, CssAttributeCase letterCase) =>
        new(CssSimpleKind.Attribute) { Namespace = space, Name = name, LowercaseName = lowercaseName, Operator = operation, Value = value, Case = letterCase };

    /// <summary>Makes one that asks a place.</summary>
    /// <param name="kind">Among which elements, and from which end.</param>
    /// <param name="nth">The places.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector At(CssSimpleKind kind, CssNth nth) => new(kind) { Nth = nth };

    /// <summary>Makes one that asks a place among the elements selectors match.</summary>
    /// <param name="kind">From which end.</param>
    /// <param name="nth">The places.</param>
    /// <param name="list">The selectors.</param>
    /// <param name="memory">The index of the memory of the places.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector AtAmong(CssSimpleKind kind, CssNth nth, (int Start, int Count) list, int memory) =>
        new(kind) { Nth = nth, ListStart = list.Start, ListCount = list.Count, Value = memory };

    /// <summary>Makes one that asks a list: selectors, or languages.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="list">The list.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector With(CssSimpleKind kind, (int Start, int Count) list) => new(kind) { ListStart = list.Start, ListCount = list.Count };

    /// <summary>Makes one that asks a direction.</summary>
    /// <param name="isRightToLeft">Whether it is from right to left.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector Direction(bool isRightToLeft) => new(CssSimpleKind.Direction) { Value = isRightToLeft ? 1 : 0 };

    /// <summary>Makes one that asks a state.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The selector.</returns>
    internal static CssSimpleSelector InState(CssElementState state) => new(CssSimpleKind.State) { State = state };
}
