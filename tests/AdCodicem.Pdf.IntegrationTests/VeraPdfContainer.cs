using DotNet.Testcontainers.Builders;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The container running veraPDF, the PDF/A referee.</summary>
/// <remarks>
/// The veraPDF consortium's own image, pinned by digest: the tag says which release, the digest that the bytes are the
/// ones the corpus was checked with. Its entry point is replaced by a wait, and each check runs <c>verapdf</c> in it, as
/// the image's unprivileged user — which is why the output directory is readable by everyone (<see cref="RefereeOutput"/>).
/// </remarks>
public sealed class VeraPdfContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>The veraPDF command-line launcher inside the image.</summary>
    public const string VeraPdf = "/opt/verapdf/verapdf";

    /// <inheritdoc />
    protected override string Name => "veraPDF";

    /// <summary>The image the container runs, by tag and digest.</summary>
    public const string ImageName = "verapdf/cli:v1.30.4@sha256:33c75662a7e35b4984b1debb67b6be92aaa7831137d3b78f555f67662f8e2733";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand => [VeraPdf, "--version"];

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithEntrypoint("/bin/sh", "-c")
        .WithCommand("sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted([VeraPdf, "--version"], wait => wait.WithTimeout(StartTimeout)));
}

/// <summary>Shares one veraPDF container across the integration suite.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit collection definitions are named after the collection they define.")]
[CollectionDefinition(Name)]
public sealed class VeraPdfCollection : ICollectionFixture<VeraPdfContainer>
{
    public const string Name = "verapdf-referee";
}
