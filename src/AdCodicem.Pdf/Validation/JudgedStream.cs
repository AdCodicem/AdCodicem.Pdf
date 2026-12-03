using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// A stream the stream rules that read no data judge, and what the reader found of it: what it found of a length the file
/// did not confirm, and whether the data starts past white space after the <c>stream</c> keyword.
/// </summary>
/// <param name="Id">The stream's object, under the generation it carries.</param>
/// <param name="DataStart">Where the stream's data starts in the file.</param>
/// <param name="LengthFault">What the reader found of a length the file did not confirm, or null.</param>
/// <param name="AfterKeywordWhiteSpace">Whether the data starts past white space after the <c>stream</c> keyword.</param>
internal readonly record struct JudgedStream(PdfObjectId Id, long DataStart, StreamLengthFault? LengthFault, bool AfterKeywordWhiteSpace);
