namespace AdCodicem.Pdf.Documents;

/// <summary>What a split by separator does with the separators themselves (<see cref="PdfSeparatorSplitStrategy"/>).</summary>
public enum PdfSplitSeparators
{
    /// <summary>They are in no part, which the plan's report says (<see cref="PdfOperationCode.SplitPagesLeftOut"/>). The default.</summary>
    Drop,

    /// <summary>Each opens the part that follows it; those at the end of the document end the last part.</summary>
    Keep,
}
