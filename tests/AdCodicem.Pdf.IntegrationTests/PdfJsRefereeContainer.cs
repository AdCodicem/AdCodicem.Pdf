using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The container holding pdf.js, the referee for what a viewer shows: layers, page labels, destinations.</summary>
/// <remarks>
/// Node comes from Alpine 3.21's packages, and <c>pdfjs-dist</c> from npm at the exact version
/// <c>Referees/pdfjs/package.json</c> pins, every file as <c>package-lock.json</c> locks it: <c>npm ci</c> installs nothing
/// the lock does not name, runs no install script, and leaves out the optional canvas binding, which only rendering wants.
/// The script the helper runs, <c>Referees/pdfjs/pdfjs_referee.mjs</c>, is mounted read-only at <see cref="ScriptsMount"/>
/// and copied beside the installed package at start-up, where Node resolves its import.
/// </remarks>
public sealed class PdfJsRefereeContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>Where the pinned package and the referee script are mounted, read-only.</summary>
    public const string ScriptsMount = "/referee";

    /// <summary>Where the package is installed and the script copied.</summary>
    public const string Home = "/pdfjs";

    /// <summary>The image the container runs: the packages it installs follow its stable branch.</summary>
    public const string ImageName = "alpine:3.21";

    /// <inheritdoc />
    protected override string Name => "pdf.js";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand =>
        ["/bin/sh", "-c", $"node --version; node -p \"'pdfjs-dist ' + require('{Home}/node_modules/pdfjs-dist/package.json').version\""];

    /// <summary>Runs the referee script's command over documents, paths already mapped into the container.</summary>
    /// <param name="command">The script's command: <c>optional-content</c>, <c>pagelabels</c>.</param>
    /// <param name="arguments">The documents, mapped.</param>
    public Task<(long? ExitCode, string Stdout, string Stderr)> RunScriptAsync(string command, params string[] arguments) =>
        RunAsync(["node", $"{Home}/pdfjs_referee.mjs", command, .. arguments]);

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithBindMount(Path.Combine(AppContext.BaseDirectory, "Referees", "pdfjs"), ScriptsMount, AccessMode.ReadOnly)
        .WithEnvironment("TZ", "UTC")
        .WithEnvironment("NPM_CONFIG_UPDATE_NOTIFIER", "false")
        .WithEntrypoint("/bin/sh", "-c")
        .WithCommand(
            $"apk add --no-cache nodejs npm >/dev/null 2>&1 && mkdir -p {Home} && " +
            $"cp {ScriptsMount}/package.json {ScriptsMount}/package-lock.json {ScriptsMount}/pdfjs_referee.mjs {Home}/ && " +
            $"cd {Home} && npm ci --ignore-scripts --omit=optional --no-audit --no-fund --loglevel=error >/dev/null && " +
            "touch /ready && sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["test", "-f", "/ready"], wait => wait.WithTimeout(StartTimeout)));
}
