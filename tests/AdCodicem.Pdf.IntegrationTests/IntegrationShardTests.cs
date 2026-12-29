using System.Reflection;
using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds the list of the <c>python</c> shard, in each workflow that runs the referees over two runners, to
/// <see cref="PythonRefereeCollection"/>'s classes: a class of the collection left out of the list would still run, in the
/// other shard, but would weigh on the wrong runner.
/// </summary>
public partial class IntegrationShardTests
{
    [Theory]
    [InlineData("ci.yml")]
    [InlineData("remote-corpus.yml")]
    public void The_python_shard_names_every_class_of_the_Python_referees_collection_and_nothing_else(string workflow)
    {
        var text = File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", ".github", "workflows", workflow));
        var block = PythonClasses().Match(text);
        block.Success.Should().BeTrue($"{workflow} lists the python shard's classes under PYTHON_CLASSES");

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
