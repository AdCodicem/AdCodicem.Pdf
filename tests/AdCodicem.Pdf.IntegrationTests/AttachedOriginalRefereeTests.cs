using System.Globalization;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's tenth slice held to poppler: <c>pdfdetach</c> lists the original attached to each signed part of a merged volume
/// (<see cref="SignedVolume"/>) and takes it out byte for byte the part's source file — what pyHanko validates as intact
/// (<see cref="SignedPartRefereeTests"/>) —, and <c>pdfsig</c> finds every signature field of the volume unsigned.
/// </summary>
[Collection(RefereeCollection.Name)]
public class AttachedOriginalRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task Pdfdetach_takes_out_each_original_as_its_source_file()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = referee.Map(SignedVolume.Write(output, "signed-volume-detached.pdf"));

        var (exitCode, stdout, stderr) = await referee.RunAsync("pdfdetach", "-list", "-enc", "UTF-8", volume);
        exitCode.Should().Be(0, stderr);

        // "N embedded files", then "1: name" and so on, in the name tree's order.
        var listed = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var signed = SignedVolume.Signed.ToArray();
        listed[0].Should().Be(string.Create(CultureInfo.InvariantCulture, $"{signed.Length} embedded files"));
        listed.Skip(1).Select(line => line[(line.IndexOf(": ", StringComparison.Ordinal) + 2)..])
            .Should().BeEquivalentTo(signed.Select(Path.GetFileName));

        for (var number = 1; number < listed.Length; number++)
        {
            var name = listed[number][(listed[number].IndexOf(": ", StringComparison.Ordinal) + 2)..];
            var source = signed.Single(file => Path.GetFileName(file) == name);
            var taken = referee.Map(output.PathOf(string.Create(CultureInfo.InvariantCulture, $"signed-volume-detached-{number}.pdf")));

            (exitCode, _, stderr) = await referee.RunAsync("pdfdetach", "-save", number.ToString(CultureInfo.InvariantCulture), "-o", taken, volume);
            exitCode.Should().Be(0, stderr);
            (exitCode, _, stderr) = await referee.RunAsync("cmp", taken, RefereeContainer.PathInContainer(source));
            exitCode.Should().Be(0, $"pdfdetach takes out {source} as it is: {stderr}");
        }
    }

    [Fact]
    public async Task Pdfsig_finds_every_signature_field_of_a_merged_volume_unsigned()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = referee.Map(SignedVolume.Write(output, "signed-volume-pdfsig.pdf"));

        var (_, stdout, stderr) = await referee.RunAsync("pdfsig", "-nssdir", RefereeContainer.NssDatabase, "-nocert", volume);

        // Every signature field is carried without its value: pdfsig lists the eight, each unsigned, and validates none.
        var answer = $"{stdout}{stderr}";
        answer.Split("Signature #").Length.Should().Be(9, answer);
        answer.Split("The signature form field is not signed.").Length.Should().Be(9, answer);
        answer.Should().NotContain("Signature Validation");
    }
}
