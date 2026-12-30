using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.Fonts.Registry;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>M08's seventh slice: how a document draws with the faces of a registry, whose files it opens itself.</summary>
public sealed class RegisteredFontProgramTests : IDisposable
{
    private static readonly PdfTextStyle Ten = PdfTextStyle.CreateBuilder().OfSize(10).Build();

    private readonly string _folder = Directory.CreateTempSubdirectory("fonts").FullName;

    private string Font => Path.Combine(_folder, "a.ttf");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(TestFonts.NotoSansLatin)]
    [InlineData(TestFonts.NotoSansCollectionWoff2)]
    public void Each_face_of_a_registry_is_embedded_as_it_is(string file)
    {
        var registry = new PdfFontRegistry(options => options.AddFont(TestFonts.PathOf(file)));

        foreach (var face in registry.Faces)
        {
            var written = Draw(registry, new PdfGlyphRun(face, "A", [new PdfGlyph(face.GlyphCount - 1, 0, 500)]));

            written.Should().MatchRegex($"/BaseFont /[A-Z]{{6}}\\+{face.PostScriptName}\\b").And.MatchRegex("/FontFile[23]");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_document_whose_registry_was_given_no_font_embeds_the_face_of_the_core_whatever_the_limits(bool isLimited)
    {
        var written = Encoding.Latin1.GetString(Stamp.Generate(
            new PdfGenerationOptions { Compress = false }, fonts => _ = isLimited ? fonts.Limit(limits => limits.CapFontLength(1_000)) : fonts));

        written.Should().MatchRegex("/BaseFont /[A-Z]{6}\\+LiberationSans\\b").And.Contain("/FontFile2");
    }

    [Fact]
    public void A_font_file_is_open_from_the_first_run_to_the_end_of_the_document()
    {
        var registry = Registered();
        var document = new GeneratedDocument(new MemoryStream(), PdfGenerationOptions.Default, registry);
        var page = document.AddPage(PdfPageSize.A4);
        IsOpen().Should().BeFalse();

        page.DrawGlyphs(RunOf(registry), 10, 10, Ten);

        IsOpen().Should().BeTrue();
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        IsOpen().Should().BeFalse();
    }

    [Fact]
    public void A_document_disposed_of_closes_its_font_files()
    {
        var registry = Registered();
        var generator = new PdfGenerator(PdfGenerationOptions.Default, registry);
        using var kept = generator.Begin(Stream.Null);
        using var left = generator.Begin(Stream.Null);
        kept.AddPage(PdfPageSize.A4).DrawGlyphs(RunOf(registry), 10, 10, Ten);
        left.AddPage(PdfPageSize.A4).DrawGlyphs(RunOf(registry), 10, 10, Ten);

        left.Dispose();
        left.Dispose();
        IsOpen().Should().BeTrue("a document disposed of twice gives its part back once");

        kept.Dispose();
        IsOpen().Should().BeFalse();
    }

    [Fact]
    public void Documents_that_are_never_finished_hold_one_file_between_them_until_they_are_collected()
    {
        var registry = Registered();
        Share(registry);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Draw(registry, RunOf(registry));
        var last = Abandon(registry);
        IsOpen().Should().BeTrue("the file is opened again");
        GC.KeepAlive(last);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        GeneratedDocument Abandon(PdfFontRegistry registry)
        {
            GeneratedDocument document;
            var left = 100;

            do
            {
                document = new GeneratedDocument(Stream.Null, PdfGenerationOptions.Default, registry);
                document.AddPage(PdfPageSize.A4).DrawGlyphs(RunOf(registry), 10, 10, Ten);
            }
            while (--left > 0);

            return document;
        }

        // A method of its own, whose locals the collection finds nowhere once it returned.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        void Share(PdfFontRegistry registry)
        {
            // A collection the other tests set off would close the file they share, and have the next open the one in its place.
            var held = Abandon(registry);
            IsOpen().Should().BeTrue();
            File.WriteAllBytes(Font + "x", File.ReadAllBytes(Font));
            File.Move(Font + "x", Font, overwrite: true);

            // The file opened first serves them all: the one in its place was never opened.
            Abandon(registry);
            IsOpen().Should().BeFalse();
            GC.KeepAlive(held);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_that_can_no_longer_be_read_is_opened_again_for_the_next_document(bool isCut)
    {
        var font = FontFile.Sound().ToArray();
        var first = new BrokenSource(font);
        var second = new BrokenSource(font);
        var sources = new Queue<BrokenSource>([first, second]);
        var shared = new SharedFontSource(sources.Dequeue);
        var guard = PdfLimitGuard.Default;
        var given = shared.Take(guard);
        shared.Take(guard).Font.Should().BeSameAs(first);
        (first.Left, first.IsBroken) = (isCut ? font.Length / 2 : font.Length, !isCut);

        var again = shared.Take(guard);

        again.Font.Should().BeSameAs(second);
        given.Dispose();
        first.IsDisposed.Should().BeFalse("another document has it");
        shared.Take(guard).Font.Should().BeSameAs(second);
    }

    [Fact]
    public void What_was_opened_last_is_shared_once_what_it_replaced_is_closed()
    {
        var font = FontFile.Sound().ToArray();
        var first = new BrokenSource(font);
        var second = new BrokenSource(font);
        var sources = new Queue<BrokenSource>([first, second]);
        var shared = new SharedFontSource(sources.Dequeue);
        var given = shared.Take(PdfLimitGuard.Default);
        first.IsBroken = true;
        using var again = shared.Take(PdfLimitGuard.Default);

        given.Dispose();

        first.IsDisposed.Should().BeTrue();
        using var next = shared.Take(PdfLimitGuard.Default);
        next.Font.Should().BeSameAs(second);
    }

    [Fact]
    public void A_font_past_the_length_limit_is_reported_by_each_document_that_draws_with_it()
    {
        File.WriteAllBytes(Font, TestFonts.Read(TestFonts.NotoSans));
        var registry = new PdfFontRegistry(options => options.AddFont(Font).Limit(limits => limits.CapFontLength(200_000)));
        var document = new GeneratedDocument(Stream.Null, PdfGenerationOptions.Default, registry);
        document.AddPage(PdfPageSize.A4).DrawGlyphs(RunOf(registry), 10, 10, Ten);

        document.Finish(cancellationToken: TestContext.Current.CancellationToken)
            .Diagnostics.Should().Contain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.LimitFontLength);
    }

    [Fact]
    public void A_file_two_documents_share_is_closed_with_the_last()
    {
        var registry = Registered();
        var documents = Enumerable.Range(0, 2).Select(_ => new GeneratedDocument(Stream.Null, PdfGenerationOptions.Default, registry)).ToArray();

        foreach (var document in documents)
        {
            document.AddPage(PdfPageSize.A4).DrawGlyphs(RunOf(registry), 10, 10, Ten);
        }

        _ = documents[0].Finish(cancellationToken: TestContext.Current.CancellationToken);
        documents[0].Fail();
        IsOpen().Should().BeTrue("a document closed twice gives its part back once");
        _ = documents[1].Finish(cancellationToken: TestContext.Current.CancellationToken);
        IsOpen().Should().BeFalse();
    }

    [Fact]
    public void What_is_wrong_with_a_glyph_is_reported_with_the_name_of_its_font_and_what_the_registry_said_is_not_again()
    {
        // A composite glyph whose component has no such glyph; a checksum that is wrong.
        File.WriteAllBytes(Font, With(FontFile.Font(true, [], [0, 1, 0, 0]).ToArray(), "head", 41));
        var registry = Registered();
        var known = registry.Diagnostics.Count;
        registry.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.FontProgramChecksumMismatch);
        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, PdfGenerationOptions.Default, registry);
        document.AddPage(PdfPageSize.A4).DrawGlyphs(RunOf(registry), 10, 10, Ten);

        var report = document.Finish(cancellationToken: TestContext.Current.CancellationToken);

        report.Diagnostics.Should().NotBeEmpty().And.OnlyContain(diagnostic => diagnostic.Diagnostic.Message.StartsWith("Test", StringComparison.Ordinal));
        report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.FontProgramChecksumMismatch);
        registry.Diagnostics.Should().HaveCount(known);
    }

    [Fact]
    public void A_document_kept_after_its_end_keeps_no_font()
    {
        var source = new BrokenSource(FontFile.Sound().ToArray());
        var document = Finished(source);
        GC.Collect();

        source.Opened!.TryGetTarget(out _).Should().BeFalse();
        GC.KeepAlive(document);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static GeneratedDocument Finished(BrokenSource source)
        {
            var document = new GeneratedDocument(Stream.Null, PdfGenerationOptions.Default, source);
            document.AddPage(PdfPageSize.A4).DrawGlyphs(new PdfGlyphRun(source.Face, "A", [new PdfGlyph(1, 0, 500)]), 10, 10, Ten);
            _ = document.Finish();
            return document;
        }
    }

    [Fact]
    public void A_document_whose_font_cannot_be_read_further_has_failed()
    {
        var source = new BrokenSource(FontFile.Font(true, [], FontFile.Simple(0, 0, 500, 500)).ToArray());
        var document = new GeneratedDocument(Stream.Null, PdfGenerationOptions.Default, source);
        var page = document.AddPage(PdfPageSize.A4);
        var run = new PdfGlyphRun(source.Face, "A", [new PdfGlyph(1, 0, 500)]);
        page.DrawGlyphs(new PdfGlyphRun(source.Face, "", []), 10, 10, Ten);
        source.IsBroken = true;

        FluentActions.Invoking(() => page.DrawGlyphs(run, 10, 10, Ten)).Should().Throw<IOException>();

        source.IsDisposed.Should().BeTrue();
        FluentActions.Invoking(() => page.DrawGlyphs(run, 10, 10, Ten)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => document.Finish()).Should().Throw<InvalidOperationException>().WithMessage("*failed*");
    }

    [Fact]
    public void The_file_of_a_web_font_is_closed_once_it_is_decoded()
    {
        File.WriteAllBytes(Font, TestFonts.Read(TestFonts.NotoSansLatinWoff));
        var registry = Registered();
        var document = new GeneratedDocument(new MemoryStream(), PdfGenerationOptions.Default, registry);

        document.AddPage(PdfPageSize.A4).DrawGlyphs(RunOf(registry), 10, 10, Ten);

        IsOpen().Should().BeFalse();
        FluentActions.Invoking(() => document.Finish()).Should().NotThrow();
    }

    [Fact]
    public void A_font_file_is_closed_when_the_document_fails()
    {
        var registry = Registered();
        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, PdfGenerationOptions.Default, registry);
        document.AddPage(PdfPageSize.A4).DrawGlyphs(RunOf(registry), 10, 10, Ten);
        output.Close();

        FluentActions.Invoking(() => document.Finish()).Should().Throw<ObjectDisposedException>();

        IsOpen().Should().BeFalse();
    }

    [Fact]
    public void A_face_of_another_registry_is_refused()
    {
        var registry = Registered();
        var other = Registered();

        FluentActions.Invoking(() => Draw(registry, RunOf(other))).Should().Throw<ArgumentException>().WithMessage("*not one of the registry's*");
    }

    [Theory]
    [InlineData("glyphs")]
    [InlineData("units")]
    [InlineData("box")]
    [InlineData("length")]
    [InlineData("cut")]
    [InlineData("no outlines")]
    [InlineData("no font")]
    public void A_font_file_that_changed_is_refused_and_closed_before_anything_is_drawn(string change)
    {
        var registry = Registered();
        var run = RunOf(registry);
        var font = File.ReadAllBytes(Font);
        File.WriteAllBytes(Font, change switch
        {
            "box" => With(font, "head", 41),
            "length" => [.. font, 0],
            "cut" => font[..^1],
            "glyphs" => With(font, "maxp", 5),
            "units" => With(font, "head", 19),
            "no outlines" => WithoutOutlines(font),
            _ => new byte[100],
        });

        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, new PdfGenerationOptions { Compress = false }, registry);
        var page = document.AddPage(PdfPageSize.A4);
        FluentActions.Invoking(() => page.DrawGlyphs(run, 10, 10, Ten)).Should().Throw<PdfFontFormatException>();

        IsOpen().Should().BeFalse();
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        Encoding.Latin1.GetString(output.ToArray()).Should().NotContain("BT\n").And.NotContain("/Type0");
    }

    [Fact]
    public void A_text_whose_font_file_is_gone_once_it_is_begun_fails_the_document()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets no program delete a file that is open.");
        File.WriteAllBytes(Font, FaceFile.Of("Latin", "a").ToArray());
        var large = FaceFile.Of("Russian", "в");
        large["cmap"] = [.. large["cmap"], .. new byte[33 * 1024 * 1024]];
        var registry = new PdfFontRegistry(options => options.AddFont(Font).AddFont(large.ToArray()));
        var style = PdfTextStyle.CreateBuilder().InFamily(registry.Faces[0].Family!.Value).OfSize(10).Build();
        var document = new GeneratedDocument(new MemoryStream(), PdfGenerationOptions.Default, registry);
        var page = document.AddPage(PdfPageSize.A4);
        page.DrawText("a", 10, 10, style);
        File.Delete(Font);

        // The box of a letter no font has is the first font's, whose measures the second, as large as what the registry keeps, took the place of.
        FluentActions.Invoking(() => page.DrawText("Жв", 10, 10, style)).Should().Throw<FileNotFoundException>();

        FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4)).Should().Throw<InvalidOperationException>().WithMessage("The document failed earlier*");
    }

    [Theory]
    [InlineData("text")]
    [InlineData("block")]
    [InlineData("glyphs")]
    [InlineData("first text")]
    [InlineData("text not measured")]
    [InlineData("block not measured")]
    [InlineData("first glyphs")]
    [InlineData("finish")]
    [InlineData("finish later")]
    public async Task A_font_file_cut_while_a_document_draws_with_it_fails_the_document(string at)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets no program cut a file that is open.");
        File.WriteAllBytes(Font, TestFonts.Read(TestFonts.NotoSans));
        var registry = Registered();
        var style = PdfTextStyle.CreateBuilder().InFamily(registry.Faces[0].Family!.Value).OfSize(10).Build();

        // Measured before, a text finds the cut as the document draws; else, as its font is opened again to measure it.
        var isMeasured = !at.EndsWith("not measured", StringComparison.Ordinal);
        _ = isMeasured ? registry.Measure("AB", style) : 0;
        var run = new PdfGlyphRun(registry.Faces[0], "B", [new PdfGlyph(37, 0, 500)]);
        var document = new GeneratedDocument(new MemoryStream(), PdfGenerationOptions.Default, registry);
        var page = document.AddPage(PdfPageSize.A4);

        // A run of nothing opens the font, and asks it for no advance.
        page.DrawGlyphs(new PdfGlyphRun(registry.Faces[0], "", []), 10, 10, Ten);

        if (isMeasured && !at.StartsWith("first", StringComparison.Ordinal))
        {
            page.DrawText("A", 10, 10, style);
        }

        using (var file = File.Open(Font, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            file.SetLength(2_000);
        }

        await FluentActions.Awaiting(async () =>
        {
            switch (at)
            {
                case "text" or "first text" or "text not measured":
                    page.DrawText("B", 10, 10, style);
                    break;
                case "block" or "block not measured":
                    _ = page.DrawText("B", new PdfRectangle(0, 0, 100, 100), style);
                    break;
                case "glyphs" or "first glyphs":
                    page.DrawGlyphs(run, 10, 10, Ten);
                    break;
                case "finish":
                    _ = document.Finish();
                    break;
                default:
                    _ = await document.FinishAsync();
                    break;
            }
        }).Should().ThrowAsync<PdfFontFormatException>().WithMessage(isMeasured ? "*shorter than when it was opened*" : "*not as long as*");

        FluentActions.Invoking(() => document.Finish()).Should().Throw<InvalidOperationException>().WithMessage("*failed*");
        IsOpen().Should().BeFalse();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(20, false)]
    [InlineData(300, false)]
    [InlineData(12, true)]
    public void A_font_cut_as_it_is_opened_is_refused(int left, bool isCollection)
    {
        var source = new BrokenSource(isCollection ? FaceFile.Collection(FontFile.Sound()) : FontFile.Sound().ToArray()) { Left = left };

        FluentActions.Invoking(() => PdfFontProgram.Open(source, PdfLimitGuard.Default, new PdfDiagnostics())).Should().Throw<PdfFontFormatException>().WithMessage("*shorter*");
    }

    [Fact]
    public void Every_table_read_of_a_font_cut_since_it_was_opened_refuses_it()
    {
        var font = FontFile.Font(true, [], FontFile.Simple(0, 0, 500, 500)).ToArray();
        var reads = new (string Name, Action<PdfFontProgram> Read)[]
        {
            ("hmtx", program => program.AdvanceOf(1)),
            ("cmap", program => program.GlyphOf('A')),
            ("loca", program => _ = program.Outlines),
            ("name", program => program.CopyOf(FontTag.Name)),
            ("glyf", program => program.BoxOf(1)),
        };

        foreach (var (name, read) in reads)
        {
            var source = new BrokenSource(font);
            var diagnostics = new PdfDiagnostics();
            var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics);
            _ = name == "glyf" ? program.Outlines : null;
            program.IsSourceWhole.Should().BeTrue();
            source.Left = 12;

            FluentActions.Invoking(() => read(program)).Should().Throw<PdfFontFormatException>(name);

            program.IsSourceWhole.Should().BeFalse();
            diagnostics.Should().BeEmpty("what the file lacks is no damage of the font");
        }
    }

    [Fact]
    public void A_font_file_that_is_gone_is_an_error_of_reading()
    {
        var registry = Registered();
        File.Delete(Font);

        FluentActions.Invoking(() => Draw(registry, RunOf(registry))).Should().Throw<IOException>();
    }

    [Fact]
    public async Task Documents_drawn_at_once_with_a_registry_are_each_as_one_drawn_alone()
    {
        var registry = Registered();
        var alone = Draw(registry, RunOf(registry));

        var together = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Draw(registry, RunOf(registry)))));

        together.Should().OnlyContain(written => written == alone);
    }

    private static PdfGlyphRun RunOf(PdfFontRegistry registry) => new(registry.Faces[0], "A", [new PdfGlyph(1, 0, 500)]);

    private static string Draw(PdfFontRegistry registry, PdfGlyphRun run)
    {
        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, new PdfGenerationOptions { Compress = false }, registry);
        document.AddPage(PdfPageSize.A4).DrawGlyphs(run, 10, 10, Ten);
        _ = document.Finish();
        return Encoding.Latin1.GetString(output.ToArray());
    }

    private PdfFontRegistry Registered()
    {
        if (!File.Exists(Font))
        {
            File.WriteAllBytes(Font, FontFile.Sound().ToArray());
        }

        return new PdfFontRegistry(options => options.AddFont(Font));
    }

    /// <summary>Gives <paramref name="font"/>, as long as it is, with one more in a byte of a table.</summary>
    private static byte[] With(byte[] font, string table, int place)
    {
        var entry = font.AsSpan().IndexOf(Encoding.ASCII.GetBytes(table));
        font[(int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(entry + 8)) + place]++;
        return font;
    }

    /// <summary>Gives <paramref name="font"/>, as long as it is, with its outlines under a name no reader knows.</summary>
    private static byte[] WithoutOutlines(byte[] font)
    {
        font[font.AsSpan().IndexOf("glyf"u8) + 3]++;
        return font;
    }

    /// <summary>Tells whether something holds the font file: what opens it shares it for reading alone.</summary>
    private bool IsOpen()
    {
        try
        {
            using var file = File.Open(Font, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    /// <summary>A font read from what stops answering.</summary>
    private sealed class BrokenSource(byte[] font) : PdfFileSource, IFontProgramSource
    {
        public PdfFontFace Face => field ??= FontPrograms.Open(font).Program.ReadFace();

        public bool IsBroken { get; set; }

        /// <summary>Gets or sets how many bytes are left of the font, whose length stays what it was.</summary>
        public int Left { get; set; } = font.Length;

        public bool IsDisposed { get; private set; }

        public WeakReference<OpenedFont>? Opened { get; private set; }

        public override long Length => font.Length;

        public override int Read(long offset, Span<byte> buffer) => IsBroken ? throw new IOException("The network is gone.") : FromMemory(font.AsMemory(0, Left)).Read(offset, buffer);

        public OpenedFont Open(PdfFontFace face)
        {
            var reports = new PdfDiagnostics();
            var program = PdfFontProgram.Open(this, PdfLimitGuard.Default, reports);
            _ = program.AdvanceOf(0);
            var opened = new OpenedFont(program, reports, this);
            Opened = new WeakReference<OpenedFont>(opened);
            return opened;
        }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
