namespace AdCodicem.Pdf.Documents;

/// <summary>The kinds of edits a document's pages were given, whatever their number: those made, one a later edit undid included.</summary>
[Flags]
internal enum PageChanges
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Marks were put on some.</summary>
    Marks = 1,

    /// <summary>The boxes, the place or the scale of some changed.</summary>
    Geometry = 2,

    /// <summary>Some were moved, turned, added or removed.</summary>
    Pages = 4,

    /// <summary>Annotations were put on some.</summary>
    Annotations = 8,
}
