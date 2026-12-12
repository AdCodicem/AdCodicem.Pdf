using System.Text;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Where a run writes: the standard output as bytes, which the JSON is written to, and the text that goes to it and to the
/// standard error. Text is UTF-8 without a byte order mark, lines ended by a line feed on every platform, so that the
/// same run gives the same bytes everywhere.
/// </summary>
internal sealed class ToolConsole : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Creates a console over <paramref name="output"/> and <paramref name="error"/>, which it leaves open.</summary>
    public ToolConsole(Stream output, Stream error)
    {
        OutputStream = output;
        Out = new StreamWriter(output, Utf8, bufferSize: 4096, leaveOpen: true) { NewLine = "\n" };
        Error = new StreamWriter(error, Utf8, bufferSize: 1024, leaveOpen: true) { NewLine = "\n", AutoFlush = true };
    }

    /// <summary>The standard output, for the JSON; flush <see cref="Out"/> before writing to it.</summary>
    public Stream OutputStream { get; }

    /// <summary>The standard output, for text.</summary>
    public TextWriter Out { get; }

    /// <summary>The standard error.</summary>
    public TextWriter Error { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        Out.Dispose();
        Error.Dispose();
    }
}
