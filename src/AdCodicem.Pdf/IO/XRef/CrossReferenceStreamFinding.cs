namespace AdCodicem.Pdf.IO.XRef;

/// <summary>
/// What the chain's reading of a cross-reference stream found that the stream rules judge: a length the file did not confirm,
/// or data past white space after the <c>stream</c> keyword (#516). Kept with the section only where there is one, so that a
/// section costs a reference more, not the record.
/// </summary>
/// <param name="Generation">The generation the stream's header gives.</param>
/// <param name="DataStart">Where the stream's data starts in the file.</param>
/// <param name="LengthFault">What the reading found of a length the file did not confirm, or null.</param>
/// <param name="AfterKeywordWhiteSpace">Whether the data starts past white space after the <c>stream</c> keyword.</param>
internal sealed record CrossReferenceStreamFinding(int Generation, long DataStart, StreamLengthFault? LengthFault, bool AfterKeywordWhiteSpace);
