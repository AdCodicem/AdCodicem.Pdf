using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every committed document rewritten in PDF 2.0 to pikepdf, running in a container: its XMP reader,
/// <c>open_metadata</c>, finds in the packet every value the original's <c>/Info</c> held, and qpdf, under it, reads the
/// file with no warning (M03, slice 8; ADR 40).
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class Pdf20MetadataRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    public static TheoryData<string> DocumentsWithInfo =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable)];

    [Theory]
    [MemberData(nameof(DocumentsWithInfo))]
    public async Task Pikepdf_finds_in_xmp_every_value_info_held(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Pikepdf_finds_in_xmp_every_value_info_held)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var unreadable = await _pikepdf.CannotReadAsync(file);

        var written = output.PathOf($"pdf20-{file.Replace('/', '_')}");
        var expected = new List<(XmpPropertyInfo Property, string Value)>();

        using (var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            var result = document.Save(written, new PdfSaveOptions { Version = PdfOutputVersion.Pdf20, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
            var named = result.Diagnostics.Where(diagnostic => diagnostic.Code.Value is PdfDiagnosticCodes.WriteMetadataConflict or PdfDiagnosticCodes.WriteMetadataNotMoved).Select(diagnostic => diagnostic.Message).ToList();

            // A packet that cannot be added to leaves /Info whole, reported: nothing was carried.
            var unread = result.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataNotMoved && diagnostic.Message.StartsWith("The packet of the catalog's /Metadata", StringComparison.Ordinal));

            foreach (var property in unread ? Array.Empty<XmpPropertyInfo>() : XmpPropertyInfo.All)
            {
                // A value a conflict or a refusal names is held by the unit tests: XMP kept its own, or /Info its; an empty one is
                // not carried, XMP readers reading it as none. A value of white space alone is carried, but pikepdf's XML
                // parser drops an element's text of white space alone (lxml's remove_blank_text) and reads it empty.
                if (document.Info.Get(property.Key) is PdfString value && !string.IsNullOrWhiteSpace(value.ToText()) && !named.Any(message => message.Contains($"/{property.Key.Value}", StringComparison.Ordinal)))
                {
                    expected.Add((property, value.ToText()));
                }
            }
        }

        // A rewrite keeps the page tree or the catalog pikepdf could not find in the original: then it cannot read either.
        var unreadableWritten = unreadable is null ? null : await _pikepdf.CannotReadAsync(written);
        Assert.SkipWhen(unreadableWritten is not null, $"pikepdf cannot read {file} nor its rewrite: {unreadableWritten}");

        var description = await _pikepdf.DescribeAsync(written);
        description.Version.Should().Be("2.0");

        // An original pikepdf cannot open is one it cannot compare the rewrite with; the rewrite it still reads.
        if (unreadable is null)
        {
            var original = await _pikepdf.DescribeAsync(file);
            description.Warnings.Count.Should().BeLessThanOrEqualTo(original.Warnings.Count, $"qpdf repairs no more in {file} rewritten in 2.0 than in the original");
        }

        foreach (var (property, value) in expected)
        {
            var key = $"{{{property.Namespace}}}{property.Name}";
            description.Xmp.Should().ContainKey(key, $"{file}'s /{property.Key.Value} is in XMP");
            var read = description.Xmp[key];
            var text = read.ValueKind == JsonValueKind.Array ? string.Join("; ", read.EnumerateArray().Select(item => item.GetString())) : read.GetString();

            if (property.Form == XmpValueForm.Date && MetadataDate.TryParsePdf(value, out var date))
            {
                MetadataDate.TryParseXmp(text!, out var xmp).Should().BeTrue($"pikepdf reads a date in {file}'s xmp:{property.Name}: {text}");
                xmp.SameMoment(date).Should().BeTrue($"{file}'s /{property.Key.Value} {value} is the moment pikepdf reads, {text}");
            }
            else
            {
                text.Should().Be(value, $"pikepdf reads {file}'s /{property.Key.Value} in XMP");
            }
        }
    }

    [Fact]
    public async Task Pikepdf_reads_an_entry_brought_into_step_over_a_multilingual_title_and_a_creator_of_two_items()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        const string Packet = """
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">
            <dc:title><rdf:Alt><rdf:li xml:lang="x-default">Old</rdf:li><rdf:li xml:lang="fr">Ancien</rdf:li></rdf:Alt></dc:title>
            <dc:creator><rdf:Seq><rdf:li>A</rdf:li><rdf:li>B</rdf:li></rdf:Seq></dc:creator>
            </rdf:Description></rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """;
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>")
            .WithObject(4, "<< /Title (Old) /Author (A; B) >>")
            .Stream(5, "/Type /Metadata /Subtype /XML", Packet)
            .BuildClassic(1, trailerEntries: "/Info 4 0 R");
        var written = output.PathOf("metadata-multilingual-title.pdf");

        using (var document = new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken))
        {
            var info = document.Info!.Clone();
            info.Set(PdfName.Get("Title"), PdfString.FromText("New"));
            info.Set(PdfName.Get("Author"), PdfString.FromText("C; D"));
            document.SetInfo(info);
            _ = document.Save(written, cancellationToken: TestContext.Current.CancellationToken);
        }

        var description = await _pikepdf.DescribeAsync(written);
        description.Warnings.Should().BeEmpty();
        description.Xmp["{http://purl.org/dc/elements/1.1/}title"].GetString().Should().Be("New", "the x-default item holds /Title");
        description.Xmp["{http://purl.org/dc/elements/1.1/}creator"].EnumerateArray().Select(item => item.GetString()).Should().Equal("C", "D");
    }
}
