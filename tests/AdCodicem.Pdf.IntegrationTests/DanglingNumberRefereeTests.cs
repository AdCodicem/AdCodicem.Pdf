using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts to qpdf, running in a container, the incremental update of a file that names numbers it does not define: the object
/// the caller added is one qpdf reads, and the reference that named nothing still reads null (#654, #662).
/// </summary>
/// <remarks>
/// qpdf ignores an object number of a third of the file's length or more, which a number the file names past that would
/// have the caller's object take; a number named that far is left out of where new numbers start, and skipped when they
/// reach it.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class DanglingNumberRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private const string Note = "note";

    /// <summary>The shapes, each a file defining objects 1 to 5 whose object 5 or trailer names a number nothing defines.</summary>
    public static TheoryData<string, string?, string> Shapes { get; } = new()
    {
        { "kodak", null, "<< /Type /Outlines /First 10 0 R /Count 1 >>" },
        { "root-past-a-third", "/Info 999999 0 R", "<< /N 5 >>" },
        { "huge-size", "/Size 2147483647", "<< /N 5 >>" },
        { "huge-reference", null, "[2147483647 0 R]" },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task Qpdf_reads_the_object_an_update_added_and_the_dangling_reference_as_null(string name, string? trailer, string body)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = output.PathOf($"dangling-{name}.pdf");
        int added;
        int dangling;

        using (var document = new PdfReader().Open(Input(trailer, body), cancellationToken: TestContext.Current.CancellationToken))
        {
            var reference = document.AddObject(PdfString.FromText(Note));
            added = reference.Id.Number;
            var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
            catalog.Set(PdfName.Get("Note"), reference);
            document.SetObject(new PdfObjectId(1), catalog);
            _ = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        }

        dangling = name switch
        {
            "kodak" => 10,
            "root-past-a-third" => 999999,
            "huge-size" => 2147483646,
            _ => 2147483647,
        };
        var path = referee.Map(written);

        var (_, addedRead, addedError) = await referee.RunAsync("qpdf", "--show-object=" + added, path);
        var (_, danglingRead, _) = await referee.RunAsync("qpdf", "--show-object=" + dangling, path);

        addedRead.Trim().Should().Be($"({Note})", $"qpdf reads object {added}, which the update added:\n{addedError}");
        danglingRead.Trim().Should().Be("null", $"the number {dangling} the file named still names nothing");
    }

    private static byte[] Input(string? trailer, string body)
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /Title (Original) >>")
            .WithObject(5, body)
            .BuildClassic(1, trailerEntries: trailer is not null && trailer.StartsWith("/Info", StringComparison.Ordinal) ? trailer : null);

        return trailer is not null && trailer.StartsWith("/Size", StringComparison.Ordinal)
            ? Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(bytes).Replace("/Size 6", trailer, StringComparison.Ordinal))
            : bytes;
    }
}
