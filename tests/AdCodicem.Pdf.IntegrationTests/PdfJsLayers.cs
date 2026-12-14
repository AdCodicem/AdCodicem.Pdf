using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The default optional-content configuration pdf.js applies to a document (<see cref="PdfJsReferee.LayersAsync"/>).</summary>
/// <param name="Name">The configuration's <c>/Name</c>, or null.</param>
/// <param name="Creator">The configuration's <c>/Creator</c>, or null.</param>
/// <param name="Groups">Each group of <c>/OCGs</c>, in its order: its name and whether pdf.js shows it.</param>
/// <param name="Order">The tree pdf.js's layers panel shows, groups by name: a name, an array of children, or an object
/// <c>{"name": label, "order": [...]}</c> — the groups <c>/Order</c> does not list come last, under a null label;
/// null when the document has no group.</param>
public sealed record PdfJsLayers(string? Name, string? Creator, IReadOnlyList<(string? Name, bool Visible)> Groups, JsonElement Order);
