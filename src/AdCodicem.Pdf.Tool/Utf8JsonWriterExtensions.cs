using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>The JSON shapes more than one verb writes.</summary>
/// <remarks>
/// An operation's report is written here rather than through <see cref="PdfOperationReport.WriteTo"/>, in the same shape:
/// <c>pages</c>, <c>attachments</c>, <c>outline</c>, <c>merge</c> and its like lay out <c>report</c>, <c>diagnostics</c> and
/// <c>suppressedDiagnostics</c> side by side in their version 1 schemas, a layout <c>WriteTo</c>'s single object would break
/// (#967). <c>ToolMergeTests</c> and <c>CorpusToolTests</c> hold <c>merge</c>'s JSON to <c>ToJson</c>, member order included,
/// so that the two shapes cannot drift apart.
/// </remarks>
internal static class Utf8JsonWriterExtensions
{
    extension(Utf8JsonWriter writer)
    {
        /// <summary>Writes <paramref name="id"/> as <c>{ "number": n, "generation": g }</c>, the validation report's shape.</summary>
        public void WriteObjectId(string name, PdfObjectId id)
        {
            writer.WriteStartObject(name);
            writer.WriteNumber("number", id.Number);
            writer.WriteNumber("generation", id.Generation);
            writer.WriteEndObject();
        }

        /// <summary>Writes the reader's or the writer's diagnostics, in their order.</summary>
        public void WriteDiagnostics(string name, PdfDiagnostics diagnostics)
        {
            writer.WriteStartArray(name);

            foreach (var diagnostic in diagnostics)
            {
                writer.WriteStartObject();
                writer.WriteString("severity", diagnostic.Severity.ToCamelCase());
                writer.WriteString("code", diagnostic.Code.Value);

                if (diagnostic.Position >= 0)
                {
                    writer.WriteNumber("position", diagnostic.Position);
                }

                writer.WriteString("message", ToolApplication.ForTheTool(diagnostic));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        /// <summary>
        /// Writes what an assembly of files gave: each part's page counts under <c>parts</c>, the pages, the size and the report.
        /// </summary>
        public void WriteAssembly(AssemblyResult result)
        {
            writer.WriteStartArray("parts");

            foreach (var part in result.Plan.Parts)
            {
                writer.WriteStartObject();
                writer.WriteNumber("sourcePages", part.SourcePageCount);
                writer.WriteNumber("pages", part.PageCount);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteAssemblyTotals(result);
        }

        /// <summary>Writes what an assembly gave as a whole: the pages, the size and the report.</summary>
        public void WriteAssemblyTotals(AssemblyResult result)
        {
            writer.WriteNumber("pages", result.Plan.PageCount);
            writer.WriteWritten(result.BytesWritten, result.Report, result.Report.Entries);
        }

        /// <summary>Writes the size of a file a service wrote, and what the service reports, its <paramref name="entries"/> as the verb words them.</summary>
        public void WriteWritten(long bytes, PdfOperationReport report, IEnumerable<PdfOperationEntry> entries)
        {
            writer.WriteNumber("bytesWritten", bytes);
            writer.WriteOperationEntries("report", entries);
            writer.WriteOperationDiagnostics("diagnostics", report);
            writer.WriteNumber("suppressedDiagnostics", report.SuppressedCount);
        }

        /// <summary>
        /// Writes the entries of an operation's report, in their order: the code, the part an assembly read it from and the
        /// page, both counted from 0, the object, and the message.
        /// </summary>
        public void WriteOperationEntries(string name, PdfOperationReport report) => writer.WriteOperationEntries(name, report.Entries);

        /// <summary>Writes <paramref name="entries"/>, as those of an operation's report.</summary>
        public void WriteOperationEntries(string name, IEnumerable<PdfOperationEntry> entries)
        {
            writer.WriteStartArray(name);

            foreach (var entry in entries)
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
                    writer.WriteObjectId("object", id);
                }

                writer.WriteString("message", ToolApplication.ForTheTool(entry).Message);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        /// <summary>
        /// Writes the diagnostics of an operation's report, in their order, as <see cref="PdfOperationReport.WriteTo"/> writes
        /// them: the severity, the code, the part an assembly read it from, counted from 0, the position, and the message.
        /// </summary>
        public void WriteOperationDiagnostics(string name, PdfOperationReport report)
        {
            writer.WriteStartArray(name);

            foreach (var (diagnostic, part) in report.Diagnostics)
            {
                writer.WriteStartObject();
                writer.WriteString("severity", diagnostic.Severity.ToCamelCase());
                writer.WriteString("code", diagnostic.Code.Value);

                if (part is { } index)
                {
                    writer.WriteNumber("part", index);
                }

                if (diagnostic.Position >= 0)
                {
                    writer.WriteNumber("position", diagnostic.Position);
                }

                writer.WriteString("message", ToolApplication.ForTheTool(diagnostic));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }
    }
}
