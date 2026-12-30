using System.Collections.Concurrent;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// A container running independent tools our acceptance conditions are checked against, with the corpus mounted
/// read-only and the run's output directory beside it.
/// </summary>
/// <remarks>
/// <para>
/// The corpus promises that our claims are verified by tools we did not write. Running them in a container rather than
/// expecting them on the machine is what makes that promise reproducible: the same versions answer on a developer's
/// laptop and in CI, and nobody has to install anything (ADR 27).
/// </para>
/// <para>
/// Where Docker is not available — a sandbox, a locked-down machine — the tests using a referee skip rather than fail.
/// A skipped integration test is visible in the run; a broken build is noise. Where the run says the referee is
/// required — CI sets <see cref="RequiredVariable"/>, Docker being there —, a container that fails to start fails every
/// test of its collection instead: a skip there would be a failure of the runner passed off as a green run with no
/// comparison made.
/// </para>
/// <para>
/// Each container prints the versions that answer once it is ready (<see cref="Versions"/>), so a run's output says
/// which referee judged it.
/// </para>
/// </remarks>
public abstract class RefereeContainerBase : IAsyncLifetime
{
    /// <summary>Where the corpus is mounted, read-only, inside every referee container.</summary>
    public const string CorpusMount = "/corpus";

    /// <summary>The environment variable that, set to <c>true</c>, makes a referee that cannot start a failure, not a skip.</summary>
    public const string RequiredVariable = "ADCODICEM_REFEREE_REQUIRED";

    /// <summary>How long a container may take to install its tools and answer: a bound, so a hung start fails the run.</summary>
    protected static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);

    /// <summary>How long one command may run: a referee that loops on a writer's output fails its test, not the run.</summary>
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(3);

    /// <summary>When <c>timeout</c> kills a command inside the container, in seconds: before the wait is cancelled.</summary>
    private const string CommandKillSeconds = "170";

    /// <summary>The exit code <c>timeout</c> and the container give from, when the command itself gave none: killed, not found, not started.</summary>
    private const long NotTheCommands = 124;

    private readonly RefereeOutput? _output;

    /// <summary>What the commands that read the corpus alone answered (<see cref="RunAsync"/>).</summary>
    private readonly ConcurrentDictionary<string, (long? ExitCode, string Stdout, string Stderr)> _ofTheCorpus = new(StringComparer.Ordinal);

    private IContainer? _container;

    /// <summary>Initializes a new instance of the <see cref="RefereeContainerBase"/> class.</summary>
    /// <param name="output">The run's output directory, mounted at <see cref="RefereeOutput.MountPoint"/>; null for a
    /// referee that reads the corpus alone.</param>
    protected RefereeContainerBase(RefereeOutput? output) => _output = output;

    /// <summary>Gets the reason the referee is unavailable, or null when it is ready.</summary>
    public string? Unavailable { get; private set; }

    /// <summary>Gets the versions of the tools that answer, as the container printed them once ready.</summary>
    public string Versions { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the run requires the referee (<see cref="RequiredVariable"/>).</summary>
    public static bool IsRequired =>
        string.Equals(Environment.GetEnvironmentVariable(RequiredVariable), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the referee's name, as the run's output names it.</summary>
    protected abstract string Name { get; }

    /// <summary>Gets the image the container runs, pinned.</summary>
    protected abstract string Image { get; }

    /// <summary>Gets the command that prints the versions of the tools that answer.</summary>
    protected abstract string[] VersionCommand { get; }

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        try
        {
            var builder = new ContainerBuilder(Image)
                .WithBindMount(Corpus.Root, CorpusMount, AccessMode.ReadOnly)
                .WithStartupCallback((_, _) => Task.CompletedTask);

            if (_output is not null)
            {
                builder = builder.WithBindMount(_output.Root, RefereeOutput.MountPoint, AccessMode.ReadWrite);
            }

            _container = Configure(builder).Build();
            await _container.StartAsync().ConfigureAwait(false);

            var (exitCode, stdout, stderr) = await RunAsync(VersionCommand).ConfigureAwait(false);
            Versions = $"{stdout}{stderr}".Trim();

            if (exitCode != 0)
            {
                throw new InvalidOperationException($"the {Name} referee started but cannot say its version:\n{Versions}");
            }

            // Written once per run, so the log says which versions judged it.
            await Console.Out.WriteLineAsync($"Referee {Name} ({Image}):\n{Versions}").ConfigureAwait(false);
        }
        catch (Exception exception) when (!IsRequired)
        {
            Unavailable = $"the {Name} referee container could not start: {exception.Message}";

            if (_container is not null)
            {
                await _container.DisposeAsync().ConfigureAwait(false);
                _container = null;
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Runs a command inside the container and returns its exit code and both output streams.</summary>
    /// <remarks>
    /// The streams are kept apart because a referee answers on one and complains on the other: qpdf prints a
    /// page count on standard output and its warnings about the same file on standard error. A command is cancelled
    /// after <see cref="CommandTimeout"/>, or with the test. What it says of the corpus alone is kept, the corpus being mounted
    /// read-only: five tests ask qpdf the same of each document as it came, which took a third of a run over the remote corpus.
    /// </remarks>
    public async Task<(long? ExitCode, string Stdout, string Stderr)> RunAsync(params string[] command)
    {
        if (_container is null)
        {
            throw new InvalidOperationException(Unavailable ?? "The referee container is not running.");
        }

        var ofTheCorpus = command.Any(static argument => argument.StartsWith($"{CorpusMount}/", StringComparison.Ordinal))
            && !command.Any(static argument => argument.Contains(RefereeOutput.MountPoint, StringComparison.Ordinal));
        var asked = string.Join('\0', command);

        if (ofTheCorpus && _ofTheCorpus.TryGetValue(asked, out var said))
        {
            return said;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(CommandTimeout);
        // The wait is cancelled at the bound, and the command itself killed a little before it, inside the container:
        // a cancelled wait alone would leave a looping tool running there for the rest of the run.
        string[] bounded = ["timeout", "-s", "KILL", CommandKillSeconds, .. command];
        var result = await _container.ExecAsync(bounded, timeout.Token).ConfigureAwait(false);
        said = (result.ExitCode, result.Stdout, result.Stderr);

        if (ofTheCorpus && result.ExitCode < NotTheCommands)
        {
            _ofTheCorpus[asked] = said;
        }

        return said;
    }

    /// <summary>Maps a corpus-relative path to its path inside the container.</summary>
    public static string PathInContainer(string corpusRelativePath) =>
        $"{CorpusMount}/{corpusRelativePath}";

    /// <summary>Maps a document's path to its path inside the container.</summary>
    /// <param name="path">A corpus-relative path, as the manifest names a document, or the absolute path of a file of
    /// the output directory, as <see cref="RefereeOutput.PathOf"/> gives it.</param>
    /// <exception cref="ArgumentException">The path is absolute and outside the output directory: no container sees it.</exception>
    public string Map(string path)
    {
        if (!Path.IsPathRooted(path))
        {
            return PathInContainer(path.Replace('\\', '/'));
        }

        var full = Path.GetFullPath(path);

        if (_output is not null && Path.GetDirectoryName(full) == _output.Root)
        {
            return $"{RefereeOutput.MountPoint}/{Path.GetFileName(full)}";
        }

        var corpus = Path.GetFullPath(Corpus.Root) + Path.DirectorySeparatorChar;

        if (full.StartsWith(corpus, StringComparison.Ordinal))
        {
            return PathInContainer(full[corpus.Length..].Replace('\\', '/'));
        }

        throw new ArgumentException($"'{path}' is neither in the corpus nor in the output directory the {Name} referee reads.", nameof(path));
    }

    /// <summary>Adds what the referee needs to the builder: its entry point, its installation, its wait strategy.</summary>
    protected abstract ContainerBuilder Configure(ContainerBuilder builder);
}
