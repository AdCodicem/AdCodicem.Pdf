namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An outline item that groups the outlines of parts, at the first page of the first of them: a folder of a portfolio, or a
/// portfolio nested in it. Two parts are grouped together by the same instance.
/// </summary>
/// <param name="title">The item's title.</param>
/// <param name="parent">The group it is in; null at the top level.</param>
internal sealed class OutlineGroup(string title, OutlineGroup? parent)
{
    /// <summary>Gets the item's title.</summary>
    public string Title { get; } = title;

    /// <summary>Gets the group it is in; null at the top level.</summary>
    public OutlineGroup? Parent { get; } = parent;
}
