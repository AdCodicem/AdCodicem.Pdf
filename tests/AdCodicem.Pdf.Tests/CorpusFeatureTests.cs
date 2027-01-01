using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The features of the corpus manifest a file's bytes tell — a cross-reference stream, object streams —, held to what
/// each committed document holds, both ways (#223).
/// </summary>
/// <remarks>
/// A file is read as bytes, not through the reader under test: what the manifest says of a file must not rest on how the
/// library reads it, and a damaged document's chain may not reach a stream the file holds. The dictionary of a
/// cross-reference stream or of an object stream always stands in the file's bytes, encrypted or not: neither may lie in
/// an object stream, which holds no stream, and encryption leaves dictionaries as they are, enciphering strings and
/// stream data alone (ISO 32000-1, 7.5.7 and 7.6.1). Such a name written in a string, a content stream or an attached
/// file kept uncompressed would read as held: no committed document has one, and one that came to would fail here, to
/// be looked at.
/// </remarks>
public partial class CorpusFeatureTests
{
    /// <summary>The features that declare a cross-reference stream: a hybrid file's index holds one beside its tables.</summary>
    private static readonly HashSet<string> CrossReferenceStreamFeatures =
        ["xref-stream", "xref-streams", "hybrid-xref", "xref-stream-in-every-revision"];

    [Fact]
    public void Each_committed_document_declares_a_cross_reference_stream_and_object_streams_exactly_where_its_bytes_hold_them()
    {
        var mismatches = new List<string>();

        foreach (var (file, features) in CommittedDocuments())
        {
            var bytes = Encoding.Latin1.GetString(Corpus.Read(file));
            Compare(file, "a cross-reference stream", features.Overlaps(CrossReferenceStreamFeatures), CrossReferenceStream().IsMatch(bytes));
            Compare(file, "object streams", features.Contains("object-streams"), ObjectStream().IsMatch(bytes));
        }

        mismatches.Should().BeEmpty(
            "tests/corpus/manifest.json declares what each file holds, and only that: {0}", string.Join("; ", mismatches));

        void Compare(string file, string what, bool declared, bool held)
        {
            if (declared != held)
            {
                mismatches.Add(declared ? $"{file} declares {what} it does not hold" : $"{file} holds {what} it does not declare");
            }
        }
    }

    /// <summary>What chooses the documents that have layers for a test goes by the feature: one without it is read by none.</summary>
    [Fact]
    public void Each_committed_document_declares_optional_content_exactly_where_the_manifest_records_its_layers()
    {
        var layered = Corpus.PathsWhere(static document => document.Origin != "remote" && document.Expect.Layers is { Length: > 0 });

        layered.Should().NotBeEmpty();
        Corpus.PathsWhere(static document => document.Origin != "remote" && document.Features.Contains("optional-content")).Should().BeEquivalentTo(layered);
    }

    /// <summary>Gets each committed PDF document of the manifest, every one but those whose origin is remote, with its features.</summary>
    private static List<(string File, HashSet<string> Features)> CommittedDocuments()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Root, "manifest.json")));
        var documents = new List<(string File, HashSet<string> Features)>();

        foreach (var entry in manifest.RootElement.GetProperty("documents").EnumerateArray())
        {
            var isPdf = !entry.TryGetProperty("format", out var format) || format.GetString() == Corpus.Pdf;
            if (isPdf && entry.GetProperty("origin").GetString() != "remote")
            {
                documents.Add((
                    entry.GetProperty("file").GetString()!,
                    [.. entry.GetProperty("features").EnumerateArray().Select(feature => feature.GetString()!)]));
            }
        }

        return documents;
    }

    /// <summary>A <c>/Type</c> whose value is <c>/XRef</c>, the name ended by white space, a delimiter or the end of the file.</summary>
    [GeneratedRegex(@"/Type[\x00\t\n\f\r ]*/XRef(?=[\x00\t\n\f\r ()<>\[\]{}/%]|\z)")]
    private static partial Regex CrossReferenceStream();

    /// <summary>A <c>/Type</c> whose value is <c>/ObjStm</c>, the name ended by white space, a delimiter or the end of the file.</summary>
    [GeneratedRegex(@"/Type[\x00\t\n\f\r ]*/ObjStm(?=[\x00\t\n\f\r ()<>\[\]{}/%]|\z)")]
    private static partial Regex ObjectStream();
}
