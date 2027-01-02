namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What a page marks as no part of what the document says (<see cref="PikepdfReferee.ArtifactsAsync"/>).</summary>
/// <param name="Box">Its <c>/MediaBox</c>.</param>
/// <param name="Rotate">Its <c>/Rotate</c>.</param>
/// <param name="Artifacts">The artifacts, in the order they are drawn.</param>
public sealed record PikepdfArtifactPage(IReadOnlyList<double> Box, int Rotate, IReadOnlyList<PikepdfArtifact> Artifacts);
