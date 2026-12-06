namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What a signature's byte range covers, as pyHanko's <c>SignatureCoverageLevel</c> says.</summary>
public enum PyHankoCoverage
{
    /// <summary>Nothing pyHanko can vouch for.</summary>
    Unclear,

    /// <summary>A contiguous block from the start of the file, which is not a revision.</summary>
    ContiguousBlockFromStart,

    /// <summary>The whole revision the signature closes, with later revisions after it.</summary>
    EntireRevision,

    /// <summary>The whole file.</summary>
    EntireFile,
}
