using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The container holding the Python referees: pikepdf and pyHanko.</summary>
/// <remarks>
/// Python comes from Alpine 3.21's packages, and the referees from PyPI into a virtual environment, every package —
/// pikepdf, pyHanko and what they depend on — at the exact version <c>Referees/requirements.txt</c> pins, as built
/// wheels only: nothing is compiled at start-up, and nothing floats. The scripts the helpers run,
/// <c>Referees/*.py</c>, are mounted read-only at <see cref="ScriptsMount"/>. pyHanko reads a named time zone when it
/// loads, which wants Alpine's <c>tzdata</c>; <c>TZ</c> is set to UTC so no answer depends on the machine's zone.
/// </remarks>
public sealed class PythonRefereeContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>Where the referee scripts are mounted, read-only.</summary>
    public const string ScriptsMount = "/referee";

    /// <summary>The interpreter of the virtual environment the referees are installed in.</summary>
    public const string Python = "/venv/bin/python";

    /// <inheritdoc />
    protected override string Name => "Python";

    /// <summary>The image the container runs: the packages it installs follow its stable branch.</summary>
    public const string ImageName = "alpine:3.21";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand =>
        [Python, "-I", "-c", "import importlib.metadata as m, sys; print(sys.version.split()[0]); [print(p, m.version(p)) for p in ('pikepdf', 'pyHanko')]"];

    /// <summary>Runs one of the referee scripts and returns its exit code and both output streams.</summary>
    /// <param name="script">The script's file name under <c>Referees/</c>.</param>
    /// <param name="arguments">Its arguments, paths already mapped into the container.</param>
    public Task<(long? ExitCode, string Stdout, string Stderr)> RunScriptAsync(string script, params string[] arguments) =>
        RunAsync([Python, "-I", "-W", "ignore", $"{ScriptsMount}/{script}", .. arguments]);

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithBindMount(Path.Combine(AppContext.BaseDirectory, "Referees"), ScriptsMount, AccessMode.ReadOnly)
        .WithEnvironment("TZ", "UTC")
        .WithEnvironment("PIP_DISABLE_PIP_VERSION_CHECK", "1")
        .WithEntrypoint("/bin/sh", "-c")
        .WithCommand(
            "apk add --no-cache python3 tzdata >/dev/null 2>&1 && python3 -m venv /venv && " +
            $"/venv/bin/pip install --quiet --no-cache-dir --no-deps --only-binary=:all: -r {ScriptsMount}/requirements.txt && " +
            "touch /ready && sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["test", "-f", "/ready"], wait => wait.WithTimeout(StartTimeout)));
}

/// <summary>Shares one Python referee container across the integration suite.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit collection definitions are named after the collection they define.")]
[CollectionDefinition(Name)]
public sealed class PythonRefereeCollection : ICollectionFixture<PythonRefereeContainer>
{
    public const string Name = "python-referee";
}
