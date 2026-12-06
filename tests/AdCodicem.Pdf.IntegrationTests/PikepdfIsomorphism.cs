namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>pikepdf's answer on whether two object graphs are isomorphic (<see cref="PikepdfReferee.AreIsomorphicAsync"/>).</summary>
/// <param name="IsIsomorphic">Whether the graphs are isomorphic.</param>
/// <param name="ObjectsPaired">How many indirect objects were paired before the walk ended.</param>
/// <param name="Difference">Where the graphs part, as a path from the trailer, and how; null when they do not.</param>
public sealed record PikepdfIsomorphism(bool IsIsomorphic, int ObjectsPaired, string? Difference);
