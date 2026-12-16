using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an operation on existing documents changed beyond what was asked of it: each reference it dropped, each name it
/// renamed, each structure it could not carry, as entries with stable codes (<see cref="PdfOperationCode"/>), and, for an
/// assembly, the diagnostics the reading of its parts and the writing raised. The one report every such operation returns
/// (ADR 63): a save of page edits (<see cref="PdfSaveResult.Report"/>, whose diagnostics are the save's own,
/// <see cref="PdfSaveResult.Diagnostics"/>), and an assembly (<see cref="IPdfAssembler.Write"/>).
/// </summary>
/// <remarks>
/// Immutable; the entries and the diagnostics keep the order the operation met them in, which is the same for the same inputs.
/// <see cref="WriteTo"/> gives it as JSON, in a shape stable from the first stable release.
/// </remarks>
public sealed class PdfOperationReport
{
    /// <summary>A report with no entry.</summary>
    public static readonly PdfOperationReport Empty = new([]);

    private readonly PdfOperationEntry[] _entries;
    private readonly PdfOperationDiagnostic[] _diagnostics;

    /// <summary>
    /// Initializes a report of <paramref name="entries"/>, copied in their order: what an operation returns, and what a
    /// caller's test builds for the substitute of a service to return.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null, or holds a null entry.</exception>
    public PdfOperationReport(IEnumerable<PdfOperationEntry> entries)
        : this(entries, [])
    {
    }

    /// <summary>
    /// Initializes a report of <paramref name="entries"/> and <paramref name="diagnostics"/>, each copied in their order.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="diagnostics">The diagnostics the operation raised.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="entries"/> or <paramref name="diagnostics"/> is null, or holds a null element.
    /// </exception>
    public PdfOperationReport(IEnumerable<PdfOperationEntry> entries, IEnumerable<PdfOperationDiagnostic> diagnostics)
        : this(entries, diagnostics, 0)
    {
    }

    /// <summary>
    /// Initializes a report of <paramref name="entries"/> and <paramref name="diagnostics"/>, each copied in their order, and
    /// of <paramref name="suppressedCount"/> diagnostics a record at its capacity counted without keeping them.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="diagnostics">The diagnostics the operation raised and kept.</param>
    /// <param name="suppressedCount">The diagnostics the operation raised and did not keep.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="entries"/> or <paramref name="diagnostics"/> is null, or holds a null element.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="suppressedCount"/> is negative.</exception>
    public PdfOperationReport(IEnumerable<PdfOperationEntry> entries, IEnumerable<PdfOperationDiagnostic> diagnostics, int suppressedCount)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(diagnostics);
        _entries = [.. entries];
        ArgumentOutOfRangeException.ThrowIfNegative(suppressedCount);
        _diagnostics = [.. diagnostics];
        SuppressedCount = suppressedCount;

        foreach (var entry in _entries)
        {
            ArgumentNullException.ThrowIfNull(entry, nameof(entries));
        }

        foreach (var diagnostic in _diagnostics)
        {
            ArgumentNullException.ThrowIfNull(diagnostic, nameof(diagnostics));
        }
    }

    /// <summary>Gets the entries, in the order the operation met them.</summary>
    public IReadOnlyList<PdfOperationEntry> Entries => _entries;

    /// <summary>
    /// Gets the diagnostics the operation raised: the reader's, part by part, each part's in the order raised, then the writer's.
    /// A document, a file or a stream given as several parts is read as one: its diagnostics come once, under the first of them.
    /// </summary>
    public IReadOnlyList<PdfOperationDiagnostic> Diagnostics => _diagnostics;

    /// <summary>
    /// Gets the number of diagnostics the operation raised and did not keep: a part's reading, or the writer's, past
    /// <see cref="PdfDiagnostics.Capacity"/> counts what it raises without keeping it (<see cref="PdfDiagnostics.SuppressedCount"/>).
    /// A file or a stream read again for each pass counts the most one of its readings did not keep, each repeating what the
    /// others met: a lower bound where two readings drop different diagnostics.
    /// </summary>
    public int SuppressedCount { get; }

    /// <summary>
    /// Gets a value indicating whether the report holds no entry and no diagnostic, kept or counted: the operation did only what
    /// was asked, and read and wrote with nothing to say.
    /// </summary>
    public bool IsEmpty => _entries.Length == 0 && _diagnostics.Length == 0 && SuppressedCount == 0;

    /// <summary>Counts the entries of code <paramref name="code"/>.</summary>
    /// <param name="code">A code of <see cref="PdfOperationCode"/>.</param>
    /// <returns>How many entries carry it.</returns>
    public int Count(PdfOperationCode code)
    {
        var count = 0;

        foreach (var entry in _entries)
        {
            if (entry.Code == code)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Determines whether an entry carries code <paramref name="code"/>.</summary>
    /// <param name="code">A code of <see cref="PdfOperationCode"/>.</param>
    /// <returns>Whether one does.</returns>
    public bool Contains(PdfOperationCode code) => Count(code) > 0;

    /// <summary>
    /// Writes the report into <paramref name="writer"/> as one JSON object: <c>entries</c>, each with its <c>code</c>, its
    /// <c>part</c>, <c>pageIndex</c> and <c>object</c> (<c>number</c>, <c>generation</c>) where it has them, and its
    /// <c>message</c>; then <c>diagnostics</c>, each with its <c>severity</c> (<c>information</c>, <c>repair</c>,
    /// <c>warning</c>, <c>conformanceLoss</c>), its <c>code</c>, its <c>part</c> and <c>position</c> where it has them, and its
    /// <c>message</c>; then <c>suppressed</c>, <see cref="SuppressedCount"/>. The order is the report's.
    /// </summary>
    /// <param name="writer">The writer, where a value may stand: at its start, or after a property's name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A diagnostic's severity is none of <see cref="PdfDiagnosticSeverity"/>'s: one a caller built, the library raising none.
    /// The writer is then left within the object.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A message holds a lone surrogate, which JSON cannot carry: one a caller built, the library's quoting none.
    /// </exception>
    public void WriteTo(Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject();
        writer.WriteStartArray("entries");

        foreach (var entry in _entries)
        {
            writer.WriteStartObject();
            writer.WriteString("code", entry.Code.Value);

            if (entry.Part is { } part)
            {
                writer.WriteNumber("part", part);
            }

            if (entry.PageIndex is { } page)
            {
                writer.WriteNumber("pageIndex", page);
            }

            if (entry.ObjectId is { } id)
            {
                writer.WriteStartObject("object");
                writer.WriteNumber("number", id.Number);
                writer.WriteNumber("generation", id.Generation);
                writer.WriteEndObject();
            }

            writer.WriteString("message", entry.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("diagnostics");

        foreach (var (diagnostic, part) in _diagnostics)
        {
            writer.WriteStartObject();
            writer.WriteString("severity", Severity(diagnostic.Severity));
            writer.WriteString("code", diagnostic.Code.Value);

            if (part is { } index)
            {
                writer.WriteNumber("part", index);
            }

            if (diagnostic.Position >= 0)
            {
                writer.WriteNumber("position", diagnostic.Position);
            }

            writer.WriteString("message", diagnostic.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteNumber("suppressed", SuppressedCount);
        writer.WriteEndObject();
    }

    /// <summary>Gives the report as JSON, as <see cref="WriteTo"/> writes it, unindented.</summary>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="WriteTo"/> says.</exception>
    /// <exception cref="ArgumentException">As <see cref="WriteTo"/> says.</exception>
    public string ToJson()
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string Severity(PdfDiagnosticSeverity severity) => severity switch
    {
        PdfDiagnosticSeverity.Information => "information",
        PdfDiagnosticSeverity.Repair => "repair",
        PdfDiagnosticSeverity.Warning => "warning",
        PdfDiagnosticSeverity.ConformanceLoss => "conformanceLoss",
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, "The severity is not one of PdfDiagnosticSeverity's."),
    };
}
