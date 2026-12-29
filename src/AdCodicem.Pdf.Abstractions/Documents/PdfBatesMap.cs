using System.Buffers;
using System.Text;
using System.Text.Json;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Which Bates numbers each document of a set was given: what a load file or an inventory is made from. Written and read as JSON.
/// Immutable, and compared by what it holds.
/// </summary>
/// <example>
/// <code>
/// var entries = new List&lt;PdfBatesMapEntry&gt;();
/// var next = PdfBatesNumber.First;
///
/// foreach (var path in paths)
/// {
///     using var document = reader.Open(path);
///     var range = stamper.Number(document, numbering, next);
///     document.Save(Path.Combine(output, Path.GetFileName(path)));
///     entries.Add(new PdfBatesMapEntry(Path.GetFileName(path), range));
///     next = range.Next;
/// }
///
/// File.WriteAllText("map.json", new PdfBatesMap(entries).ToJson());
/// </code>
/// </example>
public sealed class PdfBatesMap : IEquatable<PdfBatesMap>
{
    private readonly PdfBatesMapEntry[] _entries;

    /// <summary>Initializes a map.</summary>
    /// <param name="entries">The documents, in the set's order. Two may have one name, and ranges are not compared with each other.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null, or holds null.</exception>
    public PdfBatesMap(IEnumerable<PdfBatesMapEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = [.. entries];

        foreach (var entry in _entries)
        {
            ArgumentNullException.ThrowIfNull(entry, nameof(entries));
        }

        Entries = Array.AsReadOnly(_entries);
    }

    /// <summary>Gets the documents, in the set's order.</summary>
    public IReadOnlyList<PdfBatesMapEntry> Entries { get; }

    /// <summary>
    /// Writes the map as one JSON object, as <c>bates-map-1.json</c> describes it: for each document its name, its first and last numbers, how many it
    /// has, the one that follows, and how they are written.
    /// </summary>
    /// <param name="writer">Where to write; its options decide the layout. It is flushed, not disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="writer"/> is where no value can start.</exception>
    public void WriteJson(Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        BatesMapJson.Write(_entries, writer);
        writer.Flush();
    }

    /// <summary>
    /// Gives the map as JSON, as <see cref="WriteJson"/> writes it, indented by two spaces, each line ended by a line feed
    /// whatever the platform: the same map gives the same text everywhere.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        var buffer = new ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer, Validation.ValidationReportJson.Options))
        {
            WriteJson(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Reads a map from JSON, as <see cref="WriteJson"/> writes it and <c>bates-map-1.json</c> describes it. A member the schema does not
    /// know is passed over.
    /// </summary>
    /// <param name="utf8Json">The JSON, in UTF-8, with or without a byte order mark.</param>
    /// <returns>The map.</returns>
    /// <exception cref="JsonException">
    /// The text is not JSON, or not a map's: another version, a document without a name or a first number, a member of another type or given
    /// twice, or a range no numbering gives, or whose last or next number is not the one its first and its count give.
    /// </exception>
    public static PdfBatesMap FromJson(ReadOnlySpan<byte> utf8Json) => new(BatesMapJson.Read(utf8Json));

    /// <summary>Tells whether <paramref name="other"/> holds the same documents, in the same order.</summary>
    /// <param name="other">The map to compare with.</param>
    /// <returns>Whether the two are equal.</returns>
    public bool Equals(PdfBatesMap? other) => other is not null && _entries.AsSpan().SequenceEqual(other._entries);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as PdfBatesMap);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);

        foreach (var entry in _entries)
        {
            hash.Add(entry);
        }

        return hash.ToHashCode();
    }
}
