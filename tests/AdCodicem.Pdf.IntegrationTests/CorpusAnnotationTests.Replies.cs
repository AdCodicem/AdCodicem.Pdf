using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Notes, answers and review states, as pdf.js, MuPDF and poppler read and draw them.</summary>
[Collection(PythonRefereeCollection.Name)]
public partial class CorpusAnnotationTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, RefereeOutput output) : IClassFixture<PdfJsRefereeContainer>
{
    private static readonly string[] Answerable =
    [
        "documents/invoice/chromium-invoice-fr.pdf",
        "documents/contract/chromium-contract-fr.pdf",
        "vendor/uk-ogl/word2019-ccs-contract-schedule.pdf",
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf",
        "vendor/pdf-association/handwritten-compacted-syntax.pdf",
    ];

    private static readonly PdfReviewState[] States =
    [
        PdfReviewState.Accepted, PdfReviewState.Rejected, PdfReviewState.Cancelled, PdfReviewState.Completed,
        PdfReviewState.None, PdfReviewState.Marked, PdfReviewState.Unmarked,
    ];

    [Fact]
    public async Task Replies_and_review_states_read_as_viewers_read_them()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var wrote = new List<IReadOnlyList<Answered>>();
        var paths = new List<string>();

        foreach (var file in Answerable)
        {
            var path = output.PathOf($"replies-{Path.GetFileName(file)}");
            wrote.Add(Answer(file, path));
            paths.Add(path);
        }

        var views = await new PdfJsReferee(viewer).AnswerAsync("replies", [.. paths]);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", ["replies", .. paths.Select(referee.Map)]);
        exitCode.Should().Be(0, stderr);
        using var read = JsonDocument.Parse(stdout);

        for (var at = 0; at < paths.Count; at++)
        {
            var ours = wrote[at].Select(answer => answer.Object).ToHashSet();
            Read(views[at].GetProperty("notes")).Should().BeEquivalentTo(wrote[at], $"pdf.js reads {Answerable[at]}");
            Read(read.RootElement[at]).Should().BeEquivalentTo(wrote[at], $"MuPDF reads {Answerable[at]}");

            List<Answered> Read(JsonElement notes) =>
                [.. notes.EnumerateArray().Select(note => note.Deserialize<Answered>(JsonSerializerOptions.Web)!).Where(note => ours.Contains(note.Object))];
        }
    }

    [Fact]
    public async Task A_note_is_drawn_the_same_answered_or_not()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var pages = new List<AnnotatedPage>();
        var pictures = new List<string>();

        foreach (var file in Answerable)
        {
            foreach (var kind in (string[])["alone", "answered"])
            {
                var path = output.PathOf($"note-{kind}-{Path.GetFileName(file)}");
                _ = Answer(file, path, isAnswered: kind == "answered");
                pages.Add(new AnnotatedPage(path, (PdfPageIndex)0, []));
                pictures.AddRange([referee.Map(path), $"{RefereeOutput.MountPoint}/{Path.GetFileName(path)}.ppm"]);
            }
        }

        _ = await AnnotationRendering.CompareAsync(referee, viewer, output, "note-answered", pages);
        var (exitCode, _, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", ["picture", .. pictures]);
        exitCode.Should().Be(0, stderr);

        for (var at = 0; at < pages.Count; at += 2)
        {
            var file = Answerable[at / 2];
            var alone = await DrawnAsync(at);
            (await DrawnAsync(at + 1)).Should().Equal(alone, $"pdf.js draws nothing of what answers the note of {file}");
            (await DrawnAsync(at, "plain")).Should().NotEqual(alone, $"pdf.js draws the note of {file}");
            (await PictureAsync(at + 1)).Should().Equal(await PictureAsync(at), $"MuPDF draws nothing of what answers the note of {file}");
        }

        Task<byte[]> DrawnAsync(int at, string name = "drawn") => File.ReadAllBytesAsync(output.PathOf(string.Create(CultureInfo.InvariantCulture, $"note-answered-{at}-{name}.png")), token);

        Task<byte[]> PictureAsync(int at) => File.ReadAllBytesAsync($"{pages[at].Path}.ppm", token);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public async Task A_note_we_put_is_upright_and_at_its_corner_in_poppler_and_in_mupdf(int degrees)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var name = string.Create(CultureInfo.InvariantCulture, $"note-put-{degrees}");
        var path = output.PathOf($"{name}.pdf");
        var blank = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 400] /Rotate {degrees} >>");

        using (var document = new PdfReader().Open(blank.BuildClassic(rootNumber: 1), cancellationToken: token))
        {
            // The arrow of an insertion, whose top is a point and whose foot is as wide as it is.
            _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfNote.At(60, 300, note => note.Showing(PdfNoteIcon.Insert)));
            _ = document.Save(path, cancellationToken: token);
        }

        // Where the icon's upper left corner is on the page as it is shown.
        var (left, top) = degrees switch
        {
            90 => (300, 60),
            180 => (180, 300),
            270 => (100, 180),
            _ => (60, 100),
        };

        foreach (var (viewer, command) in new Dictionary<string, string[]>
        {
            ["poppler"] = ["pdftoppm", "-r", "72", "-singlefile", referee.Map(path), $"{RefereeOutput.MountPoint}/{name}-poppler"],
            ["mupdf"] = [PythonRefereeContainer.Python, "-I", $"{PythonRefereeContainer.ScriptsMount}/pymupdf_referee.py", "picture", referee.Map(path), $"{RefereeOutput.MountPoint}/{name}-mupdf.ppm"],
        })
        {
            var (exitCode, _, stderr) = await referee.RunAsync(command);
            exitCode.Should().Be(0, stderr);
            var rows = InkOf(await File.ReadAllBytesAsync(output.PathOf($"{name}-{viewer}.ppm"), token));

            rows.Should().NotBeEmpty($"{viewer} shows the note");
            rows[0].Row.Should().BeInRange(top, top + 6, viewer);
            rows[^1].Row.Should().BeInRange(top + 12, top + 20, viewer);
            rows.Min(row => row.First).Should().BeInRange(left, left + 6, viewer);
            rows.Max(row => row.Last).Should().BeInRange(left + 12, left + 20, viewer);
            (rows[^1].Last - rows[^1].First).Should().BeGreaterThan(2 * (rows[0].Last - rows[0].First + 1), $"{viewer} shows it upright, its point up");
        }
    }

    /// <summary>The rows of a binary PPM with something drawn, and where it starts and ends.</summary>
    private static List<(int Row, int First, int Last)> InkOf(byte[] image)
    {
        var header = System.Text.Encoding.ASCII.GetString(image, 0, 40).Split((char[])[' ', '\n'], 5);
        var (width, height) = (int.Parse(header[1], CultureInfo.InvariantCulture), int.Parse(header[2], CultureInfo.InvariantCulture));
        var pixels = image.AsSpan(image.Length - (width * height * 3));
        var rows = new List<(int Row, int First, int Last)>();

        for (var row = 0; row < height; row++)
        {
            var line = pixels.Slice(row * width * 3, width * 3);
            var first = line.IndexOfAnyExceptInRange((byte)200, (byte)255);

            if (first >= 0)
            {
                rows.Add((row, first / 3, line.LastIndexOfAnyExceptInRange((byte)200, (byte)255) / 3));
            }
        }

        return rows;
    }

    /// <summary>Puts a note on the first page of a document, two answers and an answer to the first, and every state, and tells what a reader should say.</summary>
    private static List<Answered> Answer(string file, string path, bool isAnswered = true)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        var annotator = new PdfAnnotator();
        var note = annotator.Add(document, (PdfPageIndex)0, PdfNote.At(60, 60, builder => builder.Showing(PdfNoteIcon.Help).Saying("Le délai est-il tenu ?")));

        if (!isAnswered)
        {
            _ = document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
            return [Of(note, null)];
        }

        var first = annotator.Reply(document, note, reply => reply.Saying("Oui, voir l'annexe.").By("Référent"));
        List<Answered> wrote =
        [
            Of(note, null),
            Of(first, note),
            Of(annotator.Reply(document, note, reply => reply.Saying("À confirmer.")), note),
            Of(annotator.Reply(document, first, reply => reply.Saying("Merci.")), first),
        ];

        foreach (var state in States)
        {
            wrote.Add(Of(annotator.Review(document, note, state), note) with
            {
                State = state.Value,
                Model = state == PdfReviewState.Marked || state == PdfReviewState.Unmarked ? "Marked" : "Review",
            });
        }

        // One of the documents is signed, which an update alone leaves as it is.
        _ = document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        return wrote;

        static Answered Of(PdfAnnotation annotation, PdfAnnotation? parent) =>
            new((int)annotation.Page, annotation.Id!.Value.Number, annotation.Contents ?? string.Empty, parent?.Id!.Value.Number, parent is null ? null : "R");
    }

    /// <summary>A note as a referee reads it.</summary>
    private sealed record Answered(int Page, int Object, string Text, int? Answers, string? Relation)
    {
        public string? State { get; init; }

        public string? Model { get; init; }
    }
}
