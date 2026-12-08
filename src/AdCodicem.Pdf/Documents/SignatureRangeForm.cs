namespace AdCodicem.Pdf.Documents;

/// <summary>What a signature dictionary's <c>/ByteRange</c> is, before its values are weighed against the file.</summary>
internal enum SignatureRangeForm : byte
{
    /// <summary>No <c>/ByteRange</c> at all, or <c>null</c>.</summary>
    Absent,

    /// <summary>A direct array of direct integers, whatever their count and values.</summary>
    Integers,

    /// <summary>A direct array holding a name: the placeholder PDFKit writes before it signs.</summary>
    HoldsName,

    /// <summary>Anything else: no array, an indirect one, or one holding a real, a reference or any other object.</summary>
    Other,
}
