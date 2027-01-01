using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The container holding Chromium, the referee of the HTML engine: what it selects, computes and lays out.</summary>
/// <remarks>
/// The browser is the one of Playwright's own image, and what drives it comes from PyPI at the exact versions
/// <c>Referees/chromium/requirements.txt</c> pins, as built wheels only. Playwright 1.63 brings Chromium 159. The script,
/// <c>Referees/chromium/chromium_referee.py</c>, is mounted read-only at <see cref="ScriptsMount"/>.
/// </remarks>
public sealed class ChromiumRefereeContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>Where the script and its pins are mounted, read-only.</summary>
    public const string ScriptsMount = "/referee";

    /// <summary>The interpreter of the virtual environment Playwright is installed in.</summary>
    public const string Python = "/venv/bin/python";

    /// <summary>The image the container runs: Playwright's version is the one of <c>requirements.txt</c>.</summary>
    public const string ImageName = "mcr.microsoft.com/playwright/python:v1.66.1-noble@sha256:1d5f6a9023d01cfbde83df74ac04bd7993bdde2ca3533ae78d1d06db8a2bc9f2";

    /// <inheritdoc />
    protected override string Name => "Chromium";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand =>
        [Python, "-I", "-c", "from playwright.sync_api import sync_playwright as s; p = s().start(); b = p.chromium.launch(); print('Chromium', b.version); b.close(); p.stop()"];

    /// <summary>Runs the referee script's command over a file of questions.</summary>
    /// <param name="command">The script's command: <c>select</c> or <c>compute</c>.</param>
    /// <param name="questions">The file, mapped.</param>
    public Task<(long? ExitCode, string Stdout, string Stderr)> RunScriptAsync(string command, string questions) =>
        RunAsync(Python, "-I", $"{ScriptsMount}/chromium_referee.py", command, questions);

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithBindMount(Path.Combine(AppContext.BaseDirectory, "Referees", "chromium"), ScriptsMount, AccessMode.ReadOnly)
        .WithEnvironment("TZ", "UTC")
        .WithEnvironment("PIP_DISABLE_PIP_VERSION_CHECK", "1")
        .WithEntrypoint("/bin/sh", "-c")

        // The image has pip, and not what puts one in a virtual environment.
        .WithCommand(
            "python3 -m venv --without-pip /venv && " +
            $"python3 -m pip --python {Python} install --quiet --no-cache-dir --no-deps --only-binary=:all: -r {ScriptsMount}/requirements.txt && " +
            "touch /ready && sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["test", "-f", "/ready"], wait => wait.WithTimeout(StartTimeout)));
}
