using System.Text.Encodings.Web;
using System.Text.Json;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// The layout of every JSON the tool writes, the validation report's: indented by two spaces, lines ended by a line feed,
/// and only what JSON requires escaped. Each document names its schema under <c>$schema</c>, published with the site.
/// </summary>
internal static class ToolJson
{
    /// <summary>Where the schemas are published.</summary>
    public const string SchemaBase = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/";

    /// <summary>The writer's options.</summary>
    public static JsonWriterOptions Options { get; } = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Writes one JSON document to the console's standard output, then a line feed, as <paramref name="write"/> writes it.
    /// </summary>
    public static void Write<TState>(ToolConsole console, TState state, Action<Utf8JsonWriter, TState> write)
    {
        console.Out.Flush();

        using (var writer = new Utf8JsonWriter(console.OutputStream, Options))
        {
            write(writer, state);
        }

        console.OutputStream.WriteByte((byte)'\n');
        console.OutputStream.Flush();
    }
}
