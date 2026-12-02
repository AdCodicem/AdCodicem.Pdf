using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// What the reader found of a stream whose length the file did not confirm: how its <c>/Length</c> was written, where
/// its <c>endstream</c> was, and the length it took.
/// </summary>
/// <remarks>
/// A stream whose length an <c>endstream</c> confirms — the declared one, or the integer an object a guard cut held before
/// the cut — has none, unless the lengths taken without reading where the data ends had kept as much of the file as they
/// may, its data then ending at a place an index gives inside it (<see cref="EndStreamState.PastPlacedObject"/>) or reading
/// empty (<see cref="EndStreamState.ReadEmpty"/>), as one taken without a search, or from a search made for another object,
/// may: the reader records one only for the streams it reported, as
/// <see cref="Diagnostics.PdfDiagnosticCodes.StreamLengthInvalid"/> or <see cref="Diagnostics.PdfDiagnosticCodes.StreamTruncated"/>.
/// </remarks>
internal readonly record struct StreamLengthFault
{
    /// <summary>Gets how the <c>/Length</c> was written, or what the object it names holds.</summary>
    public required StreamLengthForm Form { get; init; }

    /// <summary>
    /// Gets the object the <c>/Length</c> names — for a length a guard cut or left out of the index, the one a chain of
    /// references from it leads to, which the guard cut or left out —, or null when it is written in the stream's dictionary.
    /// </summary>
    public PdfObjectId? Reference { get; init; }

    /// <summary>
    /// Gets the integer the <c>/Length</c> gives, in the dictionary or through <see cref="Reference"/>, in range or
    /// not; null when it gives none.
    /// </summary>
    public long? Declared { get; init; }

    /// <summary>
    /// Gets what kind of value the <c>/Length</c>, or the object it names, holds when that is not an integer:
    /// <c>a real number</c>, <c>a name</c>, <c>a dictionary</c>.
    /// </summary>
    public string? Kind { get; init; }

    /// <summary>
    /// Gets the value the <c>/Length</c>, or the object it names, holds when it is a real number, a name or a boolean,
    /// as the file wrote it; null for any other. The value is kept, not copied into words: a name of millions of
    /// characters that many streams take for their length costs each of them a reference, which a message quotes
    /// only when it is written.
    /// </summary>
    public PdfObject? Value { get; init; }

    /// <summary>Gets the length the reader took for the data.</summary>
    public required int Taken { get; init; }

    /// <summary>Gets the length of the data up to the <c>endstream</c> the reader found, or null when it found none.</summary>
    public int? Found { get; init; }

    /// <summary>Gets where the <c>endstream</c> was found, or where it was looked for and was not.</summary>
    public required EndStreamState EndStream { get; init; }

    /// <summary>
    /// Gets the offset of the object the search for the <c>endstream</c> stopped at — where the row of an index that bounds
    /// it places it, white space and comments or a block of zeros there though a load read the object past them, or where its
    /// header starts in the file's bytes (<see cref="StreamEndSearch.DataStop"/>) —, when it stopped at one:
    /// <see cref="EndStream"/> is then <see cref="EndStreamState.MissingBeforeNextObject"/>, or
    /// <see cref="EndStreamState.MissingBeforeEndObj"/> when the object's own <c>endobj</c> ended the data before it; the
    /// place an index gives an object at, inside the data, where the data ended, where <see cref="EndStream"/> is
    /// <see cref="EndStreamState.PastPlacedObject"/>; null otherwise.
    /// </summary>
    public long? NextObject { get; init; }

    /// <summary>Gets the offset in the file where the stream's data starts, which the diagnostic gives as its position.</summary>
    public required long DataStart { get; init; }

    /// <summary>
    /// Gets a value indicating whether the data was kept short of a length taken without reading where it ends, the lengths
    /// so taken having kept as much of the file as they may: <see cref="EndStream"/> is
    /// <see cref="EndStreamState.PastPlacedObject"/> or <see cref="EndStreamState.ReadEmpty"/>.
    /// </summary>
    public bool KeptShort => EndStream is EndStreamState.PastPlacedObject or EndStreamState.ReadEmpty;
}
