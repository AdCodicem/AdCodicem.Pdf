namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds the jobs that run the referees — CI's integration job and the nightly remote corpus — to the images
/// the referee containers run: each job pulls each image, bounded in time, before the tests start, so a slow registry
/// fails that step rather than a container's start-up.</summary>
public class RefereeImagesTests
{
    public static TheoryData<string, string> Pulls
    {
        get
        {
            // The command-line, Python, pdf.js, GS1 and WeasyPrint containers share their image: the set holds it once.
            var data = new TheoryData<string, string>();
            var images = new SortedSet<string>(StringComparer.Ordinal)
            {
                RefereeContainer.ImageName, PythonRefereeContainer.ImageName, PdfJsRefereeContainer.ImageName, VeraPdfContainer.ImageName,
                BarcodeRefereeContainer.ImageName, Gs1RefereeContainer.ImageName, SwissQrBillRefereeContainer.ImageName,
                ChromiumRefereeContainer.ImageName, WeasyPrintRefereeContainer.ImageName,
            };

            foreach (var workflow in (string[])["ci.yml", "remote-corpus.yml"])
            {
                foreach (var image in images)
                {
                    data.Add(workflow, image);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Pulls))]
    public void Every_job_running_the_referees_pulls_their_images_first(string workflow, string image)
    {
        var text = File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", ".github", "workflows", workflow));

        text.Should().Contain($"docker pull {image}", $"{workflow} runs the referees and pulls each image before the tests");
    }
}
