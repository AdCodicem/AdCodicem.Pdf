namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a full rewrite writes to locate its objects (M03, *Cross-reference output*): a classic table or a cross-reference
/// stream, with object streams or without, decided before the header is written — the output version, which a stream raises
/// to 1.5 (ADR 40), reads it. How it is decided is the writer's, in <c>AdCodicem.Pdf</c> (<c>CrossReferencePlanning</c>).
/// </summary>
/// <param name="Stream">Whether the save writes a cross-reference stream rather than a classic table.</param>
/// <param name="ObjectStreams">Whether the save gathers objects into object streams, which only a stream can locate.</param>
internal readonly record struct CrossReferencePlan(bool Stream, bool ObjectStreams)
{
    /// <summary>Gets whether the save writes a cross-reference stream or an object stream, which PDF 1.5 brought (ISO 32000-1, 7.5.7 and 7.5.8).</summary>
    public bool NeedsPdf15 => Stream || ObjectStreams;
}
