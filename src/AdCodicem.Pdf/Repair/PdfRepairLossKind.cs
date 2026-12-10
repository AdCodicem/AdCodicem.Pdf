namespace AdCodicem.Pdf.Repair;

/// <summary>What a repair lost, or found already lost.</summary>
public enum PdfRepairLossKind
{
    /// <summary>A stream's data is gone in part: the file was cut, or its data could not be read to its end.</summary>
    StreamData,

    /// <summary>An object could not be read whole: the reader recovered what came before the damage, and the rest is gone.</summary>
    ObjectContent,

    /// <summary>References named an object the file lacks or could not read, and were written <c>null</c>.</summary>
    Reference,

    /// <summary>An object was defined twice: the definition the reader kept was written, the other dropped.</summary>
    Definition,

    /// <summary>Objects nothing written refers to were left out by a rebuild.</summary>
    UnreferencedObjects,

    /// <summary>Bytes before the file's header were dropped by a rebuild.</summary>
    LeadingBytes,
}
