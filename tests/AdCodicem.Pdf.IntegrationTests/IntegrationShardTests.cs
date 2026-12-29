using System.Reflection;
using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds the list of a shard, in each workflow that runs the referees over several runners, to its collection's classes: a class
/// of the collection left out of the list would still run, in the shard of the others, but would weigh on the wrong runner.
/// </summary>
public partial class IntegrationShardTests
{
    [Theory]
    [InlineData("ci.yml", "PYTHON_CLASSES", PythonRefereeCollection.Name)]
    [InlineData("ci.yml", "VERAPDF_CLASSES", VeraPdfCollection.Name)]
    [InlineData("remote-corpus.yml", "PYTHON_CLASSES", PythonRefereeCollection.Name)]
    public void A_shard_names_every_class_of_its_collection_and_nothing_else(string workflow, string list, string name)
    {
        var text = File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", ".github", "workflows", workflow));
        var block = ClassList().Matches(text).SingleOrDefault(match => match.Groups["name"].Value == list);
        block.Should().NotBeNull($"{workflow} lists the shard's classes under {list}");

        var listed = ClassName().Matches(block!.Groups["list"].Value).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal).ToList();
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
