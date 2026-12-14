using System.Reflection;
using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds <c>ci.yml</c>'s list of the <c>python</c> shard to <see cref="PythonRefereeCollection"/>'s classes: a class of the
/// collection left out of the list would still run, in the other shard, but would weigh on the wrong runner.
/// </summary>
public partial class IntegrationShardTests
{
    [Fact]
    public void The_python_shard_names_every_class_of_the_Python_referees_collection_and_nothing_else()
    {
        var workflow = File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", ".github", "workflows", "ci.yml"));
        var block = PythonClasses().Match(workflow);
        block.Success.Should().BeTrue("ci.yml lists the python shard's classes under PYTHON_CLASSES");

        var listed = ClassName().Matches(block.Groups["list"].Value).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal).ToList();
        var collection = typeof(IntegrationShardTests).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<CollectionAttribute>()?.Name == PythonRefereeCollection.Name)
            .Select(type => type.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        collection.Should().NotBeEmpty();
        listed.Should().Equal(collection);
    }

    [GeneratedRegex(@"PYTHON_CLASSES: >-\n(?<list>(?: {8}\S.*\n)+)")]
    private static partial Regex PythonClasses();

    [GeneratedRegex(@"\*\.(\w+)")]
    private static partial Regex ClassName();
}
