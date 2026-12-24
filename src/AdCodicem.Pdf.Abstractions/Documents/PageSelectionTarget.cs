namespace AdCodicem.Pdf.Documents;

/// <summary>What a <see cref="PdfPageSelectionItem"/> names its pages by.</summary>
internal enum PageSelectionTarget
{
    /// <summary>Pages by number, the last one included; backward where it comes before the first.</summary>
    Pages = 0,

    /// <summary>A C# range: the end excluded, never backward.</summary>
    Range,

    /// <summary>A page label, or a run from one to another.</summary>
    Label,

    /// <summary>A bookmark, by the titles that lead to it.</summary>
    Outline,
}
