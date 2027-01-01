namespace AdCodicem.Pdf.Documents;

/// <summary>What a long operation is doing when it reports its progress (<see cref="PdfProgress"/>).</summary>
/// <remarks>
/// Later milestones add stages for what they bring: a caller that switches on the stage keeps a default arm.
/// </remarks>
public enum PdfProgressStage
{
    /// <summary>
    /// Reading the file's cross-reference sections as the document opens, one unit a section, their number unknown until
    /// the last is read.
    /// </summary>
    Indexing,

    /// <summary>
    /// Rebuilding the cross-reference index by scanning the file, one unit a byte scanned, out of the file's length.
    /// </summary>
    Rebuilding,

    /// <summary>Validating a document, one unit a rule, out of the rules the profile runs.</summary>
    Validating,

    /// <summary>Writing a document's objects as it is saved.</summary>
    Writing,

    /// <summary>Copying the bytes of a document, or of its streams, as it is saved.</summary>
    Copying,

    /// <summary>
    /// Enumerating what a document holds of its history — its revisions, one unit a cross-reference section, or its
    /// signatures, one unit a field walked —, their number unknown until the last.
    /// </summary>
    Enumerating,

    /// <summary>
    /// Comparing two revisions of a document, one unit an object number whose entry differs between them, out of those; a
    /// classification of the changes after a signature then reports the stage again from zero, one unit a change.
    /// </summary>
    Comparing,

    /// <summary>
    /// Preparing the remedies of a repair plan before its save writes them, one unit a remedy, out of the plan's
    /// (<see cref="Repair.IPdfRepairer"/>).
    /// </summary>
    Repairing,

    /// <summary>
    /// Analyzing the parts of an assembly before a byte is written (<see cref="IPdfAssembler.Analyze"/>), one unit a
    /// page, their number unknown until the last part is read.
    /// </summary>
    Analyzing,

    /// <summary>Laying out an HTML document (<see cref="Html.IPdfRenderer"/>), one unit a page, their number unknown until the last.</summary>
    LayingOut,
}
