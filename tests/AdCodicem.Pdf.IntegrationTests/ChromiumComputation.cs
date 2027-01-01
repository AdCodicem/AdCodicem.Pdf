namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A page, and what its element whose <c>id</c> is <c>subject</c> is given.</summary>
/// <param name="Html">The page.</param>
/// <param name="Declarations">The declarations, each text in place of the one before.</param>
/// <param name="Properties">The names of the properties asked for.</param>
public sealed record ChromiumComputation(string Html, IReadOnlyList<string> Declarations, IReadOnlyList<string> Properties);
