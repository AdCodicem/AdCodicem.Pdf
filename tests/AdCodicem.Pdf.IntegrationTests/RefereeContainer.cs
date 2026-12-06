using DotNet.Testcontainers.Builders;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The container holding the command-line referees: qpdf, poppler (<c>pdfinfo</c>, <c>pdftotext</c>, <c>pdffonts</c>,
/// <c>pdfsig</c>) and MuPDF's <c>mutool</c>.
/// </summary>
/// <remarks>
/// The tools are installed at start-up from Alpine 3.21's packages rather than baked into an image, so the corpus needs
/// no registry of our own; a stable Alpine branch takes security fixes only, and the versions that answer are printed
/// once the container is ready. <c>pdfsig</c> checks signatures with NSS, which wants a certificate database: an empty
/// one is made at start-up, since no test asks it to trust anyone (<see cref="NssDatabase"/>).
/// </remarks>
public sealed class RefereeContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>The empty NSS database <c>pdfsig</c> is pointed at.</summary>
    public const string NssDatabase = "sql:/nssdb";

    /// <inheritdoc />
    protected override string Name => "command-line";

    /// <summary>The image the container runs: the packages it installs follow its stable branch.</summary>
    public const string ImageName = "alpine:3.21";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand =>
        ["/bin/sh", "-c", "qpdf --version | head -1; pdfinfo -v 2>&1 | head -1; pdfsig -v 2>&1 | head -1; mutool -v 2>&1 | head -1"];

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithEntrypoint("/bin/sh", "-c")
        .WithCommand(
            "apk add --no-cache qpdf poppler-utils mupdf-tools nss-tools >/dev/null 2>&1 && " +
            "mkdir -p /nssdb && certutil -N --empty-password -d sql:/nssdb && touch /ready && sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["test", "-f", "/ready"], wait => wait.WithTimeout(StartTimeout)));
}

/// <summary>Shares one command-line referee container across the whole integration suite.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit collection definitions are named after the collection they define.")]
[CollectionDefinition(Name)]
public sealed class RefereeCollection : ICollectionFixture<RefereeContainer>
{
    public const string Name = "referee";
}
