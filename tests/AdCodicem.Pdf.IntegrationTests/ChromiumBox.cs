namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Where Chromium puts the border of an element.</summary>
/// <param name="Name">The element's <c>id</c>, or its tag where it has none.</param>
/// <param name="Box">Its left, its top, its width and its height, in CSS pixels.</param>
public sealed record ChromiumBox(string Name, double[] Box);
