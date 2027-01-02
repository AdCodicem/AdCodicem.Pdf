using System.Buffers;
using System.Collections.Frozen;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html;

/// <summary>What a render found in a document that the PDF does not show as it asks, and what is worth knowing of it.</summary>
/// <remarks>
/// Immutable; the findings keep the order they were met in, which is the same for the same inputs. What is found again at the same place is counted
/// (<see cref="PdfRenderFinding.Count"/>), not repeated. <see cref="WriteTo"/> gives it as JSON, in a shape stable from the first stable release.
/// </remarks>
public sealed class PdfRenderReport
{
    /// <summary>How many times each code was found past the findings kept.</summary>
    private readonly IReadOnlyDictionary<PdfDiagnosticCode, int> _suppressed;

    /// <summary>A report with no finding.</summary>
    public static readonly PdfRenderReport Empty = new([]);

    /// <summary>Initializes a report: what a caller's test builds for the substitute of a renderer to return.</summary>
    /// <param name="findings">The findings, which are copied in their order.</param>
    /// <param name="suppressedCount">The findings met past <see cref="PdfRenderOptions.FindingCapacity"/>, and not kept, which are counted under no code.</param>
    /// <exception cref="ArgumentNullException"><paramref name="findings"/> is null, or holds a null finding.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="suppressedCount"/> is negative.</exception>
    public PdfRenderReport(IEnumerable<PdfRenderFinding> findings, int suppressedCount = 0)
        : this(findings, suppressedCount, FrozenDictionary<PdfDiagnosticCode, int>.Empty)
    {
    }

    internal PdfRenderReport(IEnumerable<PdfRenderFinding> findings, int suppressedCount, IReadOnlyDictionary<PdfDiagnosticCode, int> suppressed)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentOutOfRangeException.ThrowIfNegative(suppressedCount);
        PdfRenderFinding[] copied = [.. findings];

        foreach (var finding in copied)
        {
            ArgumentNullException.ThrowIfNull(finding, nameof(findings));
        }

        Findings = Array.AsReadOnly(copied);
        SuppressedCount = suppressedCount;
        _suppressed = suppressed;
    }

    /// <summary>Gets the findings, in the order they were met.</summary>
    public IReadOnlyList<PdfRenderFinding> Findings { get; }

    /// <summary>Gets how many findings were met past <see cref="PdfRenderOptions.FindingCapacity"/>, and not kept.</summary>
    public int SuppressedCount { get; }

    /// <summary>Gets a value indicating whether there is no finding, kept or not.</summary>
    public bool IsEmpty => Findings.Count == 0 && SuppressedCount == 0;

    /// <summary>
    /// Counts how many times what <paramref name="code"/> names was found, whether or not the findings were kept: a document full of what is found first hides
    /// nothing of what comes after. What the writer of the PDF found past the thousand diagnostics it keeps is in <see cref="SuppressedCount"/> alone.
    /// </summary>
    /// <param name="code">A code of <see cref="PdfDiagnosticCode"/>.</param>
    /// <returns>The sum of the counts of the findings that carry it, and of those not kept.</returns>
    public long Count(PdfDiagnosticCode code)
    {
        long count = _suppressed.GetValueOrDefault(code);

        foreach (var finding in Findings)
        {
            if (finding.Code == code)
            {
                count += finding.Count;
            }
        }

        return count;
    }

    /// <summary>Determines whether a finding carries <paramref name="code"/>, kept or not.</summary>
    /// <param name="code">A code of <see cref="PdfDiagnosticCode"/>.</param>
    /// <returns>Whether one does.</returns>
    public bool Contains(PdfDiagnosticCode code) => Count(code) > 0;

    /// <summary>
    /// Writes the report into <paramref name="writer"/> as one JSON object: <c>findings</c>, each with its <c>severity</c> (<c>information</c>,
    /// <c>repair</c>, <c>warning</c>, <c>conformanceLoss</c>), its <c>code</c>, its <c>source</c>, <c>line</c> and <c>column</c> where it has a place, its
    /// <c>count</c> and its <c>message</c>; then <c>suppressed</c>, <see cref="SuppressedCount"/>.
    /// </summary>
    /// <param name="writer">The writer, where a value may stand: at its start, or after a property's name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is null.</exception>
    /// <remarks>A lone surrogate, in the name of a source or in a message a caller built, is written as U+FFFD: JSON cannot carry one.</remarks>
    public void WriteTo(Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject();
        writer.WriteStartArray("findings");

        foreach (var finding in Findings)
        {
            writer.WriteStartObject();
            writer.WriteString("severity", PdfDiagnosticSeverityJson.NameOf(finding.Severity));
            writer.WriteString("code", finding.Code.Value);

            if (finding.Location is { } location)
            {
                writer.WriteString("source", location.Source);
                writer.WriteNumber("line", location.Line);
                writer.WriteNumber("column", location.Column);
            }

            writer.WriteNumber("count", finding.Count);
            writer.WriteString("message", finding.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteNumber("suppressed", SuppressedCount);
        writer.WriteEndObject();
    }

    /// <summary>Gives the report as JSON, as <see cref="WriteTo"/> writes it, unindented.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        var buffer = new ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
