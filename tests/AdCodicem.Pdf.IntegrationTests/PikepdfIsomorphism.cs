namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>pikepdf's answer on whether two object graphs are isomorphic (<see cref="PikepdfReferee.AreIsomorphicAsync"/>).</summary>
/// <param name="IsIsomorphic">Whether the graphs, as qpdf read them, are isomorphic.</param>
/// <param name="ObjectsPaired">How many indirect objects were paired before the walk ended.</param>
/// <param name="Difference">Where the graphs part, as a path from the trailer, and how; null when they do not.</param>
/// <param name="FirstWarnings">What qpdf repaired to read the first document — a table rebuilt, a stream's length
/// recovered —, empty for a sound file.</param>
/// <param name="SecondWarnings">The same, for the second document.</param>
/// <remarks>
/// qpdf serves the graph it recovers, so a file whose offsets are wrong can come back isomorphic to its source: a test
/// holding a writer's output to its input asserts <see cref="SecondWarnings"/> as well — empty, or no worse than
/// <see cref="FirstWarnings"/> for a damaged input.
/// </remarks>
public sealed record PikepdfIsomorphism(
    bool IsIsomorphic,
    int ObjectsPaired,
    string? Difference,
    IReadOnlyList<string> FirstWarnings,
    IReadOnlyList<string> SecondWarnings);
