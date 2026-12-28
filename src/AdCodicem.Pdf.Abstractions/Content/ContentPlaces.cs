namespace AdCodicem.Pdf.Content;

/// <summary>
/// Where a content stream stands among its graphics objects (ISO 32000-2, figure 9), which decides the operators it may take
/// next; as flags, the places an operator belongs in.
/// </summary>
[Flags]
internal enum ContentPlaces
{
    /// <summary>Nowhere: the content is finished, and takes no operator.</summary>
    Finished = 0,

    /// <summary>Between graphics objects.</summary>
    Page = 1,

    /// <summary>In a path begun and not painted.</summary>
    Path = 2,

    /// <summary>In a path made the clipping path's, which only a painting operator may follow.</summary>
    Clipping = 4,

    /// <summary>In a text object.</summary>
    Text = 8,
}
