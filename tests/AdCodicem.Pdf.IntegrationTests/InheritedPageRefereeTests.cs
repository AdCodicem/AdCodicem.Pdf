using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's acceptance on inherited attributes held to qpdf, through pikepdf: each page of a document whose pages inherit their
/// boxes or their resources, extracted alone by the assembler, and the document with its last page moved first or its first
/// page turned, saved both ways (<see cref="AssemblyRoundTrips.EditInherited"/>), list the pages qpdf lists once it has
/// pushed what they inherit down onto them (<see cref="RefereePages"/>); that they show what the source's pages show is the
/// unit suite's <c>CorpusAssemblyTests.Extracted_pages_keep_what_they_inherited</c>.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class InheritedPageRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> Inheriting => [.. AssemblyRoundTrips.Inheriting];

    [Theory]
    [MemberData(nameof(Inheriting))]
    public async Task Qpdf_lists_the_pages_extracted_moved_or_turned_as_the_reader_does(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var options = CorpusOptions.For(Corpus.Get(file));
        var edits = AssemblyRoundTrips.EditInherited(Corpus.PathOf(file), options, token);
        var paths = new List<string>();

        for (var i = 0; i < edits.Count; i++)
        {
            var written = output.PathOf($"inherited-{Path.GetFileNameWithoutExtension(file)}-{i}.pdf");
            await File.WriteAllBytesAsync(written, edits[i].Written, token);
            paths.Add(referee.Map(written));
        }

        // One run of the referee for every document written: starting it costs more than reading a page.
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pikepdf_referee.py", ["pages-of", .. paths]);
        exitCode.Should().Be(0, stderr);
        using var answer = JsonDocument.Parse(stdout);
        var documents = answer.RootElement.GetProperty("documents");
        documents.GetArrayLength().Should().Be(edits.Count);

        for (var i = 0; i < edits.Count; i++)
        {
            using var written = new PdfReader(options).Open(edits[i].Written, cancellationToken: token);
            RefereePages.Compare(written.Pages, documents[i].GetProperty("pages")).Should().BeEmpty($"{file}: {edits[i].Name}");
        }
    }
}
