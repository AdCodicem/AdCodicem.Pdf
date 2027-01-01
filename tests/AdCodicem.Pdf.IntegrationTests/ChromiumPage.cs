namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A page whose every element is asked about.</summary>
/// <param name="Html">The page.</param>
/// <param name="Properties">The names of the properties asked for.</param>
public sealed record ChromiumPage(string Html, IReadOnlyList<string> Properties);
