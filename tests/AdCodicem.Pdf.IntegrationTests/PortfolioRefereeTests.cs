using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M07's twelfth slice held to qpdf and poppler: the volume the corpus's committed portfolio unpacks into is sound, has the
/// pages of its PDF members, and holds its other members byte for byte as poppler takes them out of the portfolio.
/// </summary>
[Collection(RefereeCollection.Name)]
public partial class PortfolioRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task Qpdf_finds_the_volume_of_a_portfolio_sound_and_counts_its_pages()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (path, pages) = UnpackedVolume.Write(output, "portfolio-volume-qpdf.pdf");
        var volume = referee.Map(path);

        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", volume);
        exitCode.Should().Be(0, $"{stdout}{stderr}");
        (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--show-npages", volume);

        exitCode.Should().Be(0, stderr);
        stdout.Trim().Should().Be(pages.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Pdfdetach_takes_each_file_kept_out_of_the_volume_as_out_of_the_portfolio()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = referee.Map(UnpackedVolume.Write(output, "portfolio-volume-detached.pdf").Path);
        var portfolio = referee.Map(UnpackedVolume.Portfolio);
        var kept = await ListAsync(volume);
        var members = await ListAsync(portfolio);

        kept.Should().HaveCount(2);

        for (var i = 0; i < kept.Count; i++)
        {
            var member = members.FindIndex(name => name == kept[i]);
            member.Should().BeGreaterThanOrEqualTo(0, $"{kept[i]} is a member of the portfolio");
            var fromVolume = await SaveAsync(volume, i, string.Create(CultureInfo.InvariantCulture, $"portfolio-volume-{i}"));
            var fromPortfolio = await SaveAsync(portfolio, member, string.Create(CultureInfo.InvariantCulture, $"portfolio-member-{i}"));
            var (exitCode, _, stderr) = await referee.RunAsync("cmp", fromVolume, fromPortfolio);
            exitCode.Should().Be(0, $"{kept[i]}: {stderr}");
        }
    }

    [Fact]
    public async Task Pdfimages_takes_a_photograph_made_a_page_out_of_the_volume_as_it_was_in_the_portfolio()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (path, pages) = UnpackedVolume.Write(output, "portfolio-volume-images.pdf", PdfUnpackOptions.CreateBuilder().MakeImagePages().Build());
        var volume = referee.Map(path);
        var portfolio = referee.Map(UnpackedVolume.Portfolio);

        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", volume);
        exitCode.Should().Be(0, $"{stdout}{stderr}");
        (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--show-npages", volume);
        exitCode.Should().Be(0, stderr);
        stdout.Trim().Should().Be(pages.ToString(CultureInfo.InvariantCulture));

        (await ListAsync(volume)).Should().ContainSingle().Which.Should().EndWith(".csv");
        var photograph = await SaveAsync(portfolio, (await ListAsync(portfolio)).FindIndex(name => name.EndsWith(".jpg", StringComparison.Ordinal)), "portfolio-photograph");

        // The images of the other members are listed beside it: one of them is the file's own bytes.
        (exitCode, _, stderr) = await referee.RunAsync("pdfimages", "-all", volume, $"{RefereeOutput.MountPoint}/portfolio-image");
        exitCode.Should().Be(0, stderr);
        var expected = await File.ReadAllBytesAsync(output.PathOf("portfolio-photograph"), TestContext.Current.CancellationToken);
        Directory.GetFiles(Path.GetDirectoryName(path)!, "portfolio-image-*.jpg").Any(image => File.ReadAllBytes(image).AsSpan().SequenceEqual(expected))
            .Should().BeTrue($"{photograph} is carried as it is");
    }

    /// <summary>The folder's number a portfolio puts before a member's name in the keys of its files, which a listing can give.</summary>
    [GeneratedRegex(@"^<\d+>")]
    private static partial Regex FolderPrefix();

    private async Task<List<string>> ListAsync(string file)
    {
        var (exitCode, stdout, stderr) = await referee.RunAsync("pdfdetach", "-list", "-enc", "UTF-8", file);
        exitCode.Should().Be(0, stderr);
        return [.. stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => FolderPrefix().Replace(line[(line.IndexOf(": ", StringComparison.Ordinal) + 2)..].Trim(), string.Empty))];
    }

    private async Task<string> SaveAsync(string file, int index, string name)
    {
        var taken = referee.Map(output.PathOf(name));
        var (exitCode, _, stderr) = await referee.RunAsync("pdfdetach", "-save", (index + 1).ToString(CultureInfo.InvariantCulture), "-o", taken, file);
        exitCode.Should().Be(0, stderr);
        return taken;
    }
}
