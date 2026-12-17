using System.Buffers;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Cli;

namespace AdCodicem.Pdf.Tests;

/// <summary>A run of <c>adpdf</c> in-process: its exit code and what it wrote to each stream.</summary>
internal sealed record ToolRun(ToolExitCode ExitCode, string Output, string Error)
{
    /// <summary>Runs <paramref name="arguments"/> through the application with every verb.</summary>
    public static ToolRun Of(params string[] arguments) => Of(ToolApplication.CreateDefault(), arguments);

    /// <summary>Runs <paramref name="arguments"/> through <paramref name="application"/>.</summary>
    public static ToolRun Of(ToolApplication application, params string[] arguments)
    {
        using var output = new MemoryStream();
        using var error = new MemoryStream();
        ToolExitCode code;

        using (var console = new ToolConsole(output, error))
        {
            code = application.Run(arguments, console, TestContext.Current.CancellationToken);
        }

        return new ToolRun(code, Encoding.UTF8.GetString(output.ToArray()), Encoding.UTF8.GetString(error.ToArray()));
    }

    /// <summary>
    /// Gives <paramref name="element"/> as unindented JSON, its members in their order: two texts compared so are the same
    /// shape, which <see cref="JsonElement.DeepEquals"/>, blind to the order of members, does not tell.
    /// </summary>
    public static string Compact(JsonElement element)
    {
        var buffer = new ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer))
        {
            element.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Writes <paramref name="bytes"/> into a file of its own, deleted when the test's directory is.</summary>
    public static string WriteFile(TempDirectory directory, byte[] bytes, string name = "input.pdf")
    {
        var path = Path.Combine(directory.Path, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}

/// <summary>A directory of its own for a test's files, deleted with what it holds.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = Directory.CreateTempSubdirectory("adpdf-").FullName;
    }

    public string Path { get; }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
