namespace AdCodicem.Pdf.IO;

/// <summary>
/// What ends the data of a stream whose search for <c>endstream</c> found none before it stopped
/// (<see cref="StreamEnds.EndWithoutEndStream"/>).
/// </summary>
internal enum LostEndStreamEnd : byte
{
    /// <summary>The declared length, which ends where the search stopped or before, and which the object's <c>endobj</c> follows.</summary>
    DeclaredBeforeEndObj,

    /// <summary>The object's <c>endobj</c>, which only white space and comments part from where the search stopped.</summary>
    EndObj,

    /// <summary>
    /// The declared length, which ends where the search stopped or before, and which nothing else confirms but, where one
    /// follows it, what is left of a damaged <c>endstream</c> keyword.
    /// </summary>
    Declared,

    /// <summary>
    /// Where the search stopped, or the row before it that places the next object (<see cref="StreamEndSearch.DataStop"/>):
    /// the declared length runs past the stop, or there is none.
    /// </summary>
    Stop,
}
