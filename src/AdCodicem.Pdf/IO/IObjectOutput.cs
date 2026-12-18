using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Where a copy of pages and the merges of a catalog write the objects they make (M06): a file being written
/// (<see cref="PdfWriter"/>), or the change set of the document the pages are inserted into
/// (<see cref="Documents.ChangeSetOutput"/>).
/// </summary>
/// <remarks>
/// Each member is the writer's own, as <see cref="PdfWriter"/> documents it: a number reserved, then written once.
/// </remarks>
internal interface IObjectOutput
{
    /// <summary>Gets how many bytes the output takes before it must be given to its stream: what a deferred write paces itself by.</summary>
    int Room { get; }

    /// <summary>Reserves the number of an object written later.</summary>
    PdfObjectId Reserve();

    /// <summary>Writes object <paramref name="id"/>, reserved, its references given their numbers by <paramref name="map"/>.</summary>
    /// <param name="id">The object's number, reserved.</param>
    /// <param name="value">The object's value: no stream.</param>
    /// <param name="map">What gives each reference the value holds its number in the output; null to take them as they are.</param>
    /// <param name="compressed">Whether the object goes into an object stream, where the output writes some.</param>
    void WriteObject(PdfObjectId id, PdfObject value, IPdfReferenceMap? map = null, bool compressed = false);

    /// <summary>
    /// Writes object <paramref name="id"/>, a dictionary whose entries <paramref name="replaced"/> names are written as it gives
    /// them, as <see cref="PdfObjectSerializer.WriteDictionary"/> says.
    /// </summary>
    /// <param name="id">The object's number, reserved.</param>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="replaced">The entries written in place of the dictionary's own: left out where the value is null.</param>
    /// <param name="map">What gives each reference the dictionary holds its number in the output; null to take them as they are.</param>
    /// <param name="compressed">Whether the object goes into an object stream, where the output writes some.</param>
    void WriteDictionary(PdfObjectId id, PdfDictionary dictionary, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced, IPdfReferenceMap? map, bool compressed = false);

    /// <summary>Writes stream <paramref name="id"/>, whose encoded data is <paramref name="data"/>, its references taken as they are.</summary>
    void WriteStream(PdfObjectId id, PdfDictionary dictionary, ReadOnlySpan<byte> data);

    /// <summary>
    /// Writes stream <paramref name="id"/>, a stream of the document the copy reads, its data as it is encoded and its
    /// dictionary's references given their numbers by <paramref name="map"/>.
    /// </summary>
    /// <param name="id">The stream's number, reserved.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="monitor">The reader whose operation the copy is: its monitor checks and reports.</param>
    /// <param name="buffer">The copy buffer.</param>
    /// <param name="map">What gives each reference the dictionary holds its number in the output.</param>
    /// <param name="flush">Whether the output is deferred, and given to its stream through its asynchronous writes as the data goes.</param>
    /// <param name="cancellationToken">Given to the stream's asynchronous writes.</param>
    ValueTask WriteStream(PdfObjectId id, PdfStream stream, PdfFileReader monitor, byte[] buffer, IPdfReferenceMap map, bool flush, CancellationToken cancellationToken);

    /// <summary>Gives the output's stream what the output holds, where it is deferred; nothing otherwise.</summary>
    ValueTask FlushAsync(CancellationToken cancellationToken);
}
