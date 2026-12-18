namespace AdCodicem.Pdf.Cli;

/// <summary>An option a verb accepts.</summary>
/// <param name="Name">Its long name, with its two dashes: <c>--json</c>.</param>
/// <param name="Alias">Its short name, with its dash, or null: <c>-o</c>.</param>
/// <param name="ValueName">The name of the value it takes, shown in the help, or null for a flag.</param>
/// <param name="Description">One line for the help.</param>
internal sealed record ToolOption(string Name, string? Alias, string? ValueName, string Description)
{
    /// <summary>Every verb's <c>--json</c>.</summary>
    public static ToolOption Json { get; } = new("--json", null, null, "Write the result as JSON on the standard output.");

    /// <summary>
    /// Every verb's <c>--no-limits</c>: reads the files under <see cref="Documents.PdfReaderLimits.Unbounded"/>, for a file
    /// its user trusts that reaches one of the reader's guards.
    /// </summary>
    public static ToolOption NoLimits { get; } = new("--no-limits", null, null, "Read without the reader's limits, for a file you trust.");

    /// <summary>
    /// Whether the option takes an empty value: free text, such as a description, may be empty; a path, a number or a name
    /// from a set may not, an empty one being a script's variable left unset.
    /// </summary>
    public bool TakesEmpty { get; init; }

    /// <summary>Whether the option takes a value.</summary>
    public bool TakesValue => ValueName is not null;

    /// <summary>Whether <paramref name="token"/> names the option.</summary>
    public bool Matches(string token) => token == Name || (Alias is not null && token == Alias);
}
