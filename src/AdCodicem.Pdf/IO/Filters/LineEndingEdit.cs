namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// One edit of a Flate stream's encoded data that undoes what a tool converting line endings did to one of its bytes:
/// the edits the corpus shows (#142), each named by what it does to the data as the file holds it.
/// </summary>
internal enum LineEndingEdit
{
    /// <summary>No edit.</summary>
    None,

    /// <summary>A carriage return inserted before a line feed: undoes CR LF turned into LF.</summary>
    CarriageReturnInserted,

    /// <summary>A line feed read as a carriage return: undoes CR turned into LF.</summary>
    LineFeedReplaced,

    /// <summary>The carriage return of a CR LF dropped: undoes LF turned into CR LF.</summary>
    CarriageReturnDropped,

    /// <summary>A line feed inserted after a carriage return: undoes CR LF turned into CR.</summary>
    LineFeedInserted,
}
