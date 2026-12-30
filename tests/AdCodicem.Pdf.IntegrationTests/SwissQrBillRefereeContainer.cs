using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The container running SwissQRBill, the Java library that reads and checks the text of a Swiss QR code.</summary>
/// <remarks>
/// Its script is run from its source, so that the image is a JDK's. The library is fetched from Maven Central at start-up, alone: what draws its bills is not
/// called, nor are the packages it draws them with. Maven Central refuses an address that asks too often, a shared runner's among them, for some seconds, so that
/// it is asked again until the start's own bound.
/// </remarks>
public sealed class SwissQrBillRefereeContainer(RefereeOutput output) : RefereeContainerBase(output)
{
    /// <summary>The image the container runs, by its digest; Renovate moves it with the workflows that pull it.</summary>
    public const string ImageName = "eclipse-temurin:21-jdk-alpine@sha256:c07bb82e004a166b5d3d63b84ad70e2e822f228505e2e0c0b8dfdc2890d22f13";

    /// <summary>The version of SwissQRBill; Renovate moves it.</summary>
    public const string LibraryVersion = "4.0.0";

    private const string ScriptsMount = "/referee";
    private const string Library = "/tmp/qrbill-generator.jar";
    private const string Source =
        $"https://repo1.maven.org/maven2/net/codecrete/qrbill/qrbill-generator/{LibraryVersion}/qrbill-generator-{LibraryVersion}.jar";

    /// <inheritdoc />
    protected override string Name => "SwissQRBill";

    /// <inheritdoc />
    protected override string Image => ImageName;

    /// <inheritdoc />
    protected override string[] VersionCommand => ["/bin/sh", "-c", $"echo qrbill-generator {LibraryVersion}; java --version"];

    /// <summary>Runs the referee script on a file of texts and returns its exit code and both output streams.</summary>
    /// <param name="path">The file, in the output directory.</param>
    public Task<(long? ExitCode, string Stdout, string Stderr)> RunScriptAsync(string path) =>
        RunAsync(["java", "-cp", Library, $"{ScriptsMount}/SwissQrBillReferee.java", Map(path)]);

    /// <inheritdoc />
    protected override ContainerBuilder Configure(ContainerBuilder builder) => builder
        .WithBindMount(Path.Combine(AppContext.BaseDirectory, "Referees", "swissqrbill"), ScriptsMount, AccessMode.ReadOnly)
        .WithEntrypoint("/bin/sh", "-c")
        .WithCommand($"until wget -q -O {Library} {Source}; do sleep 5; done; touch /ready && sleep infinity")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(["test", "-f", "/ready"], wait => wait.WithTimeout(StartTimeout)));
}
