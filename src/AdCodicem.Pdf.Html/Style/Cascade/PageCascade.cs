namespace AdCodicem.Pdf.Html.Style;

/// <summary>Puts the declarations of the rules of a page in the order of the cascade (CSS Cascade 5, section 6).</summary>
internal static class PageCascade
{
    /// <summary>Gives the declarations that apply, from the weakest to the strongest.</summary>
    /// <param name="byDefault">What the engine, or the options, say before any stylesheet.</param>
    /// <param name="blocks">What the rules declare, from the weakest to the strongest of normal declarations.</param>
    /// <param name="declarations">Receives them.</param>
    internal static void Gather(DeclarationBlock byDefault, List<(DeclarationBlock Block, CascadeLevel Level)> blocks, List<CascadedDeclaration> declarations)
    {
        declarations.Clear();
        Add(byDefault.Normal, CascadeLevels.UserAgent);

        foreach (var (block, level) in blocks)
        {
            Add(block.Normal, level);
        }

        // Importance turns the order of the layers round, and not that of the rules in one.
        for (var end = blocks.Count; end > 0;)
        {
            var start = end - 1;

            while (start > 0 && blocks[start - 1].Level == blocks[end - 1].Level)
            {
                start--;
            }

            for (var index = start; index < end; index++)
            {
                Add(blocks[index].Block.Important, blocks[index].Level);
            }

            end = start;
        }

        void Add(StyleDeclaration[] added, CascadeLevel level)
        {
            foreach (var declaration in added)
            {
                declarations.Add(new CascadedDeclaration(declaration, level));
            }
        }
    }
}
