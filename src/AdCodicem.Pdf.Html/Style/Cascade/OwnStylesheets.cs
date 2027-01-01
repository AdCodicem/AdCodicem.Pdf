namespace AdCodicem.Pdf.Html.Style;

/// <summary>The stylesheets the engine has of its own, which are files beside this one.</summary>
internal static class OwnStylesheets
{
    /// <summary>What every document has.</summary>
    internal static readonly string UserAgent = Read("user-agent.css");

    /// <summary>What one in quirks mode has as well.</summary>
    internal static readonly string Quirks = Read("user-agent-quirks.css");

    /// <summary>What attributes say that a selector can read.</summary>
    internal static readonly string Hints = Read("presentational-hints.css");

    private static string Read(string name)
    {
        using var stream = typeof(OwnStylesheets).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The assembly does not have its resource {name}.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
