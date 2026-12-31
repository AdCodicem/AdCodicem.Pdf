namespace AdCodicem.Pdf.Cli;

/// <summary>What a JSON file a verb reads may be at most (<see cref="PlanFile"/>).</summary>
/// <param name="MaxLength">How long, in bytes: it is read whole.</param>
/// <param name="MaxDepth">How deep it may nest.</param>
/// <param name="Remedy">What a refusal of its length ends with, a space before it; empty where nothing lifts the bound.</param>
internal readonly record struct PlanBounds(int MaxLength, int MaxDepth, string Remedy = "");
