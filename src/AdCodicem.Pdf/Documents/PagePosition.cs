namespace AdCodicem.Pdf.Documents;

/// <summary>What a change of the pages' geometry does to the page an object lies on.</summary>
internal closed record PagePosition
{
    /// <summary>Gets the position of what lies on no page that moves.</summary>
    public static PagePosition Unmoved { get; } = new None();

    /// <summary>No page, or one that stays as it is: what lies there keeps its coordinates.</summary>
    internal sealed record None : PagePosition;
}
