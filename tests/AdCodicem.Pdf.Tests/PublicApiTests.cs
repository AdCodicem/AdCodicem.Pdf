using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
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
        ("AdCodicem.Pdf.Tool", typeof(Cli.ToolApplication).Assembly),
    ];

    /// <summary>
    /// How the baseline is written: a record class as a record, which a <c>with</c> expression can copy; every namespace,
    /// those under <c>System</c> and <c>Microsoft</c> included, where a dependency injection extension lives (D07); and
    /// none of the attributes that say how the assembly was built or how a debugger shows a value, rather than what a
    /// caller can use. The generator leaves out the members the compiler generates for a record — its equality, its
    /// <c>Deconstruct</c> —, which <see cref="Generate"/> lists after its output.
    /// </summary>
    private static readonly ApiGeneratorOptions Options = new()
    {
        TreatRecordsAsClasses = false,
        DenyNamespacePrefixes = [],
        ExcludeAttributes =
        [
            "System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute",
            "System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessageAttribute",
            "System.Diagnostics.DebuggerBrowsableAttribute",
            "System.Diagnostics.DebuggerDisplayAttribute",
            "System.Diagnostics.DebuggerHiddenAttribute",
            "System.Diagnostics.DebuggerStepThroughAttribute",
            "System.Runtime.CompilerServices.InternalsVisibleToAttribute",
            "System.Runtime.Versioning.TargetFrameworkAttribute",
        ],
    };

    private static bool Updating => Environment.GetEnvironmentVariable("ADCODICEM_UPDATE_PUBLIC_API") == "1";

    private static string BaselineDirectory => Path.Combine(FeatureTables.RepositoryRoot, "tests", "AdCodicem.Pdf.Tests", "PublicApi");

    public static TheoryData<string> PackageNames() => new(Packages.Select(package => package.Name));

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
        AssertMatches(package, File.ReadAllText(path).ReplaceLineEndings("\n"), generated);
    }

    [Fact]
    public void Every_package_the_solution_packs_has_a_baseline_and_no_other_does()
    {
        using var filter = JsonDocument.Parse(File.ReadAllText(Path.Combine(FeatureTables.RepositoryRoot, "src", "AdCodicem.Pdf.Packages.slnf")));
        var packed = filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray()
            .Select(project => Path.GetFileNameWithoutExtension(project.GetString()!))
            .Order(StringComparer.Ordinal);

        Packages.Select(package => package.Name).Order(StringComparer.Ordinal)
            .Should().Equal(packed, "a package the solution packs gets its baseline when it is added (M12.1 adds its own)");
        Directory.GetFiles(BaselineDirectory, "*.txt").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal)
            .Should().Equal(packed, "a baseline is a package's");
    }

    [Fact]
    public void A_public_member_added_or_removed_without_its_baseline_is_a_difference_and_none_is_one()
    {
        // What the comparison above sees, shown on the real API: a member added to the API, and one removed from it.
        var generated = Generate(Packages[0].Name);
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

    [Fact]
    public void An_api_that_is_not_its_baseline_fails_naming_what_differs_and_one_that_is_passes()
    {
        const string Baseline = "namespace N\n{\n    public class A\n    {\n        public void Kept() { }\n        public void Removed() { }\n    }\n}\n";
        var changed = Baseline.Replace("public void Removed() { }", "public void Added() { }", StringComparison.Ordinal);
        var moved = Baseline.Replace(
            "        public void Kept() { }\n        public void Removed() { }\n",
            "        public void Removed() { }\n        public void Kept() { }\n",
            StringComparison.Ordinal);

        var compare = () => AssertMatches("N", Baseline, changed);
        compare.Should().Throw<Exception>().WithMessage("*the baseline lacks: public void Added() { }.*the API lacks: public void Removed() { }.*");
        compare = () => AssertMatches("N", Baseline, moved);
        compare.Should().Throw<Exception>().WithMessage("*first at line 5: \"public void Removed() { }\" where the baseline has \"public void Kept() { }\"*");
        compare = () => AssertMatches("N", Baseline, Baseline);
        compare.Should().NotThrow();
    }

    [Fact]
    public void What_the_compiler_generates_for_a_record_struct_is_in_the_baseline()
    {
        // The generator reads a positional record struct as a struct, and leaves out its Deconstruct and its equality: the
        // list Generate appends keeps them, so that a record struct whose positional parameters change, or that stops being
        // one, changes the baseline. PdfObjectId is one of the abstractions (ADR 64).
        var generated = Generate("AdCodicem.Pdf.Abstractions");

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
        var generated = Generate("AdCodicem.Pdf.Abstractions");

        generated.Should().Contain("// AdCodicem.Pdf.Documents.PdfRemoteDestination(AdCodicem.Pdf.Documents.PdfDestination value)\n");
        generated.Should().Contain("// AdCodicem.Pdf.Documents.PdfRemoteDestination(System.String value)\n");
        generated.Should().Contain("// AdCodicem.Pdf.Documents.PdfImageSource(AdCodicem.Pdf.Documents.PdfFilePath value)\n");
        generated.Should().Contain("// AdCodicem.Pdf.Documents.PdfImageSource(AdCodicem.Pdf.Documents.PdfStreamFactory value)\n");
    }

    private static string BaselinePath(string package) => Path.Combine(BaselineDirectory, package + ".txt");

    /// <summary>
    /// Writes the public API of <paramref name="package"/>: what PublicApiGenerator gives, then the public methods and
    /// the constructors of unions the compiler generates, which it leaves out, one per line.
    /// </summary>
    private static string Generate(string package)
    {
        var assembly = Packages.Single(entry => entry.Name == package).Assembly;
        // An assembly with no public type ends with its attributes' line feed: one line feed ends the text either way.
        var api = assembly.GeneratePublicApi(Options).ReplaceLineEndings("\n");
        var text = new StringBuilder(api);

        if (!api.EndsWith('\n'))
        {
            text.Append('\n');
        }

        var methods = assembly.GetExportedTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(method => method.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
                    && (!method.IsSpecialName || method.Name.StartsWith("op_", StringComparison.Ordinal))
                    && !method.Name.StartsWith('<'))
                .Select(method => $"{Name(type)}.{method.Name}({string.Join(", ", method.GetParameters().Select(Parameter))}) : {Name(method.ReturnType)}"))
            .Concat(assembly.GetExportedTypes()
                .Where(type => type.IsDefined(typeof(UnionAttribute), inherit: false))
                .SelectMany(type => type.GetConstructors().Select(constructor => $"{Name(type)}({string.Join(", ", constructor.GetParameters().Select(Parameter))})")))
            .Order(StringComparer.Ordinal)
            .ToArray();

        if (methods.Length > 0)
        {
            text.Append("// The public methods, and the constructors of unions, the compiler generates, which the lines above leave out:\n");

            foreach (var method in methods)
            {
                text.Append("// ").Append(method).Append('\n');
            }
        }

        return text.ToString();

        static string Parameter(ParameterInfo parameter) =>
            (parameter.IsOut ? "out " : parameter.ParameterType.IsByRef ? "ref " : string.Empty) + Name(parameter.ParameterType) + " " + parameter.Name;
    }

    private static string Name(Type type)
    {
        if (type.IsByRef)
        {
            return Name(type.GetElementType()!);
        }

        if (!type.IsGenericType)
        {
            return type.FullName ?? type.Name;
        }

        var definition = type.GetGenericTypeDefinition().FullName!;
        return $"{definition[..definition.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>";
    }

    /// <summary>
    /// Asserts that <paramref name="generated"/>, the public API of <paramref name="package"/>, is <paramref name="baseline"/>,
    /// the failure naming the lines one has and the other lacks, or, when none, the first line that moved.
    /// </summary>
    private static void AssertMatches(string package, string baseline, string generated)
    {
        var (added, removed) = Differences(baseline, generated);
        var moved = added.Length == 0 && removed.Length == 0 && generated != baseline
            ? $" No line was added or removed, but lines moved or blank lines changed, first at {FirstDifference(baseline, generated)}."
            : string.Empty;

        generated.Should().Be(
            baseline,
            $"the public API of {package} is its baseline, which changes in the same commit as the API (#35). " +
            $"Lines the API has and the baseline lacks: {Describe(added)}. Lines the baseline has and the API lacks: {Describe(removed)}.{moved} " +
            "Run PublicApiTests with ADCODICEM_UPDATE_PUBLIC_API=1 to record a change made on purpose");
    }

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

    /// <summary>Names the first line where <paramref name="generated"/> and <paramref name="baseline"/> differ.</summary>
    private static string FirstDifference(string baseline, string generated)
    {
        var before = baseline.Split('\n');
        var after = generated.Split('\n');
        var line = 0;

        while (line < before.Length && line < after.Length && before[line] == after[line])
        {
            line++;
        }

        return $"line {line + 1}: \"{(line < after.Length ? after[line].Trim() : "the end")}\" where the baseline has \"{(line < before.Length ? before[line].Trim() : "the end")}\"";
    }

    private static string Describe(string[] lines) =>
        lines.Length == 0 ? "none" : string.Join(" | ", lines.Take(20).Select(line => line.Trim())) + (lines.Length > 20 ? $" | and {lines.Length - 20} more" : string.Empty);
}
