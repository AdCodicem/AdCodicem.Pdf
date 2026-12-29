namespace AdCodicem.Pdf.Documents;

/// <summary>How a page is scaled onto another size (<see cref="PdfPageFitOptions.Scale"/>). Its proportions are always kept.</summary>
public enum PdfPageFitScale
{
    /// <summary>As large as the size and its margins let the whole page be.</summary>
    ShrinkOrGrow,

    /// <summary>As <see cref="ShrinkOrGrow"/>, but never larger than it is.</summary>
    OnlyShrink,

    /// <summary>As small as covers the size within its margins: what goes past it on two sides is cropped.</summary>
    FillPage,
}
