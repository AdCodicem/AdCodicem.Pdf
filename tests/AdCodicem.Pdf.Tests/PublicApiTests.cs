using System.Reflection;
using System.Text.Json;
using AdCodicem.Pdf.Documents;
using PublicApiGenerator;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The public API of every package is held to a baseline committed in <c>tests/AdCodicem.Pdf.Tests/PublicApi/</c>, one file
/// per package, written from the built assembly (#35): a public member added, changed or removed without the baseline
/// changing in the same commit fails the build.
/// </summary>
/// <remarks>
/// To record a change made on purpose, run this class with <c>ADCODICEM_UPDATE_PUBLIC_API=1</c>: the comparison then writes
/// each baseline instead of comparing it, and the diff of the baseline shows the change to review.
/// </remarks>
public class PublicApiTests
{
    /// <summary>The assembly of each package <c>src/AdCodicem.Pdf.Packages.slnf</c> builds, by its name.</summary>
    private static readonly Assembly[] Packages = [typeof(PdfDocument).Assembly];

    /// <summary>
    /// What the baseline leaves out: the assembly's own attributes, which say how it was built — the commit, the target
    /// framework, the assemblies that see its internals — rather than what a caller can use.
    /// </summary>
    private static readonly ApiGeneratorOptions Options = new()
    {
        ExcludeAttributes =
        [
            "System.Reflection.AssemblyMetadataAttribute",
            "System.Runtime.CompilerServices.InternalsVisibleToAttribute",
            "System.Runtime.Versioning.TargetFrameworkAttribute",
        ],
    };

    private static bool Updating => Environment.GetEnvironmentVariable("ADCODICEM_UPDATE_PUBLIC_API") == "1";

    private static string BaselineDirectory => Path.Combine(FeatureTables.RepositoryRoot, "tests", "AdCodicem.Pdf.Tests", "PublicApi");

    public static TheoryData<string> PackageNames() => new(Packages.Select(package => package.GetName().Name!));

    [Theory]
    [MemberData(nameof(PackageNames))]
    public void The_public_api_of_each_package_is_its_baseline(string package)
    {
        var path = BaselinePath(package);
        var generated = Generate(package);

        if (Updating)
        {
            File.WriteAllText(path, generated);
            return;
        }

        File.Exists(path).Should().BeTrue($"each package has its baseline, {Path.GetFileName(path)}; run PublicApiTests with ADCODICEM_UPDATE_PUBLIC_API=1 to write it");
        var baseline = File.ReadAllText(path).ReplaceLineEndings("\n");
        var (added, removed) = Differences(baseline, generated);

        generated.Should().Be(
            baseline,
            $"the public API of {package} is its baseline, which changes in the same commit as the API (#35). " +
            $"Lines the API has and the baseline lacks: {Describe(added)}. Lines the baseline has and the API lacks: {Describe(removed)}. " +
            "Run PublicApiTests with ADCODICEM_UPDATE_PUBLIC_API=1 to record a change made on purpose");
    }

    [Fact]
    public void Every_package_the_solution_packs_has_a_baseline_and_no_other_does()
    {
        using var filter = JsonDocument.Parse(File.ReadAllText(Path.Combine(FeatureTables.RepositoryRoot, "src", "AdCodicem.Pdf.Packages.slnf")));
        var packed = filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray()
            .Select(project => Path.GetFileNameWithoutExtension(project.GetString()!))
            .Order(StringComparer.Ordinal);

        Packages.Select(package => package.GetName().Name!).Order(StringComparer.Ordinal)
            .Should().Equal(packed, "a package the solution packs gets its baseline when it is added (M12.1 adds its own)");
        Directory.GetFiles(BaselineDirectory, "*.txt").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal)
            .Should().Equal(packed, "a baseline is a package's");
    }

    [Fact]
    public void A_public_member_added_or_removed_without_its_baseline_is_a_difference_and_none_is_one()
    {
        // What the comparison above sees, shown on the real API: a member added to the API, and one removed from it.
        var generated = Generate(Packages[0].GetName().Name!);
        var lines = generated.Split('\n');
        var member = Array.FindIndex(lines, line => line.Contains("public AdCodicem.Pdf.Objects.PdfObject GetObject(AdCodicem.Pdf.Objects.PdfObjectId id)", StringComparison.Ordinal));
        member.Should().BePositive("the document's GetObject is public");
        var added = string.Join('\n', lines[..member].Append("        public void Added() { }").Concat(lines[member..]));
        var removed = string.Join('\n', lines[..member].Concat(lines[(member + 1)..]));

        var (more, fewer) = Differences(generated, added);
        more.Should().Equal("        public void Added() { }");
        fewer.Should().BeEmpty();
        (more, fewer) = Differences(generated, removed);
        more.Should().BeEmpty();
        fewer.Should().Equal(lines[member]);
        (more, fewer) = Differences(generated, generated);
        more.Should().BeEmpty();
        fewer.Should().BeEmpty();
        added.Should().NotBe(generated);
        removed.Should().NotBe(generated);
    }

    private static string BaselinePath(string package) => Path.Combine(BaselineDirectory, package + ".txt");

    private static string Generate(string package) =>
        Packages.Single(assembly => assembly.GetName().Name == package).GeneratePublicApi(Options).ReplaceLineEndings("\n") + "\n";

    /// <summary>
    /// Gives the lines <paramref name="generated"/> has more of than <paramref name="baseline"/>, and those it has fewer of,
    /// blank lines left out: what a failing comparison names, so that the message says which members changed.
    /// </summary>
    private static (string[] Added, string[] Removed) Differences(string baseline, string generated)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var line in generated.Split('\n'))
        {
            counts[line] = counts.GetValueOrDefault(line) + 1;
        }

        foreach (var line in baseline.Split('\n'))
        {
            counts[line] = counts.GetValueOrDefault(line) - 1;
        }

        var changed = counts.Where(entry => entry.Value != 0 && !string.IsNullOrWhiteSpace(entry.Key)).ToArray();
        return (
            [.. changed.Where(entry => entry.Value > 0).Select(entry => entry.Key).Order(StringComparer.Ordinal)],
            [.. changed.Where(entry => entry.Value < 0).Select(entry => entry.Key).Order(StringComparer.Ordinal)]);
    }

    private static string Describe(string[] lines) =>
        lines.Length == 0 ? "none" : string.Join(" | ", lines.Take(20).Select(line => line.Trim())) + (lines.Length > 20 ? $" | and {lines.Length - 20} more" : string.Empty);
}
