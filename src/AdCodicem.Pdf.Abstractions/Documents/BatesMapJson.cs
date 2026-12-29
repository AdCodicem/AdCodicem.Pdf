using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AdCodicem.Pdf.Documents;

/// <summary>Writes and reads a <see cref="PdfBatesMap"/> as the JSON <c>docs/website/static/schemas/bates-map-1.json</c> describes.</summary>
internal static class BatesMapJson
{
    /// <summary>Where the schema the JSON follows is published, which the JSON names under <c>$schema</c>.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/bates-map-1.json";

    /// <summary>The version of the form, which a read checks.</summary>
    private const int Version = 1;

    /// <summary>Writes <paramref name="entries"/>.</summary>
    public static void Write(ReadOnlySpan<PdfBatesMapEntry> entries, Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteNumber("version", Version);
        writer.WriteStartArray("documents");

        foreach (var entry in entries)
        {
            var range = entry.Range;
            writer.WriteStartObject();
            writer.WriteString("name", entry.Name);
            writer.WriteNumber("first", range.First.Value);

            if (range.Last is { } last)
            {
                writer.WriteNumber("last", last.Value);
            }
            else
            {
                writer.WriteNull("last");
            }

            writer.WriteNumber("count", range.Count);
            writer.WriteNumber("next", range.Next.Value);
            writer.WriteString("prefix", range.Prefix);
            writer.WriteNumber("digits", range.Digits);
            writer.WriteString("suffix", range.Suffix);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>Reads entries; what it holds follows the length of the text.</summary>
    /// <exception cref="JsonException">The text is not JSON, or not a map's.</exception>
    public static List<PdfBatesMapEntry> Read(ReadOnlySpan<byte> json)
    {
        var bytes = json.StartsWith(Encoding.UTF8.Preamble) ? json[Encoding.UTF8.Preamble.Length..] : json;
        using var document = Parse(bytes.ToArray());
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != Version)
        {
            throw new JsonException("The JSON is not a map of Bates numbers of version 1.");
        }

        if (!root.TryGetProperty("documents", out var documents) || documents.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The map has no list of documents.");
        }

        var entries = new List<PdfBatesMapEntry>(documents.GetArrayLength());

        foreach (var item in documents.EnumerateArray())
        {
            try
            {
                var range = new PdfBatesRange(
                    PdfBatesNumber.Create(Number(item, "first")), checked((int)Number(item, "count")), Text(item, "prefix"), checked((int)Number(item, "digits")), Text(item, "suffix"));

                if (LastOf(item) != range.Last?.Value || Number(item, "next") != range.Next.Value)
                {
                    throw new ArgumentException("its \"last\" or its \"next\" is not what its \"first\" and its \"count\" give.");
                }

                entries.Add(new PdfBatesMapEntry(Text(item, "name"), range));
            }
            catch (Exception exception) when (exception is ArgumentException or OverflowException or InvalidOperationException or ValueObjects.ValueObjectException)
            {
                // An element that is no object, or a string that is no UTF-16, is refused as an operation not valid on it.
                throw new JsonException(
                    string.Create(CultureInfo.InvariantCulture, $"Document {entries.Count + 1} of the map, counted from 1, has no range a numbering gives: {exception.Message}"), exception);
            }
        }

        return entries;
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> json)
    {
        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (InvalidOperationException exception)
        {
            // Names are compared, to find one given twice: one that is no UTF-16 cannot be.
            throw new JsonException("A member's name holds a lone surrogate, which UTF-16 does not encode.", exception);
        }
    }

    /// <summary>Gives the last number, or null where the JSON says null.</summary>
    private static long? LastOf(JsonElement item) =>
        item.TryGetProperty("last", out var value) && value.ValueKind == JsonValueKind.Null ? null : Number(item, "last");

    private static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Missing(name, "a text");

    private static long Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : throw Missing(name, "a whole number");

    private static ArgumentException Missing(string name, string kind) => new($"its \"{name}\" is missing, or not {kind}.");
}
