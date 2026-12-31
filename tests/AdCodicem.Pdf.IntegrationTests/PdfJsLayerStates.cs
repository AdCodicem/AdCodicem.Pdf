namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What pdf.js shows of a document's layers under its two intents (<see cref="PdfJsReferee.LayerStatesAsync"/>).</summary>
/// <param name="Groups">Whether each group of <c>/OCGs</c>, in its order, is visible.</param>
/// <param name="Pages">For each page, whether each content that is optional is visible, in the order they are drawn.</param>
public sealed record PdfJsLayerStates(IReadOnlyList<(bool Display, bool Print)> Groups, IReadOnlyList<IReadOnlyList<(bool Display, bool Print)>> Pages);
