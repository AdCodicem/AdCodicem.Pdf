namespace AdCodicem.Pdf.Cli;

/// <summary>Checks a verb's positional arguments.</summary>
internal static class ToolCommandArguments
{
    /// <summary>The one positional argument the verb takes.</summary>
    /// <exception cref="ToolUsageException">There is none, or more than one.</exception>
    public static string Single(ToolArguments arguments, string name) => arguments.Positionals.Count switch
    {
        1 => arguments.Positionals[0],
        0 => throw new ToolUsageException($"Missing argument: {name}."),
        _ => throw new ToolUsageException($"Unexpected argument '{arguments.Positionals[1]}': one {name} is expected."),
    };

    /// <summary>The value of a required option.</summary>
    /// <exception cref="ToolUsageException">The option was not given.</exception>
    public static string Required(ToolArguments arguments, ToolOption option) =>
        arguments.Value(option.Name) ?? throw new ToolUsageException($"Missing option: {option.Alias ?? option.Name} {option.ValueName}.");
}
