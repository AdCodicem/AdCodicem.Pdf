namespace AdCodicem.Pdf.Documents;

/// <summary>What a change of the pages' geometry does to the page an object lies on.</summary>
internal closed record PagePosition
{
    /// <summary>Gets the position of what lies on no page that moves, where which page it is matters to nothing.</summary>
    public static PagePosition Unmoved { get; } = new None();

    /// <summary>No page that moves: what lies there keeps its coordinates.</summary>
    internal sealed record None : PagePosition;

    /// <summary>A page that stays as it is.</summary>
    /// <param name="Index">The page's index.</param>
    internal sealed record Still(int Index) : PagePosition;
}
