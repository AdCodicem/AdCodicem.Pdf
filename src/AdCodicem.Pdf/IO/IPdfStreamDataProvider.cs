using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Produces the data object for a stream found at a given place in a file.
/// </summary>
/// <remarks>
/// This is what keeps stream contents out of memory: the parser records where the bytes are and hands the
/// range to the provider, which returns something that will read them if, and only if, they are needed. The
/// provider is also the parser's way to the rest of the file, for what its buffer does not hold: the bytes
/// after a stream's data, and the objects a stream's <c>/Length</c> names.
/// </remarks>
internal interface IPdfStreamDataProvider : IPdfFileEdge
{
    /// <summary>Gets the length of the file the stream data is read from.</summary>
    long SourceLength { get; }

    /// <summary>
    /// Creates stream data for <paramref name="length"/> bytes at <paramref name="absoluteOffset"/>, marked cut by a guard
    /// when <paramref name="cutByGuard"/>: a guard hid what would have said where the data ends (#224); or, with
    /// <paramref name="endHidden"/>, the data's, its end only the guard's to hide; marked as starting past white space after
    /// the <c>stream</c> keyword when <paramref name="afterKeywordWhiteSpace"/> (#517).
    /// </summary>
    PdfStreamData Create(long absoluteOffset, int length, bool cutByGuard = false, bool endHidden = false, bool afterKeywordWhiteSpace = false);

    /// <summary>
    /// Gives where the data of a stream starts in the file: past the end-of-line after its <c>stream</c> keyword, which ends
    /// at <paramref name="absoluteKeywordEnd"/>. The parser asks when its buffer ends on the keyword, or on the carriage
    /// return after it, and so cannot say: a window a guard ended there is not grown for it, since stream data counts
    /// toward no window (#174).
    /// </summary>
    /// <returns>
    /// Where the data starts, or -1 when a regular character follows the keyword, which makes it a longer one, as a larger
    /// window says: the parser asks for one.
    /// </returns>
    long DataStart(long absoluteKeywordEnd);

    /// <summary>
    /// Determines whether an <c>endstream</c> keyword follows <paramref name="absoluteOffset"/>, after white space and
    /// comments, however many (#174), and what follows it. The parser asks at the end of a stream's declared length when its
    /// buffer cannot say: the data runs past it, or the white space after it does.
    /// </summary>
    /// <remarks>
    /// The file is read on as far as the white space and comments run, the reads past the first counted with the searches
    /// for <c>endstream</c> (<see cref="PdfFileReader.EndStreamSearchPasses"/>); once those have read as much as they may, the
    /// first read alone decides.
    /// </remarks>
    /// <returns>Null when no <c>endstream</c> follows; what follows it otherwise.</returns>
    EndObjState? CheckEndStream(long absoluteOffset);

    /// <summary>
    /// Looks for where the data of a stream ends when no <c>endstream</c> follows its declared length, or it has none: the
    /// first <c>endstream</c> after the start of the data, in the bytes the parser holds and then in the file, before the
    /// next object the file's index places — as the file wrote it, or as the reader rebuilt it as the document opened when
    /// the file wrote none —, before the first object header the file's bytes hold, and before the end of the file.
    /// </summary>
    /// <remarks>
    /// The file is searched once for each stream: asked again for the data at the same place — the stream parsed
    /// again, after the cache let it go or the index was rebuilt, or another object whose data starts there —, the provider
    /// answers what it found the first time. When it finds no <c>endstream</c>, it says what the object's <c>endobj</c> does
    /// instead (#174): whether one follows the declared length, where the one that ends the object before the stop lies, and
    /// whether the stretch holds one.
    /// </remarks>
    /// <param name="number">
    /// The number of the object the stream is the value of, whose own entry in the index is no next object; 0 for a
    /// stream read alone.
    /// </param>
    /// <param name="absoluteDataStart">Where the data starts in the file.</param>
    /// <param name="declaredEnd">Where the declared length ends in the file, or -1 when the stream has none it can take.</param>
    /// <param name="buffered">The bytes of the data the parser holds, from its start, which are searched first.</param>
    /// <param name="deferred">
    /// Whether the stream is a cross-reference stream whose <c>/Length</c> the chain could not read (#182): its rows may
    /// spell an object header and end in a carriage return, so neither stops nor trims the search (#220).
    /// </param>
    /// <param name="reused">
    /// Whether the answer is that of a search made for another object number: where the data ends was read for that object,
    /// not for this one, and the length the answer gives is one taken without reading it (<see cref="TakeUnread"/>).
    /// </param>
    StreamEndSearch FindEndStream(int number, long absoluteDataStart, long declaredEnd, ReadOnlySpan<byte> buffered, bool deferred, out bool reused);

    /// <summary>
    /// Gives how many bytes of its data a stream keeps whose length, <paramref name="length"/> bytes from
    /// <paramref name="absoluteDataStart"/>, the reader takes without having read where the data ends — one an
    /// <c>endstream</c> confirms, one taken without a search once the document's searches for <c>endstream</c> read as
    /// much of the file as they may, or one a search made for another object found (<see cref="FindEndStream"/>) —: all of
    /// them, unless the lengths so taken have kept as much of the file as they may, the data then ending at a place an index
    /// gives inside it, which <paramref name="placed"/> gives, or reading empty.
    /// </summary>
    /// <param name="number">
    /// The number of the object the stream is the value of, counted with the place its data starts at, whose own entry in
    /// either index is no place inside its data; 0 for a stream read alone.
    /// </param>
    /// <param name="absoluteDataStart">Where the data starts in the file.</param>
    /// <param name="length">
    /// The length taken: the declared one, or the integer an object a guard cut held before the cut, which an
    /// <c>endstream</c> confirms; without a search, the declared one, or the data up to the next object or the end of the
    /// file; or what a search made for another object would keep of the data, whatever ends it.
    /// </param>
    /// <param name="placed">
    /// Where the data ends in the file, at a place an index gives an object at, when it ends there short of its length; -1
    /// otherwise, the data read whole or empty.
    /// </param>
    int TakeUnread(int number, long absoluteDataStart, int length, out long placed);

    /// <summary>
    /// Determines whether the <c>endstream</c> that ends data at <paramref name="absoluteDataEnd"/>, which a search found,
    /// is the stream's own beyond what its length could say: what follows its object's end — its <c>endobj</c>, where
    /// <paramref name="endObj"/> says one follows it, or the <c>endstream</c> itself otherwise —, white space and comments
    /// between, is the next object the index places, <paramref name="nextObject"/> — there, or past the white space and
    /// comments a row names before its header —, an object a row the chain read and did not take places, a header starting
    /// there (#287), a cross-reference stream the chain read, the end of the file, or the <c>xref</c> or <c>startxref</c>
    /// keyword.
    /// Anything else may follow an <c>endstream</c> the data spells, which only the length tells from the stream's own
    /// (#224).
    /// </summary>
    /// <remarks>
    /// Read once for each place, as far as the searches for <c>endstream</c> may read; past that, nothing is proven.
    /// </remarks>
    bool IsOwnEndStream(long absoluteDataEnd, EndObjState endObj, long? nextObject);

    /// <summary>
    /// Determines whether data a search ended at <paramref name="absoluteDataEnd"/>, at an <c>endstream</c>, may end
    /// elsewhere among the white space before the keyword: white space lies between them, which the search left out, or the
    /// data's last byte is white space. Only a length says which (#224).
    /// </summary>
    bool EndsBesideWhiteSpace(long absoluteDataEnd);

    /// <summary>
    /// Resolves the object a stream's <c>/Length</c> names, and says whether the file holds it and whether it could be
    /// read — a reference to the stream itself, or to an object inside an object stream being decoded, cannot be —, or
    /// whether a guard cut it, or the object a chain of references from it leads to (#224).
    /// </summary>
    PdfObject ResolveLength(PdfReference reference, out ObjectPresence presence);

    /// <summary>
    /// Determines whether what is wrong with the length of the stream whose data starts at
    /// <paramref name="absoluteDataStart"/> was reported already, by a reading of the stream that was kept: a stream
    /// parsed again is not reported again. Data <paramref name="keptShort"/> of a length taken unread
    /// (<see cref="StreamLengthFault.KeptShort"/>) is weighed against the reports of such data alone: the first reading
    /// that keeps it short says so, whatever was said of the stream before.
    /// </summary>
    bool IsLengthFaultReported(long absoluteDataStart, bool keptShort);
}
