using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What pikepdf reads of a document's version and metadata (<see cref="PikepdfReferee.DescribeAsync"/>).</summary>
/// <param name="Version">The header's version, as qpdf reads it: <c>1.4</c>, <c>2.0</c>.</param>
/// <param name="ExtensionLevel">The level of the catalog's Adobe developer extension, 0 when there is none.</param>
/// <param name="Xmp">The XMP packet's properties, keyed by qualified name — <c>{http://purl.org/dc/elements/1.1/}title</c>
/// —, each a string, a list of strings, or null; empty when the document has no packet.</param>
/// <param name="Warnings">What qpdf repaired to read the document, empty for a sound file.</param>
public sealed record PikepdfDescription(
    string Version, int ExtensionLevel, IReadOnlyDictionary<string, JsonElement> Xmp, IReadOnlyList<string> Warnings);
