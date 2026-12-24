using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.IO;

/// <summary>What a search of the file for a stream's <c>endstream</c> found.</summary>
/// <param name="EndObj">
/// What follows the <c>endstream</c> found; <see cref="EndObjState.Unknown"/> when none was, and where the object ends
/// is unknown.
/// </param>
/// <param name="Length">
/// The length of the data up to the first <c>endstream</c> after its start, the end-of-line before the keyword left
/// out; null when none lies before where the search stopped.
/// </param>
/// <param name="NextObject">
/// Where the search stopped short of the end of the file: the first object header the file's bytes hold after the start
/// of the data, when one comes before any <c>endstream</c> and before the next object an index places, and that object
/// otherwise — where the index places it, or past the white space and comments at its row, where a load reads it —; null
/// when neither does, and the search ran to the end of the file.
/// </param>
/// <param name="Searched">
/// Whether the file was searched as far as the search stops: past the bytes the parser holds, it is not once the
/// document's searches have read as much of it as they may, and then nothing past them was found.
/// </param>
/// <remarks>
/// Laid out as the runtime sees fit: one is kept for each stream whose length is not confirmed, and the fields in their
/// declared order would pad it to 64 bytes rather than 56.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct StreamEndSearch(EndObjState EndObj, int? Length = null, long? NextObject = null, bool Searched = true)
{
    /// <summary>
    /// Gets where the data ends, in the file, when no <c>endstream</c> was found and the object's own <c>endobj</c>, which
    /// only white space separates from where the search stopped, ends it, the end-of-line before it left out; -1 when none
    /// does.
    /// </summary>
    public long ObjectEnd { get; init; } = -1;

    /// <summary>
    /// Gets a value indicating whether, no <c>endstream</c> found, an <c>endobj</c> follows the declared length, white
    /// space and comments between, before where the search stopped.
    /// </summary>
    public bool EndObjAfterDeclared { get; init; }

    /// <summary>
    /// Gets a value indicating whether, no <c>endstream</c> found, what lies between the declared length, which ends before
    /// where the search stopped, and where the object's <c>endobj</c> ends the data (<see cref="ObjectEnd"/>) is what is
    /// left of a damaged <c>endstream</c> keyword (<see cref="StreamEnds.IsDamagedEndStream"/>).
    /// </summary>
    public bool DamagedEndStreamAfterDeclared { get; init; }

    /// <summary>
    /// Gets a value indicating whether, no <c>endstream</c> found, the bytes searched hold an <c>endobj</c> keyword
    /// anywhere: the object may then end inside what is taken as its data, and whether it ends with <c>endobj</c> is
    /// unknown.
    /// </summary>
    public bool EndObjSeen { get; init; }

    /// <summary>
    /// Gets a value indicating whether, no <c>endstream</c> found, an object header the bytes hold stopped the search, which
    /// <see cref="NextObject"/> then gives, rather than the next object the index places or the end of the file.
    /// </summary>
    public bool HeaderStopped { get; init; }

    /// <summary>
    /// Gets where the data ends, no <c>endstream</c> found, that no declared length ending at <see cref="NextObject"/> or
    /// before it ends: there, but where the search stopped past white space and comments at the row that places the next
    /// object — where a block of zeros that erased its header ends, or at its header past those before it —, at that row, as
    /// where none lay (#368); null where neither does, and the data runs to the end of the file. It is the next object that
    /// a load names and records for the stream (<see cref="StreamLengthFault.NextObject"/>), whatever ends its data.
    /// </summary>
    public long? DataStop { get; init; } = NextObject;
}
