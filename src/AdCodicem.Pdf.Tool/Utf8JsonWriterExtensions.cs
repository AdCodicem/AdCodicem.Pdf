using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>The JSON shapes more than one verb writes.</summary>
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

                writer.WriteString("message", diagnostic.Message);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }
    }
}
