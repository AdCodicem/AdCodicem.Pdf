namespace AdCodicem.Pdf.Cli;

/// <summary>An option a verb accepts.</summary>
/// <param name="Name">Its long name, with its two dashes: <c>--json</c>.</param>
/// <param name="Description">One line for the help.</param>
/// <param name="ValueName">The name of the value it takes, shown in the help, or null for a flag.</param>
/// <param name="Alias">Its short name, with its dash, or null: <c>-o</c>.</param>
internal sealed record ToolOption(string Name, string Description, string? ValueName = null, string? Alias = null)
{
    /// <summary>Every verb's <c>--json</c>.</summary>
    public static ToolOption Json { get; } = new("--json", "Write the result as JSON on the standard output.");

    /// <summary>What turns the pruning off, in every verb that takes some of a document's pages into another.</summary>
    public static ToolOption KeepUnusedResources { get; } =
        new("--keep-unused-resources", "Keep the fonts, images and other resources that the pages taken do not use, instead of leaving them behind.");

    /// <summary>
    /// Every verb's <c>--no-limits</c>: reads the files under <see cref="Documents.PdfReaderLimits.Unbounded"/>, for a file
    /// its user trusts that reaches one of the reader's guards.
    /// </summary>
    public static ToolOption NoLimits { get; } = new("--no-limits", "Read without the reader's limits, for a file you trust.");

    /// <summary>
    /// Whether the option takes an empty value: free text, such as a description, may be empty; a path, a number or a name
    /// from a set may not, an empty one being a script's variable left unset.
    /// </summary>
    public bool TakesEmpty { get; init; }

    /// <summary>Whether the option may be given more than once, each time with another value.</summary>
    public bool Repeats { get; init; }

    /// <summary>Whether the option takes a value.</summary>
    public bool TakesValue => ValueName is not null;

    /// <summary>Whether <paramref name="token"/> names the option.</summary>
    public bool Matches(string token) => token == Name || (Alias is not null && token == Alias);
}
