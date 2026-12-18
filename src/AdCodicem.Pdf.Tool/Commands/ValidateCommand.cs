using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Cli;

/// <summary><c>adpdf validate FILE</c>: M02's report, as text or as the validation report's JSON.</summary>
internal sealed class ValidateCommand(IDocumentOpener opener) : IToolCommand
{
    private static readonly ToolOption Profile = new("--profile", null, "NAME", "The profile to validate against: structural (the default).");
    private static readonly ToolOption NoContent = new("--no-content", null, null, "Leave out the content rules, which decode the streams: objects are read, nothing more.");

    /// <inheritdoc/>
    public string Name => "validate";

    /// <inheritdoc/>
    public string Summary => "Validate a file's structure and report every finding.";

    /// <inheritdoc/>
    public string Synopsis => "validate FILE";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Profile, NoContent, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var path = arguments.Single("FILE");
        var profile = ProfileOf(arguments.Value(Profile.Name));
        var options = PdfValidatorOptions.Default with { Profile = profile, IncludeContentRules = !arguments.Has(NoContent.Name) };

        using var document = opener.Open(path, allowEncrypted: true, arguments.Has(ToolOption.NoLimits.Name));
        var report = new PdfValidator(options).Validate(document, cancellationToken: cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(report, static (writer, report) => report.WriteJson(writer));
        }
        else
        {
            WriteText(console.Out, report);
        }

        return report.HasErrors ? ToolExitCode.Findings : ToolExitCode.Success;
    }

    private static ValidationProfile ProfileOf(string? name) => name switch
    {
        null => ValidationProfile.Structural,
        _ when string.Equals(name, ValidationProfile.Structural.Name, StringComparison.OrdinalIgnoreCase) => ValidationProfile.Structural,
        _ => throw new ToolUsageException($"Unknown profile '{name}': this version has '{ValidationProfile.Structural.Name}'."),
    };

    private static void WriteText(TextWriter writer, PdfValidationReport report)
    {
        foreach (var finding in report.Findings)
        {
            writer.WriteLine($"{finding.Severity.ToCamelCase(),-12}{finding.RuleId}  {finding.Location}");
            writer.WriteLine($"            {finding.Message.Printable()}");
        }

        if (report.Findings.Count > 0)
        {
            writer.WriteLine();
        }

        writer.WriteLine(report.ToString());
    }
}
