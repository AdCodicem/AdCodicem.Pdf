namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An outline item that groups the outlines of parts, at the first page of the first of them: a folder of a portfolio, or a
/// portfolio nested in it. Two parts are grouped together by the same instance.
/// </summary>
/// <param name="title">The item's title.</param>
/// <param name="parent">The group it is in; null at the top level.</param>
/// <param name="file">The name of the file it is, for a portfolio, whose title can be another; null for a folder.</param>
internal sealed class OutlineGroup(string title, OutlineGroup? parent, string? file = null)
{
    /// <summary>Gets the item's title.</summary>
    public string Title { get; } = title;

    /// <summary>
    /// Gets the name of the folder its files are in, one segment of a path whatever it holds, since a folder extracted has no
    /// separator in its name; null for one no system has a folder of.
    /// </summary>
    public string? Folder { get; } = (file ?? title) switch
    {
        { Length: > LinkedFile.MaxSegment } => null,
        "." or ".." => "_",
        var name => name.Replace('/', '_').Replace('\\', '_'),
    };

    /// <summary>Gets the group it is in; null at the top level.</summary>
    public OutlineGroup? Parent { get; } = parent;
}
