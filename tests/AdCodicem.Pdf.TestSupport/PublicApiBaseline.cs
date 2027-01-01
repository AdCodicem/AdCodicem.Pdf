using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using PublicApiGenerator;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// The baseline of a package's public API (#35), one file per package in <c>tests/AdCodicem.Pdf.Tests/PublicApi/</c>, whichever suite holds
/// the package to it: written from the built assembly, and compared with it.
/// </summary>
public static class PublicApiBaseline
{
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

    /// <summary>Gets the directory of the baselines.</summary>
    public static string Directory => Path.GetFullPath(Path.Combine(Corpus.Root, "..", "AdCodicem.Pdf.Tests", "PublicApi"));

    /// <summary>
    /// Holds <paramref name="assembly"/>, the package <paramref name="package"/>, to its baseline, or writes the baseline where
    /// <c>ADCODICEM_UPDATE_PUBLIC_API</c> is 1.
    /// </summary>
    /// <param name="package">The package's name.</param>
    /// <param name="assembly">The package's assembly.</param>
    public static void Hold(string package, Assembly assembly)
    {
        var path = Path.Combine(Directory, package + ".txt");
        var generated = Generate(assembly);

        if (Environment.GetEnvironmentVariable("ADCODICEM_UPDATE_PUBLIC_API") == "1")
        {
            File.WriteAllText(path, generated);
            return;
        }

        File.Exists(path).Should().BeTrue($"each package has its baseline, {package}.txt; run PublicApiTests with ADCODICEM_UPDATE_PUBLIC_API=1 to write it");
        AssertMatches(package, File.ReadAllText(path).ReplaceLineEndings("\n"), generated);
    }

    /// <summary>
    /// Writes the public API of <paramref name="assembly"/>: what PublicApiGenerator gives, then the public methods and
    /// the constructors of unions the compiler generates, which it leaves out, one per line.
    /// </summary>
    public static string Generate(Assembly assembly)
    {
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
    public static void AssertMatches(string package, string baseline, string generated)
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
    public static (string[] Added, string[] Removed) Differences(string baseline, string generated)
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
