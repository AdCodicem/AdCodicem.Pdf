using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The container holding GS1's Barcode Syntax Engine, the referee of GS1 data.</summary>
/// <remarks>
/// Node comes from Alpine 3.21's packages, and <c>gs1encoder</c>, the engine in WebAssembly as GS1 publishes it, from npm at the exact version
/// <c>Referees/gs1/package.json</c> pins, as <c>package-lock.json</c> locks it, without install scripts. It has GS1's dictionary in it, of the day it
/// was released, which is not the one ours is made from.
/// </remarks>
public sealed class Gs1RefereeContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>Where the pinned package and the referee script are mounted, read-only.</summary>
    public const string ScriptsMount = "/referee";

    /// <summary>Where the package is installed and the script copied.</summary>
    public const string Home = "/gs1";

    /// <summary>The image the container runs: the packages it installs follow its stable branch.</summary>
    public const string ImageName = "alpine:3.21";

    /// <inheritdoc />
    protected override string Name => "GS1";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand =>
        ["/bin/sh", "-c", $"node --version; sed -n 's/^  \"version\": \"\\(.*\\)\",/gs1encoder \\1/p' {Home}/node_modules/gs1encoder/package.json"];

    /// <summary>Runs the referee script and returns its exit code and both output streams.</summary>
    /// <param name="arguments">Its arguments.</param>
    public Task<(long? ExitCode, string Stdout, string Stderr)> RunScriptAsync(params string[] arguments) =>
        RunAsync(["node", $"{Home}/gs1_referee.mjs", .. arguments]);

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithBindMount(Path.Combine(AppContext.BaseDirectory, "Referees", "gs1"), ScriptsMount, AccessMode.ReadOnly)
        .WithEnvironment("TZ", "UTC")
        .WithEnvironment("NPM_CONFIG_UPDATE_NOTIFIER", "false")
        .WithEntrypoint("/bin/sh", "-c")
        .WithCommand(
            $"apk add --no-cache nodejs npm >/dev/null 2>&1 && mkdir -p {Home} && " +
            $"cp {ScriptsMount}/package.json {ScriptsMount}/package-lock.json {ScriptsMount}/gs1_referee.mjs {Home}/ && " +
            $"cd {Home} && npm ci --ignore-scripts --no-audit --no-fund --loglevel=error >/dev/null && " +
            "touch /ready && sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["test", "-f", "/ready"], wait => wait.WithTimeout(StartTimeout)));
}
