using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>The annotations of every document of the corpus the library opens, against what the manifest says pikepdf counts.</summary>
public sealed class CorpusAnnotationTests
{
    public static TheoryData<string> Documents => [.. Corpus.PathsWhere(document => !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Documents))]
    public void Annotations_are_those_the_manifest_counts_and_their_json_follows_its_schema(string file)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));

        var counts = document.Annotations.GroupBy(annotation => annotation.Subtype?.Value ?? string.Empty).ToDictionary(group => group.Key, group => group.Count());

        // A damaged file pikepdf cannot open has no count: what the library recovers of it, no referee says. Nor has a remote one that was not at hand when they were counted.
        if (Corpus.Get(file) is { Expect.Annotations: not null } or { Origin: not "remote", Expect.RefereeCheckSucceeds: not false })
        {
            counts.Should().BeEquivalentTo(Corpus.Get(file).Expect.Annotations ?? [], file);
        }

        var json = document.Annotations.ToJson();
        AnnotationJsonTests.Follows(json);
        document.Annotations.ToJson().Should().Be(json);
        using var parsed = JsonDocument.Parse(json);
        Count(parsed.RootElement.GetProperty("annotations")).Should().Be(counts.Values.Sum());
    }

    private static int Count(JsonElement annotations) =>
        annotations.EnumerateArray().Sum(annotation => 1 + (annotation.TryGetProperty("replies", out var replies) ? Count(replies) : 0));
}
