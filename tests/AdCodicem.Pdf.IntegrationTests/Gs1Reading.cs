namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What GS1's engine makes of what a scanner read.</summary>
/// <param name="Text">The data with each AI in parentheses; null where it is refused.</param>
/// <param name="Error">What it is refused for; null where it is not.</param>
public sealed record Gs1Reading(string? Text, string? Error);
