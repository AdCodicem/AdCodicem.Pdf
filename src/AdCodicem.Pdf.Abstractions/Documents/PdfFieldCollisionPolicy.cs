namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a merge does with form fields of two parts whose fully qualified names collide: equal, or one the other plus a
/// <c>.</c> and a tail (a terminal <c>a</c> in one part, <c>a.b</c> in another).
/// </summary>
/// <remarks>
/// The assembly takes it from <see cref="PdfAssemblyOptions.FieldCollisions"/>, an insertion of pages from
/// <see cref="PdfPageInsertOptions.FieldCollisions"/>, the document's own fields the earlier part.
/// </remarks>
public enum PdfFieldCollisionPolicy
{
    /// <summary>
    /// The default: the later part's colliding topmost named field takes the smallest suffix <c>_2</c>, <c>_3</c>… that
    /// collides with no name of any part, and each field keeps its own value. Every rename is reported
    /// (<see cref="PdfOperationCode.FieldRenamed"/>).
    /// </summary>
    Rename,

    /// <summary>
    /// Each part's fields go under a new non-terminal field named for the part, so that every name of part <i>k</i> starts
    /// with that name and a <c>.</c>: no name of one part can collide with another's.
    /// </summary>
    Nest,

    /// <summary>
    /// Fields of equal names share one value, the earlier part's: the legacy behavior of merging tools, only when asked. Two
    /// fields of different types, or a field and a group of fields, are refused; groups of equal names are joined kid by kid,
    /// and a kid put under an earlier part's group keeps what it inherited in its own part — type, flags, value, default
    /// value, maximum length, default appearance, alignment — where that group gives another. Each join is reported
    /// (<see cref="PdfOperationCode.FieldJoined"/>).
    /// </summary>
    Join,

    /// <summary>A collision stops the merge, with <see cref="InvalidOperationException"/>, before the catalog is written.</summary>
    Refuse,
}
