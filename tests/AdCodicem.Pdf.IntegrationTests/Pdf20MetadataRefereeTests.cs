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
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.Unsupported is null && document.Expect.CatalogRecoverable)];

    [Theory]
    [MemberData(nameof(DocumentsWithInfo))]
    public async Task Pikepdf_finds_in_xmp_every_value_info_held(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = output.PathOf($"pdf20-{file.Replace('/', '_')}");
        var expected = new List<(XmpPropertyInfo Property, string Value)>();

        using (var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(Corpus.Get(file)), cancellationToken: TestContext.Current.CancellationToken))
        {
            var result = document.Save(written, new PdfSaveOptions { Version = PdfOutputVersion.Pdf20, AllowInvalidatingSignatures = true }, cancellationToken: TestContext.Current.CancellationToken);
            var named = result.Diagnostics.Where(diagnostic => diagnostic.Code is PdfDiagnosticCodes.WriteMetadataConflict or PdfDiagnosticCodes.WriteMetadataNotMoved).Select(diagnostic => diagnostic.Message).ToList();

            foreach (var property in XmpPropertyInfo.All)
            {
                // A value a conflict or a refusal names is held by the unit tests: XMP kept its own, or /Info its; an empty one is
                // not carried, XMP readers reading it as none.
                if (document.Info.Get(property.Key) is PdfString value && value.Bytes.Length > 0 && !named.Any(message => message.Contains($"/{property.Key.Value}", StringComparison.Ordinal)))
                {
                    expected.Add((property, value.ToText()));
                }
            }
        }

        var description = await _pikepdf.DescribeAsync(written);

        description.Version.Should().Be("2.0");
        description.Warnings.Should().BeEmpty($"qpdf reads {file} rewritten in 2.0 with no repair");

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
}
