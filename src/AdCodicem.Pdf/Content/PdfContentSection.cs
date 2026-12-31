namespace AdCodicem.Pdf.Content;

/// <summary>What becomes of a marked-content section an edit was asked about.</summary>
internal enum PdfContentSection
{
    /// <summary>It stays as it is.</summary>
    Kept,

    /// <summary>What it holds stays, and is a section no more.</summary>
    Unwrapped,

    /// <summary>What it holds is no longer painted.</summary>
    Removed,
}
