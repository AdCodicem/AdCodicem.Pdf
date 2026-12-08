namespace AdCodicem.Pdf.Documents;

/// <summary>Which fields a field lock locks (<see cref="PdfFieldLock.Action"/>; ISO 32000-2, 12.7.5.5, Table 236).</summary>
public enum PdfFieldLockAction
{
    /// <summary>Every field of the document.</summary>
    All,

    /// <summary>The fields <see cref="PdfFieldLock.Fields"/> names, and only those.</summary>
    Include,

    /// <summary>Every field but those <see cref="PdfFieldLock.Fields"/> names.</summary>
    Exclude,
}
