namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A document whose pages are held to the images approved for them, and what a reviewer looks at beside it.</summary>
/// <param name="Name">The directory of its references under <c>tests/visual</c>, in lowercase letters, digits and hyphens, and its section of <c>APPROVALS.md</c>.</param>
/// <param name="File">The document, as it was generated.</param>
internal sealed record VisualDocument(string Name, ReadOnlyMemory<byte> File)
{
    /// <summary>Gets Chromium's rendering of the same source, a document of the corpus, where there is one: shown beside ours, and held to nothing.</summary>
    public string? Chromium { get; init; }

    /// <summary>Gets LibreOffice's, in the same way.</summary>
    public string? LibreOffice { get; init; }
}
