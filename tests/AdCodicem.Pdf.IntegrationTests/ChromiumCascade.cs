namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The styles of the elements of a page.</summary>
/// <param name="Styles">What the properties of each different style compute to.</param>
/// <param name="Elements">For each element, the places among them of its own style, of that of its <c>::before</c> and of that of its <c>::after</c>, null where there is none.</param>
public sealed record ChromiumCascade(IReadOnlyList<Dictionary<string, string>> Styles, IReadOnlyList<int?[]> Elements);
