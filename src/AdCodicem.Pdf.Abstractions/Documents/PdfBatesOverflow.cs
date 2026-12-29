namespace AdCodicem.Pdf.Documents;

/// <summary>What <see cref="IPdfStamper.Number"/> does with a number that needs more digits than <see cref="PdfBatesNumbering.Digits"/>.</summary>
public enum PdfBatesOverflow
{
    /// <summary>
    /// The number is written with the digits it needs, 1000000 after 999999, and the save's report says so
    /// (<see cref="PdfOperationCode.BatesWidened"/>). The default.
    /// </summary>
    Widen,

    /// <summary>The document is not numbered: <see cref="OverflowException"/> is thrown before anything of it is changed.</summary>
    Refuse,
}
