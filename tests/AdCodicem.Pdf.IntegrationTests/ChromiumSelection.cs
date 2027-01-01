namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A page, and the selectors asked of it.</summary>
/// <param name="Name">What a failure calls it.</param>
/// <param name="Html">The page.</param>
/// <param name="Selectors">The selectors.</param>
public sealed record ChromiumSelection(string Name, string Html, IReadOnlyList<string> Selectors);
