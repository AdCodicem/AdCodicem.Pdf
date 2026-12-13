namespace AdCodicem.Pdf.Repair;

/// <summary>How <see cref="IPdfRepairer"/> writes the repaired file.</summary>
public enum PdfRepairMode
{
    /// <summary>
    /// The default: the file's bytes copied unchanged, the remedies appended as one incremental update. What depends on
    /// the original bytes — a signature, an external byte-range reference — survives; a remedy that needs bytes to move is
    /// left alone, and the report says that <see cref="Rebuild"/> would apply it.
    /// </summary>
    Conservative,

    /// <summary>
    /// A full rewrite that normalizes the file: objects renumbered, duplicate definitions dropped, the index written
    /// afresh. The output is smaller and cleaner, but every byte offset changes, so a signed document is refused unless
    /// <see cref="PdfRepairOptions.AllowInvalidatingSignatures"/> is set.
    /// </summary>
    Rebuild,
}
