namespace AdCodicem.Pdf.Html.Style;

/// <summary>The declarations of a rule or of a <c>style</c> attribute that count, in the order they are written, those that are <c>!important</c> apart.</summary>
/// <remarks>
/// What a later declaration of the same block replaces is left out, so that a rule asks no more of each element it matches than there are properties, and
/// custom properties.
/// </remarks>
internal sealed class DeclarationBlock
{
    private DeclarationBlock(StyleDeclaration[] normal, StyleDeclaration[] important) => (Normal, Important) = (normal, important);

    /// <summary>Gets the block that says nothing.</summary>
    internal static DeclarationBlock Empty { get; } = new([], []);

    /// <summary>Gets the declarations that are not <c>!important</c>.</summary>
    internal StyleDeclaration[] Normal { get; }

    /// <summary>Gets those that are.</summary>
    internal StyleDeclaration[] Important { get; }

    /// <summary>Makes the block of some declarations.</summary>
    /// <param name="declarations">The declarations, as they are written.</param>
    /// <returns>The block.</returns>
    internal static DeclarationBlock Of(List<StyleDeclaration> declarations) =>
        declarations.Count == 0 ? Empty : new DeclarationBlock(Last(declarations, isImportant: false), Last(declarations, isImportant: true));

    /// <summary>Gives the last declaration of each property, in their order.</summary>
    private static StyleDeclaration[] Last(List<StyleDeclaration> declarations, bool isImportant)
    {
        var count = 0;

        foreach (var declaration in declarations)
        {
            count += declaration.IsImportant == isImportant ? 1 : 0;
        }

        if (count == 0)
        {
            return [];
        }

        // A stylesheet may have a million rules: each costs the array it keeps, and no more unless something is left out.
        var kept = new StyleDeclaration[count];
        var first = count;
        Span<bool> properties = stackalloc bool[PropertyTable.Count];
        properties.Clear();
        HashSet<CustomPropertyName>? names = null;
        var hasAll = false;

        for (var index = declarations.Count - 1; index >= 0; index--)
        {
            var declaration = declarations[index];

            if (declaration.IsImportant != isImportant)
            {
                continue;
            }

            var counts = count == 1 || declaration switch
            {
                PropertyDeclaration { Property: var property } => !(hasAll && PropertyTable.IsInAll(property)) && !properties[(int)property],
                AllDeclaration => !hasAll,
                CustomDeclaration { Name: var name } => (names ??= []).Add(name),
            };

            if (!counts)
            {
                continue;
            }

            kept[--first] = declaration;

            if (declaration is PropertyDeclaration { Property: var declared })
            {
                properties[(int)declared] = true;
            }

            hasAll |= declaration is AllDeclaration;
        }

        return first == 0 ? kept : kept[first..];
    }
}
