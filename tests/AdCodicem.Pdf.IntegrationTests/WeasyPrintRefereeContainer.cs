using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The container holding WeasyPrint, the referee of what no browser does of paged media: running elements, named strings, groups of pages.</summary>
/// <remarks>
/// Python and Pango, which WeasyPrint sets text with, come from Alpine 3.21's packages, and WeasyPrint from PyPI, with what it depends on, at the exact versions
/// <c>Referees/weasyprint/requirements.txt</c> pins, as built wheels only. The fonts are those of <c>tests/fonts</c> and no other, as in the corpus.
/// </remarks>
public sealed class WeasyPrintRefereeContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>Where the script and its pins are mounted, read-only.</summary>
    public const string ScriptsMount = "/referee";

    /// <summary>The interpreter of the virtual environment WeasyPrint is installed in.</summary>
    public const string Python = "/venv/bin/python";

    /// <summary>The image the container runs: the packages it installs follow its stable branch.</summary>
    public const string ImageName = "alpine:3.21";

    /// <inheritdoc />
    protected override string Name => "WeasyPrint";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand => [Python, "-I", "-m", "weasyprint", "--info"];

    /// <summary>Runs the referee script's command over a file of questions.</summary>
    /// <param name="command">The script's command: <c>margins</c>.</param>
    /// <param name="questions">The file, mapped.</param>
    public Task<(long? ExitCode, string Stdout, string Stderr)> RunScriptAsync(string command, string questions) =>
        RunAsync(Python, "-I", $"{ScriptsMount}/weasyprint_referee.py", command, questions);

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithBindMount(Path.Combine(AppContext.BaseDirectory, "Referees", "weasyprint"), ScriptsMount, AccessMode.ReadOnly)
        .WithBindMount(Path.GetFullPath(Path.Combine(Corpus.Root, "..", "fonts")), "/usr/share/fonts/tests", AccessMode.ReadOnly)
        .WithEnvironment("TZ", "UTC")
        .WithEnvironment("PIP_DISABLE_PIP_VERSION_CHECK", "1")
        .WithEntrypoint("/bin/sh", "-c")
        .WithCommand(
            "apk add --no-cache python3 pango poppler-utils >/dev/null 2>&1 && python3 -m venv /venv && " +
            $"/venv/bin/pip install --quiet --no-cache-dir --no-deps --only-binary=:all: -r {ScriptsMount}/requirements.txt && " +
            "touch /ready && sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["test", "-f", "/ready"], wait => wait.WithTimeout(StartTimeout)));
}
