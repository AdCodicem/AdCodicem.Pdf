using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds the revision history we read against pyHanko's cross-reference reader, run in a container, on every committed
/// document it can read (M04 slice 2).
/// </summary>
/// <remarks>
/// pyHanko counts each section the chain reaches through <c>startxref</c> and <c>/Prev</c> as a revision; a linearized
/// file's first-page section and the main section it names, written by one save, are one revision of ours with two
/// sections (M04, *The revision history*). Its count is therefore the number of sections our revisions hold — on a history we rebuilt
/// too, whose trailers the scan found one revision each.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class RevisionRefereeTests(PythonRefereeContainer referee)
{
    private readonly PyHankoReferee _pyHanko = new(referee);

    public static TheoryData<string> CommittedFiles
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.PathsWhere(document => document.Origin != "remote"))
            {
                data.Add(path);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(CommittedFiles))]
    public async Task Every_section_pyhanko_counts_as_a_revision_is_one_of_our_revisions_sections(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var counted = await _pyHanko.RevisionsAsync(file);
        Assert.SkipWhen(counted is null, $"pyHanko cannot read {file}");

        using var document = PdfDocument.Open(Corpus.PathOf(file), new PdfReaderOptions { ThrowOnEncrypted = false }, cancellationToken: TestContext.Current.CancellationToken);
        var history = document.GetRevisions(cancellationToken: TestContext.Current.CancellationToken);

        history.Revisions.Sum(revision => revision.Sections.Count).Should().Be(counted!.Value, $"pyHanko counts {counted} sections in {file}");
        history.Revisions.Should().OnlyContain(
            revision => revision.Sections.Count == 1 || (revision.Sections.Count == 2 && revision.Sections[1].Offset > revision.Sections[0].Offset),
            "only a linearized pair, its main section written past its first-page section, makes a revision of two sections");
    }
}
