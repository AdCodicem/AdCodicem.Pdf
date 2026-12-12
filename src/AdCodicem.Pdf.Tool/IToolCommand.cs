namespace AdCodicem.Pdf.Cli;

/// <summary>One verb of <c>adpdf</c>.</summary>
internal interface IToolCommand
{
    /// <summary>The verb, as typed: <c>info</c>.</summary>
    string Name { get; }

    /// <summary>One line for the list of verbs.</summary>
    string Summary { get; }

    /// <summary>The verb's synopsis, without the options: <c>info FILE</c>.</summary>
    string Synopsis { get; }

    /// <summary>The options the verb accepts.</summary>
    IReadOnlyList<ToolOption> Options { get; }

    /// <summary>Runs the verb.</summary>
    /// <exception cref="ToolUsageException">The arguments do not fit the verb.</exception>
    /// <exception cref="ToolInputException">The input cannot be read.</exception>
    ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken);
}
