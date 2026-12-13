using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts a corpus document edited through its change set (ADR 59) and saved as a full rewrite to pikepdf, running in a
/// container: the edits are what pikepdf reads in the file written (M03, slice 5) — and in every corpus document's
/// incremental update (slice 6).
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class ChangeSetRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private const string Document = "documents/invoice/libreoffice-invoice-fr.pdf";
    private const string Title = "Edited through the change set";
    private const string Added = "An object the change set added";

    private static readonly PdfName TitleKey = PdfName.Get("Title");
    private static readonly PdfName AddedKey = PdfName.Get("Added");

    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task Pikepdf_reads_the_edits_a_full_rewrite_wrote()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = output.PathOf("change-set-edited.pdf");

        using (var document = new PdfReader(CorpusOptions.For(Corpus.Get(Document))).Open(Corpus.PathOf(Document), cancellationToken: TestContext.Current.CancellationToken))
        {
            var info = new PdfDictionary();
            info.Set(TitleKey, PdfString.FromText(Title));
            document.SetInfo(info);
            var catalog = document.Catalog!.Clone();
            catalog.Set(AddedKey, document.AddObject(PdfString.FromText(Added)));
            document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id, catalog);
            _ = document.Save(written, cancellationToken: TestContext.Current.CancellationToken);
        }

        using var saved = new PdfReader().Open(written, cancellationToken: TestContext.Current.CancellationToken);
        var infoId = ((PdfReference)saved.Trailer.GetRaw(PdfName.Info)!).Id;
        var rootId = ((PdfReference)saved.Trailer.GetRaw(PdfName.Root)!).Id;
        var addedId = ((PdfReference)saved.Catalog!.GetRaw(AddedKey)!).Id;

        var infoRead = await _pikepdf.ObjectAsync(written, infoId.Number, infoId.Generation);
        var catalogRead = await _pikepdf.ObjectAsync(written, rootId.Number, rootId.Generation);
        var addedRead = await _pikepdf.ObjectAsync(written, addedId.Number, addedId.Generation);

        infoRead.GetProperty("/Title").GetString().Should().EndWith(Title, "pikepdf reads the information dictionary SetInfo gave");
        catalogRead.GetProperty("/Added").GetString().Should().Be($"{addedId.Number} {addedId.Generation} R", "pikepdf reads the catalog SetObject gave");
        addedRead.GetString().Should().EndWith(Added, "pikepdf reads the object AddObject added");
    }

    public static TheoryData<string> UpdatableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(UpdatableDocuments))]
    public async Task Pikepdf_reads_the_edit_an_incremental_update_appended(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Pikepdf_reads_the_edit_an_incremental_update_appended)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var unreadable = await _pikepdf.CannotReadAsync(file);
        Assert.SkipWhen(unreadable is not null, $"pikepdf cannot read {file}: {unreadable}");

        var written = IncrementalOutput.Write(output, file, out var result);
        using var saved = new PdfReader(CorpusOptions.For(entry)).Open(written, cancellationToken: TestContext.Current.CancellationToken);

        // The title is brought into the packet, where there is one the library edits (#647) — and, in 2.0, only there.
        var edited = !result.Diagnostics.Contains(PdfDiagnosticCodes.WriteMetadataNotMoved) && !result.Diagnostics.Contains(PdfDiagnosticCodes.WriteMetadataConflict);

        if (result.Version != PdfVersion.Pdf20 || !edited)
        {
            var infoId = ((PdfReference)saved.Trailer.GetRaw(PdfName.Info)!).Id;
            var infoRead = await _pikepdf.ObjectAsync(written, infoId.Number, infoId.Generation);
            infoRead.GetProperty("/Title").GetString().Should().EndWith(IncrementalOutput.Title, $"pikepdf reads the /Title appended to {file}");
        }

        if (edited)
        {
            var xmp = (await _pikepdf.DescribeAsync(written)).Xmp;
            xmp.Should().ContainKey("{http://purl.org/dc/elements/1.1/}title", $"pikepdf reads the packet appended to {file}");
            xmp["{http://purl.org/dc/elements/1.1/}title"].GetString().Should().Be(IncrementalOutput.Title, $"pikepdf reads the dc:title appended to {file}");
        }
    }
}
