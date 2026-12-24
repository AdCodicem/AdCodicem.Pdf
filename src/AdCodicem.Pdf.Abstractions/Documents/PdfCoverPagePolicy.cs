namespace AdCodicem.Pdf.Documents;

/// <summary>What an unpacking does with the portfolio's own pages, which a viewer that opens no portfolio shows in its place.</summary>
public enum PdfCoverPagePolicy
{
    /// <summary>The pages are left out, and reported; kept all the same where no member gives a page. The default.</summary>
    Drop,

    /// <summary>The pages come first in the volume, a nested portfolio's first under its bookmark.</summary>
    Keep,
}
