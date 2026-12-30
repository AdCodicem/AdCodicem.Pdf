using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Notes on a page shown turned, held to poppler, which keeps a note upright whatever its flags, as ISO 32000-1, 12.5.6.4 asks: once the
/// page is written as it is shown, it is drawn alike (#1377). pdf.js keeps them upright too, but hangs them from another corner of a page
/// turned; PDFium turns those without the flag with the page.
/// </summary>
[Collection(RefereeCollection.Name)]
public class UprightNotePopplerRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    /// <summary>How much of a color may differ, of 255: a rounding of coordinates changes what the edges mix, never a whole pixel.</summary>
    private const int Tolerance = 64;

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public async Task Flattening_rotation_leaves_notes_where_poppler_shows_them(int degrees)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        const string Appearance = "1 0 0 rg 0 0 40 20 re f 0 0.6 0 rg 0 10 10 10 re f";
        const string Note = "/Type /Annot /Subtype /Text /Contents (n) /C [1 0 0]";
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"""
                << /Type /Page /Parent 2 0 R /MediaBox [0 0 240 400] /Rotate {degrees} /Annots [
                << {Note} /F 4 /Rect [60 300 100 320] /AP << /N 4 0 R >> >> << {Note} /F 20 /Rect [60 200 100 220] /AP << /N 4 0 R >> >>
                << {Note} /F 4 /Rect [140 300 180 320] >> << {Note} /F 20 /Rect [140 200 180 220] >>] >>
                """)
            .WithObject(4, $"<< /Type /XObject /Subtype /Form /BBox [0 0 40 20] /Length {Appearance.Length} >>\nstream\n{Appearance}\nendstream");
        var (path, flat) = (output.PathOf($"notes-{degrees}.pdf"), output.PathOf($"notes-{degrees}-flat.pdf"));
        await File.WriteAllBytesAsync(path, builder.BuildClassic(rootNumber: 1), token);

        using (var document = new PdfReader().Open(path, cancellationToken: token))
        {
            document.Pages.FlattenRotation();
            _ = document.Save(flat, cancellationToken: token);
        }

        var shown = await ShownAsync(path);
        shown.AsSpan().IndexOf((ReadOnlySpan<byte>)[255, 0, 0, 255, 0, 0]).Should().BePositive("poppler shows the notes");
        (await ShownAsync(flat)).Zip(shown, (now, was) => Math.Abs(now - was)).Should().HaveCount(shown.Length).And.OnlyContain(difference => difference <= Tolerance, "poppler draws the page as it did");

        async Task<byte[]> ShownAsync(string document)
        {
            var name = Path.GetFileNameWithoutExtension(document);
            var (exitCode, _, stderr) = await referee.RunAsync("pdftoppm", "-r", "72", "-singlefile", referee.Map(document), $"{RefereeOutput.MountPoint}/{name}");
            exitCode.Should().Be(0, stderr);
            return await File.ReadAllBytesAsync(output.PathOf($"{name}.ppm"), token);
        }
    }
}
