using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds <c>renovate.json</c>'s regex managers to each place an image pinned by digest is written, so that Renovate
/// proposes its tag and digest in all of them at once, as <see cref="RefereeImagesTests"/> requires (ADR 55).</summary>
public partial class RenovateTests
{
    private static readonly string RepositoryRoot = Path.GetFullPath(Path.Combine(Corpus.Root, "..", ".."));

    /// <summary>Each image, and the files that write it, relative to the repository's root as Renovate matches them.</summary>
    public static TheoryData<string, string> Places => new()
    {
        { VeraPdfContainer.ImageName, "tests/AdCodicem.Pdf.IntegrationTests/VeraPdfContainer.cs" },
        { VeraPdfContainer.ImageName, ".github/workflows/ci.yml" },
        { VeraPdfContainer.ImageName, ".github/workflows/remote-corpus.yml" },
        { BarcodeRefereeContainer.ImageName, "tests/AdCodicem.Pdf.IntegrationTests/BarcodeRefereeContainer.cs" },
        { BarcodeRefereeContainer.ImageName, ".github/workflows/ci.yml" },
        { BarcodeRefereeContainer.ImageName, ".github/workflows/remote-corpus.yml" },
        { SwissQrBillRefereeContainer.ImageName, "tests/AdCodicem.Pdf.IntegrationTests/SwissQrBillRefereeContainer.cs" },
        { SwissQrBillRefereeContainer.ImageName, ".github/workflows/ci.yml" },
        { SwissQrBillRefereeContainer.ImageName, ".github/workflows/remote-corpus.yml" },
        { ChromiumRefereeContainer.ImageName, "tests/AdCodicem.Pdf.IntegrationTests/ChromiumRefereeContainer.cs" },
        { ChromiumRefereeContainer.ImageName, ".github/workflows/ci.yml" },
        { ChromiumRefereeContainer.ImageName, ".github/workflows/remote-corpus.yml" },
    };

    [Theory]
    [MemberData(nameof(Places))]
    public void Renovate_reads_an_image_s_tag_and_digest_wherever_it_is_written(string name, string place)
    {
        var image = ImageParts().Match(name);
        var manager = Manager(image.Groups["name"].Value);
        var text = File.ReadAllText(Path.Combine(RepositoryRoot, place));

        image.Success.Should().BeTrue($"{name} is written as a name, a tag and a digest");
        manager.FilePatterns.Should().Contain(pattern => pattern.IsMatch(place), $"a file pattern of the manager matches {place}");

        var written = Regex.Count(text, $"(?<![\\w./-]){Regex.Escape(image.Groups["name"].Value)}:[^\\s\"]+");
        var matches = manager.MatchStrings.SelectMany(pattern => pattern.Matches(text)).ToList();

        written.Should().BePositive($"{place} writes the image");
        matches.Should().HaveCount(written, $"the manager reads every reference to the image {place} writes");
        matches.Should().AllSatisfy(match =>
        {
            match.Groups["depName"].Value.Should().Be(image.Groups["name"].Value);
            match.Groups["currentValue"].Value.Should().Be(image.Groups["tag"].Value);
            match.Groups["currentDigest"].Value.Should().Be(image.Groups["digest"].Value);
        });
    }

    // config:recommended, which the shared preset extends, ignores every file under tests/ unless the repository says what it ignores.
    [Theory]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/VeraPdfContainer.cs")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/BarcodeRefereeContainer.cs")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/SwissQrBillRefereeContainer.cs")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/ChromiumRefereeContainer.cs")]
    [InlineData(".github/workflows/ci.yml")]
    [InlineData(".github/workflows/remote-corpus.yml")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/Referees/requirements.txt")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/Referees/barcodes/requirements.txt")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/Referees/chromium/requirements.txt")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/Referees/weasyprint/requirements.txt")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/Referees/pdfjs/package.json")]
    [InlineData("tests/AdCodicem.Pdf.IntegrationTests/Referees/gs1/package.json")]
    public void Renovate_ignores_no_file_that_pins_a_referee(string place)
    {
        using var configuration = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "renovate.json")));

        configuration.RootElement.TryGetProperty("ignorePaths", out var ignored).Should().BeTrue("the preset's list ignores tests/ otherwise");
        File.Exists(Path.Combine(RepositoryRoot, place)).Should().BeTrue($"{place} pins a referee");
        ignored.EnumerateArray().Should().NotContain(glob => Glob(glob.GetString()!).IsMatch(place), $"Renovate reads {place}");
    }

    [Fact]
    public void Renovate_proposes_only_the_image_s_release_tags()
    {
        var versioning = Manager("verapdf/cli").Versioning!;

        versioning.IsMatch(ImageParts().Match(VeraPdfContainer.ImageName).Groups["tag"].Value).Should().BeTrue();
        versioning.IsMatch("latest").Should().BeFalse();
        versioning.IsMatch("v1.31.0-rc1").Should().BeFalse();
    }

    [Theory]
    [InlineData("verapdf/cli")]
    [InlineData("python")]
    [InlineData("eclipse-temurin")]
    [InlineData("mcr.microsoft.com/playwright/python")]
    public void Renovate_moves_an_image_in_one_pull_request(string image)
    {
        using var configuration = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "renovate.json")));
        var rules = configuration.RootElement.GetProperty("packageRules").EnumerateArray()
            .Where(rule => rule.TryGetProperty("matchPackageNames", out var names) && names.EnumerateArray().Any(name => name.GetString() == image))
            .ToList();

        // The shared preset groups what .github holds apart from the rest: the image's rule must take all three places,
        // whatever the file and the update.
        rules.Should().ContainSingle("one rule groups the image");
        rules[0].TryGetProperty("groupName", out var group).Should().BeTrue();
        group.GetString().Should().NotBeNullOrEmpty();
        rules[0].TryGetProperty("matchFileNames", out _).Should().BeFalse("the group spans the workflows and the container");
        rules[0].TryGetProperty("matchUpdateTypes", out _).Should().BeFalse("the group spans every update");
    }

    private static (Regex[] FilePatterns, Regex[] MatchStrings, Regex? Versioning) Manager(string image)
    {
        using var configuration = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "renovate.json")));
        var managers = configuration.RootElement.GetProperty("customManagers").EnumerateArray()
            .Where(manager => manager.GetProperty("matchStrings").EnumerateArray().Any(pattern => pattern.GetString()!.StartsWith($"(?<depName>{Regex.Escape(image)})", StringComparison.Ordinal)))
            .ToList();

        managers.Should().ContainSingle("one regex manager reads the image");
        var found = managers[0];
        found.GetProperty("customType").GetString().Should().Be("regex");
        found.GetProperty("datasourceTemplate").GetString().Should().Be("docker", "the tags are a registry's, and the group's rule matches that datasource");

        return (
            [.. found.GetProperty("managerFilePatterns").EnumerateArray().Select(pattern => FilePattern(pattern.GetString()!))],
            [.. found.GetProperty("matchStrings").EnumerateArray().Select(pattern => new Regex(pattern.GetString()!, RegexOptions.CultureInvariant))],
            found.TryGetProperty("versioningTemplate", out var versioning) ? new Regex(versioning.GetString()!["regex:".Length..], RegexOptions.CultureInvariant) : null);
    }

    /// <summary>A file pattern written between slashes is a regular expression; the manager uses no glob.</summary>
    private static Regex FilePattern(string pattern)
    {
        pattern.Should().StartWith("/").And.EndWith("/", "the manager's file patterns are regular expressions");
        return new Regex(pattern[1..^1], RegexOptions.CultureInvariant);
    }

    /// <summary>A glob of <c>ignorePaths</c>, where <c>**</c> crosses directories and <c>*</c> does not.</summary>
    private static Regex Glob(string glob)
        => new($"^{Regex.Escape(glob).Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal).Replace(@"\*\*", ".*", StringComparison.Ordinal).Replace(@"\*", "[^/]*", StringComparison.Ordinal)}$", RegexOptions.CultureInvariant);

    [GeneratedRegex("^(?<name>[^:]+):(?<tag>[^@]+)@(?<digest>sha256:[0-9a-f]{64})$", RegexOptions.CultureInvariant)]
    private static partial Regex ImageParts();
}
