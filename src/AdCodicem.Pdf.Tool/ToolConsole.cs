using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Where a run writes: the standard output as bytes, which the JSON is written to, and the text that goes to it and to the
/// standard error. Text is UTF-8 without a byte order mark, lines ended by a line feed on every platform, so that the
/// same run gives the same bytes everywhere.
/// </summary>
internal sealed class ToolConsole : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Stream _error;
    private readonly Func<Stream> _document;

    /// <summary>Creates a console over <paramref name="output"/> and <paramref name="error"/>, which it leaves open, a document written into <paramref name="output"/> too.</summary>
    public ToolConsole(Stream output, Stream error)
        : this(output, error, () => output)
    {
    }

    /// <summary>
    /// Creates a console over <paramref name="output"/> and <paramref name="error"/>, which it leaves open, and
    /// <paramref name="document"/>, which opens the standard output for a document: .NET's own stream hides that the reader of a
    /// pipe has gone.
    /// </summary>
    public ToolConsole(Stream output, Stream error, Func<Stream> document)
    {
        _error = error;
        _document = document;
        OutputStream = new StandardOutput(output);
        Out = new StreamWriter(OutputStream, Utf8, bufferSize: 4096, leaveOpen: true) { NewLine = "\n" };
        Error = ErrorWriter(new StandardOutput(error, "error", silent: true));
    }

    /// <summary>The standard output, for the JSON; flush <see cref="Out"/> before writing to it.</summary>
    public Stream OutputStream { get; private set; }

    /// <summary>The standard output, for text, or the standard error once <see cref="TakeOutput"/> gave the output to a document.</summary>
    public TextWriter Out { get; private set; }

    /// <summary>The standard error.</summary>
    public TextWriter Error { get; }

    /// <summary>
    /// The layout of every JSON the tool writes, the validation report's: indented by two spaces, lines ended by a line
    /// feed, and only what JSON requires escaped.
    /// </summary>
    public static JsonWriterOptions JsonOptions { get; } = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        // What is written nests as what was read does, which the limits on reading bound.
        MaxDepth = int.MaxValue,
    };

    /// <summary>Gives the standard output to a document: what the run reports goes to the standard error from then on, its text and its JSON.</summary>
    public Stream TakeOutput()
    {
        var document = _document();
        Out.Dispose();
        OutputStream = new StandardOutput(_error, "error");
        Out = ErrorWriter(OutputStream);
        return document;
    }

    private static StreamWriter ErrorWriter(Stream error) => new(error, Utf8, bufferSize: 1024, leaveOpen: true) { NewLine = "\n", AutoFlush = true };

    /// <summary>Writes one JSON document to the standard output, as <paramref name="write"/> writes it, on one line unless <paramref name="indented"/>, then a line feed.</summary>
    public void WriteJson<TState>(TState state, Action<Utf8JsonWriter, TState> write, bool indented = true)
    {
        Out.Flush();

        using (var writer = new Utf8JsonWriter(OutputStream, JsonOptions with { Indented = indented }))
        {
            write(writer, state);
        }

        OutputStream.WriteByte((byte)'\n');
        OutputStream.Flush();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Out.Dispose();
        Error.Dispose();
    }
}
