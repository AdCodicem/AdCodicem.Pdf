using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>The JSON shapes more than one verb writes.</summary>
internal static class ToolJsonObjects
{
    /// <summary>Writes <paramref name="id"/> as <c>{ "number": n, "generation": g }</c>, the validation report's shape.</summary>
    public static void WriteObjectId(Utf8JsonWriter writer, string name, PdfObjectId id)
    {
        writer.WriteStartObject(name);
        writer.WriteNumber("number", id.Number);
        writer.WriteNumber("generation", id.Generation);
        writer.WriteEndObject();
    }

    /// <summary>Writes the reader's or the writer's diagnostics, in their order.</summary>
    public static void WriteDiagnostics(Utf8JsonWriter writer, string name, PdfDiagnostics diagnostics)
    {
        writer.WriteStartArray(name);

        foreach (var diagnostic in diagnostics)
        {
            writer.WriteStartObject();
            writer.WriteString("severity", ToolText.Camel(diagnostic.Severity));
            writer.WriteString("code", diagnostic.Code);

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
