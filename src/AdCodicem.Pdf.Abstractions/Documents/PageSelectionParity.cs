namespace AdCodicem.Pdf.Documents;

/// <summary>Which of its pages a <see cref="PdfPageSelectionItem"/> keeps, by their numbers counted from 1.</summary>
internal enum PageSelectionParity
{
    /// <summary>Every page.</summary>
    All = 0,

    /// <summary>Pages 1, 3, 5…</summary>
    Odd,

    /// <summary>Pages 2, 4, 6…</summary>
    Even,
}
