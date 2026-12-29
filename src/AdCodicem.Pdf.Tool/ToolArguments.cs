namespace AdCodicem.Pdf.Cli;

/// <summary>A verb's command line, parsed against the options the verb accepts.</summary>
internal sealed class ToolArguments
{
    private readonly Dictionary<string, List<string>> _options;

    private ToolArguments(IReadOnlyList<string> positionals, Dictionary<string, List<string>> options, bool helpRequested)
    {
        Positionals = positionals;
        _options = options;
        HelpRequested = helpRequested;
    }

    /// <summary>The arguments that are not options, in their order.</summary>
    public IReadOnlyList<string> Positionals { get; }

    /// <summary>Whether <c>-h</c> or <c>--help</c> was given.</summary>
    public bool HelpRequested { get; }

    /// <summary>
    /// Parses <paramref name="arguments"/>: an option is <c>--name</c>, <c>--name value</c> or <c>--name=value</c>, its
    /// alias <c>-o value</c>; <c>--</c> ends the options; anything else is a positional argument.
    /// </summary>
    /// <exception cref="ToolUsageException">
    /// An option is unknown, given twice where it does not repeat, or lacks its value or has one it does not take; an argument or an option's value is empty.
    /// </exception>
    public static ToolArguments Parse(ReadOnlySpan<string> arguments, IReadOnlyList<ToolOption> accepted)
    {
        var positionals = new List<string>();
        var options = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var help = false;
        var optionsEnded = false;

        for (var index = 0; index < arguments.Length; index++)
        {
            var token = arguments[index];

            if (optionsEnded || token.Length < 2 || token[0] != '-')
            {
                // An empty argument — a script's variable left unset — names nothing a verb takes: a file, an action, pages.
                positionals.Add(token.Length > 0 ? token : throw new ToolUsageException("An empty argument names nothing."));
                continue;
            }

            if (token == "--")
            {
                optionsEnded = true;
                continue;
            }

            if (token is "-h" or "--help")
            {
                help = true;
                continue;
            }

            string? inline = null;
            var equals = token.StartsWith("--", StringComparison.Ordinal) ? token.IndexOf('=', StringComparison.Ordinal) : -1;

            if (equals > 0)
            {
                inline = token[(equals + 1)..];
                token = token[..equals];
            }

            var option = Find(accepted, token) ?? throw new ToolUsageException($"Unknown option '{token}'.");

            if (options.TryGetValue(option.Name, out var values) && !option.Repeats)
            {
                throw new ToolUsageException($"Option '{option.Name}' is given twice.");
            }

            if (!option.TakesValue)
            {
                if (inline is not null)
                {
                    throw new ToolUsageException($"Option '{option.Name}' takes no value.");
                }

                options.Add(option.Name, []);
                continue;
            }

            if (inline is null)
            {
                if (index + 1 >= arguments.Length)
                {
                    throw new ToolUsageException($"Option '{option.Name}' needs a value: {option.ValueName}.");
                }

                inline = arguments[++index];
            }

            if (values is null)
            {
                options.Add(option.Name, values = []);
            }

            values.Add(inline.Length > 0 || option.TakesEmpty ? inline : throw new ToolUsageException($"Option '{option.Name}' is given empty: {option.ValueName} names nothing."));
        }

        return new ToolArguments(positionals, options, help);
    }

    /// <summary>The one positional argument the verb takes, named <paramref name="name"/> in a message.</summary>
    /// <exception cref="ToolUsageException">There is none, or more than one.</exception>
    public string Single(string name) => Positionals.Count switch
    {
        1 => Positionals[0],
        0 => throw new ToolUsageException($"Missing argument: {name}."),
        _ => throw new ToolUsageException($"Unexpected argument '{Positionals[1]}': one {name} is expected."),
    };

    /// <summary>The value of <paramref name="option"/>, which the verb requires.</summary>
    /// <exception cref="ToolUsageException">The option was not given.</exception>
    public string Required(ToolOption option) =>
        Value(option.Name) ?? throw new ToolUsageException($"Missing option: {option.Alias ?? option.Name} {option.ValueName}.");

    /// <summary>Whether the option named <paramref name="name"/> was given.</summary>
    public bool Has(string name) => _options.ContainsKey(name);

    /// <summary>The value given to the option named <paramref name="name"/>, or null if it was not given.</summary>
    public string? Value(string name) => _options.TryGetValue(name, out var values) && values.Count > 0 ? values[0] : null;

    /// <summary>
    /// What <paramref name="make"/> gives of the value of <paramref name="option"/>, or of <paramref name="fallback"/> where it was not given:
    /// a type of the library, whose own rule the value is held to.
    /// </summary>
    /// <exception cref="ToolUsageException">The value breaks the rule.</exception>
    public T Made<T>(ToolOption option, string fallback, Func<string, T> make)
    {
        var value = Value(option.Name) ?? fallback;

        try
        {
            return make(value);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new ToolUsageException($"Invalid value '{value.Printable()}' of {option.Name}: {exception.WithoutParameter()}");
        }
    }

    /// <summary>The values given to the option named <paramref name="name"/>, in their order; none if it was not given.</summary>
    public IReadOnlyList<string> Values(string name) => _options.TryGetValue(name, out var values) ? values : [];

    private static ToolOption? Find(IReadOnlyList<ToolOption> accepted, string token)
    {
        foreach (var option in accepted)
        {
            if (option.Matches(token))
            {
                return option;
            }
        }

        return null;
    }
}
