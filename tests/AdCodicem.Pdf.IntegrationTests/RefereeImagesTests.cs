namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds the integration job to the images the referee containers run: it pulls each one, bounded in time,
/// before the tests start, so a slow registry fails that step rather than a container's start-up.</summary>
public class RefereeImagesTests
{
    public static TheoryData<string> Images => [RefereeContainer.ImageName, PythonRefereeContainer.ImageName, VeraPdfContainer.ImageName];

    [Theory]
    [MemberData(nameof(Images))]
    public void The_integration_job_pulls_the_image_a_referee_runs(string image)
    {
        var workflow = File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", ".github", "workflows", "ci.yml"));

        workflow.Should().Contain($"docker pull {image}", "the integration job pulls every referee image before the tests");
    }
}
