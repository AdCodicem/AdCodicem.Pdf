using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts files the writer produced from objects built here to qpdf, running in a container: <c>qpdf --check</c> finds no
/// syntax or stream encoding error and counts the pages written (M03, slice 2).
/// </summary>
/// <remarks>
/// The files hold what the writer writes in every shape: streams of known length, made on the fly and compressed on the
/// fly, an object table past the writer's first allocation, both header versions. qpdf reads the table as written, and
/// says so — it reports a table it had to rebuild —, so a passing check is also the table's offsets checked.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class WriterRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Theory]
    [InlineData("1.7", 1, false)]
    [InlineData("2.0", 3, false)]
    [InlineData("1.7", 250, true)]
    public async Task A_written_file_passes_qpdf_check(string version, int pages, bool compress)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var name = string.Create(CultureInfo.InvariantCulture, $"writer-{version}-{pages}-{compress}.pdf");
        var written = output.PathOf(name);
        await File.WriteAllBytesAsync(written, Write(version, pages, compress), TestContext.Current.CancellationToken);
        var path = referee.Map(written);

        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", path);
        check.Should().Be(0, $"qpdf --check passes {name}: {stdout} {stderr}");
        stdout.Should().Contain("No syntax or stream encoding errors found");
        (stdout + stderr).Should().NotContainEquivalentOf("warning");

        var (count, npages, _) = await referee.RunAsync("qpdf", "--show-npages", path);
        count.Should().Be(0);
        npages.Trim().Should().Be(pages.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// A catalog, a page tree of <paramref name="pages"/> pages, each with three content streams — known length, made on
    /// the fly, made on the fly and compressed when <paramref name="compress"/> —, and the trailer.
    /// </summary>
    private static byte[] Write(string version, int pages, bool compress)
    {
        var file = new MemoryStream();

        using (var writer = new PdfWriter(file, version))
        {
            var catalog = writer.Reserve();
            var tree = writer.Reserve();
            var kids = new PdfArray(pages);
            var pageIds = new PdfObjectId[pages];

            for (var i = 0; i < pages; i++)
            {
                pageIds[i] = writer.Reserve();
                kids.Add(new PdfReference(pageIds[i]));
            }

            writer.WriteObject(catalog, Dictionary((PdfName.Type, PdfName.Catalog), (PdfName.Pages, new PdfReference(tree))));
            writer.WriteObject(tree, Dictionary((PdfName.Type, PdfName.Pages), (PdfName.Kids, kids), (PdfName.Count, PdfInteger.Create(pages))));

            for (var i = 0; i < pages; i++)
            {
                var known = writer.Reserve();
                var made = writer.Reserve();
                var squeezed = writer.Reserve();

                writer.WriteObject(pageIds[i], Dictionary(
                    (PdfName.Type, PdfName.Page),
                    (PdfName.Parent, new PdfReference(tree)),
                    (PdfName.MediaBox, new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), PdfInteger.Create(612), PdfInteger.Create(792)])),
                    (PdfName.Contents, new PdfArray([new PdfReference(known), new PdfReference(made), new PdfReference(squeezed)]))));

                writer.WriteStream(known, new PdfDictionary(), "0 0 m 100 100 l S\n"u8);

                var data = writer.BeginStream(made, new PdfDictionary(), length: null, compress: false);
                data.Write("1 0 0 1 10 10 cm\n"u8);
                writer.EndStream();

                data = writer.BeginStream(squeezed, new PdfDictionary(), length: null, compress);

                for (var line = 0; line < 100; line++)
                {
                    data.Write("10 10 m 200 200 l S\n"u8);
                }

                writer.EndStream();
            }

            writer.Finish(Dictionary((PdfName.Root, new PdfReference(catalog))));
        }

        return file.ToArray();
    }

    private static PdfDictionary Dictionary(params (PdfName Key, PdfObject Value)[] entries)
    {
        var dictionary = new PdfDictionary();

        foreach (var (key, value) in entries)
        {
            dictionary.Set(key, value);
        }

        return dictionary;
    }
}
