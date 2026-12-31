using System.Reflection;
using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds the lists of a collection's shards, in each workflow that runs the referees over several runners, to its classes: a class
/// of the collection left out of them would still run, in the shard of the others, but would weigh on the wrong runner, and one in
/// two of them would run twice.
/// </summary>
public partial class IntegrationShardTests
{
    [Theory]
    [InlineData("ci.yml", PythonRefereeCollection.Name, "PIKEPDF_CLASSES", "PYTHON_CLASSES")]
    [InlineData("ci.yml", VeraPdfCollection.Name, "VERAPDF_CLASSES")]
    [InlineData("remote-corpus.yml", PythonRefereeCollection.Name, "PYTHON_CLASSES")]
    public void The_shards_of_a_collection_name_each_of_its_classes_once_and_nothing_else(string workflow, string name, params string[] lists)
    {
        var text = File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", ".github", "workflows", workflow));
        var blocks = ClassList().Matches(text).Where(match => lists.Contains(match.Groups["name"].Value)).ToList();
        blocks.Should().HaveSameCount(lists, $"{workflow} lists the shards' classes under {string.Join(" and ", lists)}");

        var listed = blocks.SelectMany(block => ClassName().Matches(block.Groups["list"].Value)).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal).ToList();
        var collection = typeof(IntegrationShardTests).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<CollectionAttribute>()?.Name == name)
            .Select(type => type.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        collection.Should().NotBeEmpty();
        listed.Should().Equal(collection);
    }

    [GeneratedRegex(@"(?<name>[A-Z]+_CLASSES): >-\n(?<list>(?: {8}\S.*\n)+)")]
    private static partial Regex ClassList();

    [GeneratedRegex(@"\*\.(\w+)")]
    private static partial Regex ClassName();
}
