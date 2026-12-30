using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The container holding the barcode decoders, zxing-cpp, zbar and libdmtx's dmtxread, and what renders the pages they read: poppler and MuPDF.</summary>
/// <remarks>
/// zxing-cpp is published for glibc alone, which Alpine, the other referees' image, has not: this one is Debian's stable release, with Python. The
/// tools are installed at start-up from Debian's packages, and the Python packages at the exact versions
/// <c>Referees/barcodes/requirements.txt</c> pins, as built wheels only.
/// </remarks>
public sealed class BarcodeRefereeContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>Where the script is mounted, read-only.</summary>
    public const string ScriptsMount = "/referee";

    /// <summary>The image the container runs, by its digest; Renovate moves it with the workflows that pull it.</summary>
    public const string ImageName = "python:3.13-slim-trixie@sha256:8ecf205d1da0963036b80808e1d91b2a92c6eb305ecf9e663b5b4934e33d0f1f";

    /// <inheritdoc />
    protected override string Name => "barcode";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand =>
        ["/bin/sh", "-c", "pip list --format=freeze --disable-pip-version-check | grep -v '^pip='; echo zbar $(zbarimg --version); dmtxread --version; pdftoppm -v 2>&1 | head -1; mutool -v 2>&1"];

    /// <summary>Runs the referee script and returns its exit code and both output streams.</summary>
    /// <param name="arguments">Its arguments, paths already mapped into the container.</param>
    public Task<(long? ExitCode, string Stdout, string Stderr)> RunScriptAsync(params string[] arguments) =>
        RunAsync(["python3", "-I", $"{ScriptsMount}/barcode_referee.py", .. arguments]);

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithBindMount(Path.Combine(AppContext.BaseDirectory, "Referees", "barcodes"), ScriptsMount, AccessMode.ReadOnly)
        .WithEnvironment("TZ", "UTC")
        .WithEnvironment("PIP_DISABLE_PIP_VERSION_CHECK", "1")
        .WithEntrypoint("/bin/sh", "-c")
        .WithCommand(
            "apt-get update >/dev/null 2>&1 && " +
            "apt-get install -y --no-install-recommends poppler-utils mupdf-tools zbar-tools dmtx-utils >/dev/null 2>&1 && " +
            $"pip install --quiet --root-user-action=ignore --no-cache-dir --no-deps --only-binary=:all: -r {ScriptsMount}/requirements.txt && " +
            "touch /ready && sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["test", "-f", "/ready"], wait => wait.WithTimeout(StartTimeout)));
}
