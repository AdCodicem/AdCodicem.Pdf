using System.Reflection;
using System.Text.Json;
using AdCodicem.Pdf.Documents;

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
    /// <summary>
    /// The assembly of each package <c>src/AdCodicem.Pdf.Packages.slnf</c> builds, under its project's name: the tool's
    /// assembly is named <c>adpdf</c>, after the command its Native AOT binary is.
    /// </summary>
    private static readonly (string Name, Assembly Assembly)[] Packages =
    [
        ("AdCodicem.Pdf", typeof(PdfDocument).Assembly),
        ("AdCodicem.Pdf.Abstractions", typeof(IPdfDocument).Assembly),
        ("AdCodicem.Pdf.Barcodes", typeof(Pdf.Barcodes.Barcode).Assembly),
        ("AdCodicem.Pdf.Fonts", typeof(Pdf.Fonts.LiberationFace).Assembly),
        ("AdCodicem.Pdf.Hyphenation", typeof(Pdf.Hyphenation.PdfHyphenator).Assembly),
        ("AdCodicem.Pdf.Tool", typeof(Cli.ToolApplication).Assembly),
    ];

    /// <summary>The package this suite does not reference, for it depends on native libraries: <c>AdCodicem.Pdf.Html.Tests</c> holds it to its baseline.</summary>
    private const string HeldByItsOwnSuite = "AdCodicem.Pdf.Html";

    public static TheoryData<string> PackageNames() => new(Packages.Select(package => package.Name));

    [Theory]
    [MemberData(nameof(PackageNames))]
    public void The_public_api_of_each_package_is_its_baseline(string package) =>
        PublicApiBaseline.Hold(package, Packages.Single(entry => entry.Name == package).Assembly);

    [Fact]
    public void Every_package_the_solution_packs_has_a_baseline_and_no_other_does()
    {
        using var filter = JsonDocument.Parse(File.ReadAllText(Path.Combine(FeatureTables.RepositoryRoot, "src", "AdCodicem.Pdf.Packages.slnf")));
        var packed = filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray()
            .Select(project => Path.GetFileNameWithoutExtension(project.GetString()!))
            .Order(StringComparer.Ordinal);

        Packages.Select(package => package.Name).Append(HeldByItsOwnSuite).Order(StringComparer.Ordinal)
            .Should().Equal(packed, "a package the solution packs gets its baseline when it is added");
        Directory.GetFiles(PublicApiBaseline.Directory, "*.txt").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal)
            .Should().Equal(packed, "a baseline is a package's");
    }

    [Fact]
    public void A_public_member_added_or_removed_without_its_baseline_is_a_difference_and_none_is_one()
    {
        // What the comparison above sees, shown on the real API: a member added to the API, and one removed from it.
        var generated = PublicApiBaseline.Generate(Packages[0].Assembly);
        var lines = generated.Split('\n');
        var member = Array.FindIndex(lines, line => line.Contains("public AdCodicem.Pdf.Objects.PdfObject GetObject(AdCodicem.Pdf.Objects.PdfObjectId id)", StringComparison.Ordinal));
        member.Should().BePositive("the document's GetObject is public");
        var added = string.Join('\n', lines[..member].Append("        public void Added() { }").Concat(lines[member..]));
        var removed = string.Join('\n', lines[..member].Concat(lines[(member + 1)..]));

        var (more, fewer) = PublicApiBaseline.Differences(generated, added);
        more.Should().Equal("        public void Added() { }");
        fewer.Should().BeEmpty();
        (more, fewer) = PublicApiBaseline.Differences(generated, removed);
        more.Should().BeEmpty();
        fewer.Should().Equal(lines[member]);
        (more, fewer) = PublicApiBaseline.Differences(generated, generated);
        more.Should().BeEmpty();
        fewer.Should().BeEmpty();
        added.Should().NotBe(generated);
        removed.Should().NotBe(generated);
    }

    [Fact]
    public void An_api_that_is_not_its_baseline_fails_naming_what_differs_and_one_that_is_passes()
    {
        const string Baseline = "namespace N\n{\n    public class A\n    {\n        public void Kept() { }\n        public void Removed() { }\n    }\n}\n";
        var changed = Baseline.Replace("public void Removed() { }", "public void Added() { }", StringComparison.Ordinal);
        var moved = Baseline.Replace(
            "        public void Kept() { }\n        public void Removed() { }\n",
            "        public void Removed() { }\n        public void Kept() { }\n",
            StringComparison.Ordinal);

        var compare = () => PublicApiBaseline.AssertMatches("N", Baseline, changed);
        compare.Should().Throw<Exception>().WithMessage("*the baseline lacks: public void Added() { }.*the API lacks: public void Removed() { }.*");
        compare = () => PublicApiBaseline.AssertMatches("N", Baseline, moved);
        compare.Should().Throw<Exception>().WithMessage("*first at line 5: \"public void Removed() { }\" where the baseline has \"public void Kept() { }\"*");
        compare = () => PublicApiBaseline.AssertMatches("N", Baseline, Baseline);
        compare.Should().NotThrow();
    }

    [Fact]
    public void What_the_compiler_generates_for_a_record_struct_is_in_the_baseline()
    {
        // The generator reads a positional record struct as a struct, and leaves out its Deconstruct and its equality: the
        // list Generate appends keeps them, so that a record struct whose positional parameters change, or that stops being
        // one, changes the baseline. PdfObjectId is one of the abstractions (ADR 64).
        var generated = PublicApiBaseline.Generate(typeof(IPdfDocument).Assembly);

        generated.Should().Contain(
            "// AdCodicem.Pdf.Objects.PdfObjectId.Deconstruct(out System.Int32 Number, out System.Int32 Generation) : System.Void\n");
        generated.Should().Contain(
            "// AdCodicem.Pdf.Objects.PdfObjectId.op_Equality(AdCodicem.Pdf.Objects.PdfObjectId left, AdCodicem.Pdf.Objects.PdfObjectId right) : System.Boolean\n");
    }

    [Fact]
    public void The_cases_of_a_union_are_in_the_baseline()
    {
        // A union's constructors, one per case, are the compiler's: the generator leaves them out, and a case added or
        // removed, which breaks the switches of a caller, would change nothing else.
        var generated = PublicApiBaseline.Generate(typeof(IPdfDocument).Assembly);

        generated.Should().Contain("// AdCodicem.Pdf.Documents.PdfRemoteDestination(AdCodicem.Pdf.Documents.PdfDestination value)\n");
        generated.Should().Contain("// AdCodicem.Pdf.Documents.PdfRemoteDestination(System.String value)\n");
        generated.Should().Contain("// AdCodicem.Pdf.Documents.PdfImageSource(AdCodicem.Pdf.Documents.PdfFilePath value)\n");
        generated.Should().Contain("// AdCodicem.Pdf.Documents.PdfImageSource(AdCodicem.Pdf.Documents.PdfStreamFactory value)\n");
    }
}
