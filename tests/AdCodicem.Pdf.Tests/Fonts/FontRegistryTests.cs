using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Registry;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What a registry holds of the fonts it is given: which faces, under which names, what it leaves out and says of them.</summary>
public sealed class FontRegistryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fonts").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void A_font_is_registered_from_a_path_bytes_or_a_stream_as_the_same_face()
    {
        var path = TestFonts.PathOf(TestFonts.NotoSansLatin);
        using var stream = File.OpenRead(path);

        var registry = new PdfFontRegistry(options => options.AddFont(path).AddFont(File.ReadAllBytes(path)).AddFont(stream));

        registry.Faces.Should().HaveCount(3);
        registry.Faces.Should().OnlyContain(face => face.PostScriptName == "NotoSans-Regular" && face.GlyphCount == registry.Faces[0].GlyphCount);
        registry.Diagnostics.Should().HaveCount(2).And.OnlyContain(report => report.Code == PdfDiagnosticCode.FontRegistryDuplicateFace && report.Severity == PdfDiagnosticSeverity.Information);
        registry.Diagnostics[0].Message.Should().StartWith("font 1 in memory: ").And.Contain("'Noto Sans' Regular");
        registry.Resolve("a", Asking("Noto Sans"))[0].Face.Should().BeSameAs(registry.Faces[0]);
    }

    [Fact]
    public void A_collection_gives_each_of_its_faces()
    {
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Collection(FaceFile.Of("One", "a"), FaceFile.Of("Two", "b")))
            .AddFont(TestFonts.PathOf(TestFonts.NotoSansCollectionWoff2)));

        registry.Faces.Take(2).Select(face => face.Family).Should().Equal((PdfFontFamily)"One", (PdfFontFamily)"Two");
        registry.Faces.Should().HaveCountGreaterThan(3);
        registry.Measure("b", InFamily("Two")).Should().BeApproximately(12 * 0.501, 1e-9);
        double.IsPositive(registry.Measure("a", PdfTextStyle.Default with { Font = PdfTextFont.OfFamily(registry.Faces[^1].Family!.Value) })).Should().BeTrue();
    }

    [Fact]
    public void A_face_answers_to_every_name_it_has_in_any_language_and_case()
    {
        var font = FaceFile.Of("Gothic", "a").With("name", FontFile.Name((3, 1, 0x409, 1, "Gothic"), (3, 1, 0x411, 1, "ゴシック")));
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("First", "a").ToArray()).AddFont(font.ToArray()));

        foreach (var name in new[] { "Gothic", "GOTHIC", "ゴシック" })
        {
            registry.Resolve("a", Asking(name))[0].Face.Should().BeSameAs(registry.Faces[1], name);
        }

        registry.Resolve("a", Asking("Goth"))[0].Face.Should().BeSameAs(registry.Faces[0]);
    }

    [Fact]
    public void What_the_application_says_of_a_font_is_taken_over_what_it_says()
    {
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("Real", "a").ToArray(), font => font.KnownAs((PdfFontFamily)"Alias").OfWeight(PdfFontWeight.Bold).OfWidth(PdfFontWidth.Condensed).Italic())
            .AddFont(FaceFile.Of("Other", "a").ToArray()));

        var face = registry.Faces[0];
        (face.Family, face.Weight, face.Width, face.Slope).Should().Be(((PdfFontFamily)"Alias", PdfFontWeight.Bold, PdfFontWidth.Condensed, PdfFontSlope.Italic));
        face.FamilyNames.Should().Equal((PdfFontFamily)"Alias");
        face.PostScriptName.Should().Be(registry.Faces[1].PostScriptName);
        (face.UnitsPerEm, face.GlyphCount, face.Ascender, face.Coverage).Should().Be((1000, FontFile.GlyphCount, registry.Faces[1].Ascender, face.Coverage));
        registry.Resolve("a", Asking("Alias"))[0].Face.Should().BeSameAs(face);
        registry.Resolve("a", Asking("Real"))[0].Face.Should().BeSameAs(face, "the first face of all draws what no family asked for does");
        new PdfFontRegistry(options => options.AddFont(FaceFile.Of("X", "b").ToArray()).AddFont(FaceFile.Of("Real", "a").ToArray(), font => font.KnownAs((PdfFontFamily)"Alias")))
            .Resolve("\u0001", Asking("Real"))[0].Face.Family.Should().Be((PdfFontFamily)"X");
    }

    [Fact]
    public void A_folder_gives_its_fonts_and_those_within_it_in_the_order_of_their_paths()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "b", "deep"));
        Write("c.ttf", "C");
        Write("B.OTF", "B");
        Write("b/deep/z.ttc", "Z");
        Write("a.txt", "Text");
        File.WriteAllText(Path.Combine(_folder, "d.woff"), "no font");
        File.Copy(TestFonts.PathOf(TestFonts.NotoSansLatinWoff2), Path.Combine(_folder, "e.woff2"));

        var registry = new PdfFontRegistry(options => options.AddFolder(_folder));

        registry.Faces.Select(face => face.Family!.Value.Value).Should().Equal("B", "Z", "C", "Noto Sans");
        var report = registry.Diagnostics.Should().ContainSingle().Subject;
        (report.Code, report.Severity).Should().Be((PdfDiagnosticCode.FontRegistryFileSkipped, PdfDiagnosticSeverity.Warning));
        report.Message.Should().StartWith(Path.Combine(_folder, "d.woff") + ": ").And.EndWith("It is left out.");
    }

    [Fact]
    public void A_folder_that_leads_back_to_itself_is_read_once()
    {
        Write("a.ttf", "A");
        Directory.CreateSymbolicLink(Path.Combine(_folder, "loop"), _folder);

        new PdfFontRegistry(options => options.AddFolder(_folder)).Faces.Should().ContainSingle();
    }

    [Fact]
    public void A_file_of_a_folder_past_the_limit_is_left_out_under_its_code()
    {
        File.Copy(TestFonts.PathOf(TestFonts.NotoSansLatinWoff2), Path.Combine(_folder, "a.woff2"));
        Write("b.ttf", "B");

        var registry = new PdfFontRegistry(options => options.AddFolder(_folder).Limit(limits => limits.CapFontLength(9000)));

        registry.Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"B");
        registry.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.LimitFontLength).Which.Message.Should().Contain("a.woff2: ");
        FluentActions.Invoking(() => new PdfFontRegistry(options => options.AddFont(Path.Combine(_folder, "a.woff2")).Limit(limits => limits.CapFontLength(9000))))
            .Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_limit_a_font_reached_is_one_the_registry_reached()
    {
        var font = FaceFile.Of("Long", "a").With("zzzz", new byte[20_000]).ToArray();

        var registry = new PdfFontRegistry(options => options.AddFont(font).Limit(limits => limits.CapFontLength(10_000)));

        registry.Faces.Should().ContainSingle();
        registry.Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCode.LimitFontLength);
        registry.Diagnostics.LimitsReached.Should().Be(1);
    }

    [Theory]
    [InlineData("head")]
    [InlineData("hhea")]
    [InlineData("maxp")]
    [InlineData("hmtx")]
    [InlineData("loca")]
    [InlineData("glyf")]
    [InlineData("CFF ")]
    [InlineData("OS/2")]
    public void A_font_the_limit_cuts_what_its_text_is_drawn_by_is_left_out_for_another(string table)
    {
        var made = table == "CFF " ? OfCff("Long", "в") : FaceFile.Of("Long", "в");
        var font = made.WithLast(table);

        // Past the limit, and but for its last byte within it; of outlines, whose glyphs may be left then, but for all of the first's.
        var start = font.Length - made[table].Length;
        int[] limits = table switch
        {
            "glyf" => [start],
            "CFF " => [.. Enumerable.Range(start, made[table].AsSpan().IndexOf(CffFile.Index(Blanks)) + 3 + (2 * (FontFile.GlyphCount + 1)) + 1)],
            _ => [start, font.Length - 1],
        };

        foreach (var limit in limits)
        {
            var registry = Within(limit, font, FaceFile.Of("Sound", "в").ToArray());

            registry.Resolve("в", Asking("Long")).Should().ContainSingle().Which.Face.Family.Should().Be((PdfFontFamily)"Sound");
            registry.Faces.Should().ContainSingle();
            var said = registry.Diagnostics.Should().ContainSingle(report => report.Message.StartsWith("font 1 in memory: ", StringComparison.Ordinal)).Subject;
            said.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);
            said.Message.Should().Contain("it is left out").And.Contain("Raise PdfReaderLimits.MaxFontLength");
        }

        Within(font.Length, font).Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Long");
    }

    [Fact]
    public void A_text_no_other_font_has_is_drawn_as_boxes_where_the_limit_left_its_font_out()
    {
        var registry = Within(2000, FaceFile.Of("Long", "\u4E00").With("zzzz", new byte[2000]).WithLast("hmtx"));

        registry.Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Liberation Sans", "the library's own stands in where no font is left");
        var (_, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("\u4E00", 72, 700, InFamily("Long")), fonts: registry);

        report.Diagnostics.Should().ContainSingle(said => said.Diagnostic.Code == PdfDiagnosticCode.TextCodePointNotCovered);
    }

    [Fact]
    public void A_font_whose_directory_the_limit_cuts_is_left_out_of_its_collection()
    {
        const int Limit = 4 * FontLoader.LeastPerFace;
        var one = FaceFile.Of("One", "a").ToArray(start: 24);
        const int Second = Limit - 40;
        byte[] file = [.. "ttcf"u8, .. FontFile.Longs(0x10000, 3, 24, Second, 24), .. one, .. new byte[Second - 24 - one.Length], .. FaceFile.Of("Two", "a").ToArray(start: Second)];

        var registry = Within(Limit, file);

        registry.Faces.Select(face => face.Family!.Value.Value).Should().Equal("One", "One");
        registry.Diagnostics.Should().ContainSingle(report => report.Message.StartsWith("font 1 in memory, face 2: ", StringComparison.Ordinal))
            .Which.Message.Should().Contain("it is left out");
    }

    [Fact]
    public void A_font_past_the_limit_is_kept_where_what_it_lacks_is_not_the_limit_s_doing()
    {
        // The guard cuts the end of the outlines, a table no text needs, or a loca that places nothing: hmtx is past the font's own end.
        var damaged = FaceFile.Of("Long", "a").With("zzzz", new byte[2000]).ToArray(edit: (tag, place) => tag == "hmtx" ? (place.Sum, 100_000, place.Length) : place);

        Within(2000, damaged).Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Long");
        var cff = OfCff("Long", "a").With("loca", new byte[202]).WithLast("loca");
        Within(cff.Length - 202, cff).Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Long");
        var outlines = OfCff("Long", "a").WithLast("CFF ");
        Within(outlines.Length - 1, outlines).Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Long");
        var glyphs = FontFile.Font(true, FontFile.Simple(0, 0, 500, 500), FontFile.Simple(0, 0, 500, 500)).WithLast("glyf");
        Within(glyphs.Length - 1, glyphs).Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Test");
        Within(glyphs.Length - 24 + 9, glyphs).Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Liberation Sans", "no glyph has its header whole");
    }

    [Fact]
    public void A_font_past_the_limit_that_has_no_outlines_is_refused_for_that()
    {
        var bitmaps = FaceFile.Of("Bitmaps", "a").Without("glyf").Without("loca").WithLast("hmtx");
        var broken = FaceFile.Of("Broken", "a").Without("glyf").Without("loca").With("CFF ", new byte[40]).With("zzzz", new byte[2000]).ToArray();

        FluentActions.Invoking(() => Within(bitmaps.Length - 1, bitmaps)).Should().Throw<PdfFontFormatException>();
        FluentActions.Invoking(() => Within(broken.Length - 1, broken)).Should().Throw<PdfFontFormatException>();
    }

    [Fact]
    public void A_damaged_font_within_the_limit_is_kept_and_told_as_damaged()
    {
        var cut = FaceFile.Of("Cut", "a").WithLast("hmtx")[..^2];
        var lying = FaceFile.Of("Lying", "a").ToArray();
        lying[4] = 0xFF;

        foreach (var font in new[] { cut, lying })
        {
            var registry = new PdfFontRegistry(options => options.AddFont(font));

            registry.Faces.Should().ContainSingle().Which.Family!.Value.Value.Should().BeOneOf("Cut", "Lying");
            registry.Diagnostics.Select(report => report.Code).Should().Contain(PdfDiagnosticCode.FontProgramTableTruncated).And.NotContain(PdfDiagnosticCode.LimitFontLength);
        }
    }

    private static byte[][] Blanks => [.. Enumerable.Repeat(CffFile.Code("endchar"), FontFile.GlyphCount)];

    private static FontFile OfCff(string family, string characters) => FaceFile.Of(family, characters)
        .Without("glyf")
        .Without("loca")
        .With("CFF ", new CffFile { Glyphs = [.. Blanks], Set = [2, .. FontFile.Words(1, FontFile.GlyphCount - 2)] }.ToArray());

    private static PdfFontRegistry Within(int limit, params byte[][] fonts) =>
        new(options => fonts.Aggregate(options, (all, font) => all.AddFont(font)).Limit(limits => limits.CapFontLength(limit)));

    [Fact]
    public void A_font_named_that_holds_none_or_is_not_there_is_refused()
    {
        FluentActions.Invoking(() => new PdfFontRegistry(options => options.AddFont(new byte[100]))).Should().Throw<PdfFontFormatException>();
        FluentActions.Invoking(() => new PdfFontRegistry(options => options.AddFont(Path.Combine(_folder, "absent.ttf")))).Should().Throw<FileNotFoundException>();
        FluentActions.Invoking(() => new PdfFontRegistry(options => options.AddFolder(Path.Combine(_folder, "absent")))).Should().Throw<DirectoryNotFoundException>();
    }

    [Fact]
    public void A_face_of_a_collection_that_is_no_font_is_left_out_and_all_of_them_refused()
    {
        var file = FaceFile.Collection(FaceFile.Of("One", "a"), FaceFile.Of("Two", "a"));
        var broken = Breaking(file, 0);

        var registry = new PdfFontRegistry(options => options.AddFont(broken));

        registry.Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Two");
        registry.Measure("a", InFamily("Two")).Should().BeApproximately(12 * 0.501, 1e-9, "the measures are the second face's");
        registry.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.FontRegistryFileSkipped).Which.Message.Should().StartWith("font 1 in memory, face 1: ");
        FluentActions.Invoking(() => new PdfFontRegistry(options => options.AddFont(Breaking(broken, 1)))).Should().Throw<PdfFontFormatException>()
            .Which.Message.Should().NotContain("outlines", "it says what is wrong with the last");
        new PdfFontRegistry(options => options.AddFont(Breaking(file, 1))).Faces.Should().ContainSingle();

        static byte[] Breaking(byte[] collection, int face)
        {
            byte[] broken = [.. collection];
            broken.AsSpan(12 + (4 * face), 4).Fill(0xFF);
            return broken;
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0x102)]
    [InlineData(0x200)]
    [InlineData(0x202)]
    public void A_font_whose_license_forbids_embedding_it_is_left_out_unless_the_options_ask_for_it(int type)
    {
        var font = FaceFile.Of("Kept", "a", type: type).ToArray();

        var refusing = new PdfFontRegistry(options => options.AddFont(font));
        refusing.Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Liberation Sans", "the library has one of its own");
        refusing.Diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(report =>
            report.Code == PdfDiagnosticCode.FontProgramEmbeddingRestricted && report.Severity == PdfDiagnosticSeverity.Warning && report.Message.EndsWith("it is left out."));

        var taking = new PdfFontRegistry(options => options.AddFont(font).EmbedRestrictedFonts());
        taking.Faces.Should().ContainSingle();
        taking.Diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(report =>
            report.Code == PdfDiagnosticCode.FontProgramEmbeddingRestricted && report.Severity == PdfDiagnosticSeverity.Information && report.Message.EndsWith("as the options ask."));

        // A document says it where it embeds the font, once for all it draws with it.
        var style = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Kept").Build();
        GeneratedText.Generate(
            document =>
            {
                document.AddPage(PdfPageSize.A4).DrawText("a", 0, 0, style);
                document.AddPage(PdfPageSize.A4).DrawText("aa", 0, 0, style);
            },
            fonts: taking).Report.Diagnostics.Should().ContainSingle().Which.Diagnostic.Should().Match<PdfDiagnostic>(report =>
            report.Code == PdfDiagnosticCode.FontProgramEmbeddingRestricted && report.Severity == PdfDiagnosticSeverity.Information
            && report.Message.StartsWith("The license of the font Kept,"));

        // Nor is it embedded where nothing of it was drawn.
        GeneratedText.Generate(
            document => FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4).DrawGlyphs(new PdfGlyphRun(taking.Faces[0], "a", [new PdfGlyph(1, 0, 500)]), 3.4e38, 0, style with { Size = (PdfLength)1e9, HorizontalScale = 1e30 }))
                .Should().Throw<ArgumentException>(),
            fonts: taking).Report.Diagnostics.Should().BeEmpty();

        // Printing and previewing, or editing, are leave enough to embed.
        new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Kept", "a", type: 4).ToArray())).Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_font_with_no_outlines_the_library_draws_is_refused_by_its_name_and_left_out_of_a_folder()
    {
        var bitmaps = FaceFile.Of("Bitmaps", "a").Without("glyf").Without("loca");
        FluentActions.Invoking(() => new PdfFontRegistry(options => options.AddFont(bitmaps.ToArray()))).Should().Throw<PdfFontFormatException>().WithMessage("*outlines*");

        File.WriteAllBytes(Path.Combine(_folder, "a.ttf"), bitmaps.ToArray());
        var registry = new PdfFontRegistry(options => options.AddFolder(_folder));
        registry.Faces.Should().ContainSingle().Which.Family.Should().Be((PdfFontFamily)"Liberation Sans", "the library has one of its own");
        registry.Diagnostics.Select(report => report.Code).Should().Equal(PdfDiagnosticCode.FontProgramUnsupported, PdfDiagnosticCode.FontRegistryFileSkipped);

        // A collection needs one face that has some, and no more.
        new PdfFontRegistry(options => options.AddFont(FaceFile.Collection(bitmaps, FaceFile.Of("Drawn", "a")))).Faces.Should().ContainSingle();
    }

    [Fact]
    public void A_file_of_a_folder_that_cannot_be_read_is_left_out()
    {
        File.CreateSymbolicLink(Path.Combine(_folder, "a.ttf"), Path.Combine(_folder, "gone"));
        Write("b.ttf", "B");

        var registry = new PdfFontRegistry(options => options.AddFolder(_folder));

        registry.Faces.Should().ContainSingle();
        registry.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontRegistryFileSkipped);
    }

    [Fact]
    public void A_web_font_the_runtime_cannot_decompress_is_refused_by_its_name_and_left_out_of_a_folder()
    {
        File.Copy(TestFonts.PathOf(TestFonts.NotoSansLatinWoff2), Path.Combine(_folder, "a.woff2"));
        var named = Loader(options => options.AddFont(Path.Combine(_folder, "a.woff2")));
        var folder = Loader(options => options.AddFolder(_folder));

        FluentActions.Invoking(named.Load).Should().Throw<PdfFontFormatException>().WithMessage("*runtime*");
        folder.Load();
        folder.Diagnostics.Select(report => report.Code).Should().Equal(PdfDiagnosticCode.FontProgramUnsupported, PdfDiagnosticCode.FontRegistryFileSkipped);

        static FontLoader Loader(Action<PdfFontRegistryOptionsBuilder> configure) =>
            new(PdfFontRegistryOptionsBuilder.Apply(PdfFontRegistryOptions.Default, configure), PdfLimitGuard.Default, (_, _) => throw new PlatformNotSupportedException());
    }

    [Fact]
    public void A_file_of_a_folder_the_user_may_not_read_is_left_out()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess, "Needs a file its user may not read, which Windows and root do not have.");
        Write("a.ttf", "A");
        Write("b.ttf", "B");

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Combine(_folder, "a.ttf"), UnixFileMode.None);
        }

        var registry = new PdfFontRegistry(options => options.AddFolder(_folder));

        registry.Faces.Should().ContainSingle();
        registry.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontRegistryFileSkipped);
    }

    [Fact]
    public void A_font_whose_advances_are_missing_or_short_is_told_when_it_is_registered()
    {
        new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Test", "a").Without("hmtx").ToArray()))
            .Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramTableMissing);
    }

    [Fact]
    public void A_face_that_starts_past_the_limit_is_left_out_of_its_collection()
    {
        const int Second = 5 * FontLoader.LeastPerFace;
        var one = FaceFile.Of("One", "a").ToArray(start: 24);
        var two = FaceFile.Of("Two", "a").ToArray(start: Second);
        var registry = Of(24, Second, 24);

        registry.Faces.Select(face => face.Family!.Value.Value).Should().Equal("One", "One");
        registry.Diagnostics.Where(report => report.Code == PdfDiagnosticCode.LimitFontLength && report.Message.StartsWith("font 1 in memory, face 2: ", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Message.Should().Contain("does not start");
        registry.Diagnostics.LimitsReached.Should().BePositive();

        // First, last, and alone.
        Of(Second, 24, 24).Faces.Should().HaveCount(2);
        Of(24, 24, Second).Faces.Should().HaveCount(2);
        FluentActions.Invoking(() => Of(Second, Second, Second)).Should().Throw<PdfLimitExceededException>();

        PdfFontRegistry Of(params long[] starts)
        {
            byte[] file = [.. "ttcf"u8, .. FontFile.Longs(0x10000, 3), .. FontFile.Longs(starts), .. one, .. new byte[Second - 24 - one.Length], .. two];
            return new PdfFontRegistry(options => options.AddFont(file).Limit(limits => limits.CapFontLength(4 * FontLoader.LeastPerFace)));
        }
    }

    [Fact]
    public void Faces_that_share_what_costs_much_to_read_are_as_many_as_the_limit_pays_for()
    {
        // Names, runs of characters, and the operators that draw the letters measured: each a few bytes, and much to do.
        var names = FaceFile.Of("Names", "a").With("name", FontFile.Name([.. Enumerable.Range(0, 2_000).Select(i => (3, 1, 0x409, 1, $"Name {i}"))]));
        var runs = FaceFile.Of("Runs", "a").With("cmap", FontFile.Cmap((3, 10, FontFile.Groups(12, null, [.. Enumerable.Range(0, 5_000).Select(i => (2L * i, 2L * i, 1L))]))));

        // Subtables cut short, each of every character, which are counted to choose the longest.
        var whole = FontFile.Groups(13, 5_000, (0, 0x10FFFF, 1));
        var codes = FaceFile.Of("Codes", "a").With("cmap", FontFile.Cmap((3, 10, whole), (0, 6, whole), (0, 4, whole), (3, 1, whole), (0, 3, whole)));
        FacesOf(codes).Should().Be(1);
        FacesOf(FaceFile.Of("One", "a").With("cmap", FontFile.Cmap((3, 10, FontFile.Groups(13, null, (0, 0x10FFFF, 1)))))).Should().BeInRange(2, 3);
        // Styles as well as families, and what a table holds that says nothing.
        FacesOf(FaceFile.Of("Styles", "a").With("name", FontFile.Name([.. Enumerable.Range(0, 2_000).Select(i => (3, 1, 0x409, 2, $"Style {i}"))]))).Should().BeLessThan(20);
        FacesOf(FaceFile.Of("Empty", "a").With("cmap", [.. FontFile.Cmap((3, 10, FaceFile.Characters("a"))), .. new byte[300_000]])).Should().BeLessThan(20);
        FacesOf(names).Should().BeLessThan(20);
        FacesOf(runs).Should().BeLessThan(20);
        FacesOf(FaceFile.Of("Plain", "a")).Should().Be(50);

        static int FacesOf(FontFile font)
        {
            const int Listed = 200;
            var header = 12 + (4 * Listed);
            byte[] file = [.. "ttcf"u8, .. FontFile.Longs(0x10000, Listed), .. FontFile.Longs([.. Enumerable.Repeat((long)header, Listed)]), .. font.ToArray(start: header)];
            return new PdfFontRegistry(options => options.AddFont(file).Limit(limits => limits.CapFontLength(50 * FontLoader.LeastPerFace))).Faces.Count;
        }
    }

    [Fact]
    public void A_collection_of_faces_without_number_is_read_as_far_as_a_font_may_be_long()
    {
        // One face, listed a hundred thousand times.
        const int Listed = 100_000;
        var header = 12 + (4 * Listed);
        byte[] file = [.. "ttcf"u8, .. FontFile.Longs(0x10000, Listed), .. FontFile.Longs([.. Enumerable.Repeat((long)header, Listed)]), .. FaceFile.Of("Same", "a").ToArray(start: header)];

        var registry = new PdfFontRegistry(options => options.AddFont(file).Limit(limits => limits.CapFontLength(10 * FontLoader.LeastPerFace)));

        registry.Faces.Should().HaveCount(10);
        registry.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.LimitFontLength).Which.Message
            .Should().Contain("The first 10 of the collection's 100000 faces").And.Contain("MaxFontLength");
        new PdfFontRegistry(options => options.AddFont(FaceFile.Collection(FaceFile.Of("One", "a"), FaceFile.Of("Two", "a"))).Limit(limits => limits.CapFontLength(2 * FontLoader.LeastPerFace)))
            .Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_empty_text_draws_and_measures_nothing()
    {
        var registry = new PdfFontRegistry();

        registry.Resolve(string.Empty, Asking("a")).Should().BeEmpty();
        registry.Measure(string.Empty, PdfTextStyle.Default).Should().Be(0);
        registry.Measure("AA", Standard()).Should().BeApproximately(12 * 2 * 0.667, 1e-9);
    }

    [Fact]
    public void Nothing_missing_is_taken_and_a_standard_font_is_no_face()
    {
        var registry = new PdfFontRegistry();

        FluentActions.Invoking(() => registry.Resolve(null!, Asking("a"))).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => registry.Resolve("a", null!)).Should().Throw<ArgumentNullException>().WithParameterName("font");
        FluentActions.Invoking(() => registry.Measure(null!, PdfTextStyle.Default)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => registry.Measure("a", null!)).Should().Throw<ArgumentNullException>().WithParameterName("style");
    }

    [Fact]
    public void A_text_is_as_wide_as_its_glyphs_its_spacings_and_its_scale_make_it()
    {
        // a is 501 wide, b 502, the space 503 and the full stop 504; what no face has is the box, 500.
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Test", "ab .").ToArray()));
        var style = InFamily("Test") with { Size = (PdfLength)1000 };

        registry.Measure("ab", style).Should().BeApproximately(501 + 502, 1e-9);
        registry.Measure("a b", style with { CharacterSpacing = 10, WordSpacing = 100 }).Should().BeApproximately(501 + 503 + 502 + 20 + 100, 1e-9);
        registry.Measure("a\tb\r\na", style with { WordSpacing = 100 }).Should().BeApproximately(501 + 503 + 502 + 503 + 501 + 200, 1e-9);
        registry.Measure("a\u2003b\uFEFF ", style with { WordSpacing = 100 }).Should().BeApproximately(501 + 1000 + 502 + 503 + 200, 1e-9, "a space of another width is drawn with the font's");
        registry.Measure("ab", style with { CharacterSpacing = 10, HorizontalScale = 50 }).Should().BeApproximately((501 + 502 + 10) / 2d, 1e-9);
        registry.Measure("a\u2003\u202F\u2008\u2007", style).Should().BeApproximately(501 + 1000 + 200 + 504 + 503, 1e-9);
        registry.Measure("a\u00ADb\u200D", style with { CharacterSpacing = 10 }).Should().BeApproximately(501 + 502 + 10, 1e-9, "what shows nothing has no width");
        registry.Measure("\u00AD", style).Should().Be(0);
        registry.Measure("жa", style).Should().BeApproximately(500 + 501, 1e-9);
        registry.Measure("a", style with { Font = Asking("Test") with { SynthesizeStyles = false } }).Should().BeApproximately(501, 1e-9);
    }

    [Fact]
    public void The_room_after_a_space_does_not_depend_on_what_the_font_has()
    {
        const string Spaces = "\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u202F\u205F\u3000 \t\n";
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Some", " a").ToArray()).AddFont(FaceFile.Of("All", " a" + Spaces.Trim(' ', '\t', '\n')).ToArray()));

        foreach (var space in Spaces)
        {
            Added(InFamily("Some"), space).Should().BeApproximately(10, 1e-9, $"of U+{(int)space:X4}");
            Added(InFamily("All"), space).Should().BeApproximately(10, 1e-9, $"of U+{(int)space:X4}");
            Added(Standard(), space).Should().BeApproximately(10, 1e-9, $"of U+{(int)space:X4} in Helvetica");
        }

        // The no-break space keeps its width.
        Added(InFamily("Some"), '\u00A0').Should().Be(0);
        Added(Standard(), '\u00A0').Should().Be(0);

        double Added(PdfTextStyle style, char space) => registry.Measure($"a{space}a", style with { WordSpacing = 10 }) - registry.Measure($"a{space}a", style);
    }

    [Fact]
    public void A_variation_a_font_has_is_measured_as_drawn()
    {
        // The selector U+FE00 gives glyph 9 for a, which is 509 wide.
        byte[] selectors =
        [
            0, 14, .. FontFile.Longs(10 + 11 + 9, 1), 0, 0xFE, 0, .. FontFile.Longs(0, 21), .. FontFile.Longs(1), 0, 0, 97, .. FontFile.Words(9),
        ];
        var font = FaceFile.Of("Test", "ab").With("cmap", FontFile.Cmap((0, 5, selectors), (3, 10, FaceFile.Characters("ab"))));
        var registry = new PdfFontRegistry(options => options.AddFont(font.ToArray()));
        var style = InFamily("Test") with { Size = (PdfLength)1000 };

        registry.Measure("a\uFE00", style).Should().BeApproximately(509, 1e-9);
        registry.Measure("b\uFE00a\uFE01", style).Should().BeApproximately(502 + 501, 1e-9);
    }

    [Fact]
    public void More_fonts_than_are_held_measure_a_text_the_same_every_time_and_from_any_thread()
    {
        var registry = new PdfFontRegistry(options =>
        {
            for (var i = 0; i < 40; i++)
            {
                options.AddFont(FaceFile.Of($"Font {i}", string.Concat(Enumerable.Repeat('b', 0)) + (char)('A' + (i % 20)) + "a").ToArray());
            }
        });

        Parallel.For(0, 2_000, i => registry.Measure("a", InFamily($"Font {i % 40}") with { Size = (PdfLength)1000 }).Should().BeApproximately(502, 1e-9));
        registry.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_font_file_is_not_held_open_and_is_read_again_to_measure()
    {
        Write("a.ttf", "A");
        var registry = new PdfFontRegistry(options => options.AddFolder(_folder));

        using (File.Open(Path.Combine(_folder, "a.ttf"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            registry.Faces.Should().ContainSingle();
        }

        registry.Measure("a", InFamily("A") with { Size = (PdfLength)1000 }).Should().BeApproximately(501, 1e-9);
        File.Delete(Path.Combine(_folder, "a.ttf"));
        registry.Measure("aa", InFamily("A") with { Size = (PdfLength)1000 }).Should().BeApproximately(1002, 1e-9);
    }

    [Fact]
    public void A_font_of_a_relative_path_is_read_where_it_was()
    {
        Write("a.ttf", "A");
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, _folder);
        var registry = new PdfFontRegistry(options => options.AddFont(Path.Combine(relative, "a.ttf")).AddFolder(relative));
        var before = Environment.CurrentDirectory;

        try
        {
            Environment.CurrentDirectory = Path.GetPathRoot(before)!;
            registry.Measure("a", InFamily("A") with { Size = (PdfLength)1000 }).Should().BeApproximately(501, 1e-9);
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }

    [Fact]
    public void A_font_file_that_changed_is_refused_when_it_is_read_again()
    {
        Write("a.ttf", "A");
        var registry = new PdfFontRegistry(options => options.AddFolder(_folder));
        File.WriteAllBytes(Path.Combine(_folder, "a.ttf"), new byte[100]);

        FluentActions.Invoking(() => registry.Measure("a", InFamily("A"))).Should().Throw<PdfFontFormatException>();
        File.Delete(Path.Combine(_folder, "a.ttf"));
        FluentActions.Invoking(() => registry.Measure("a", InFamily("A"))).Should().Throw<IOException>();
    }

    [Fact]
    public void The_measures_held_are_those_used_last_as_many_as_there_is_room_for()
    {
        var fonts = Enumerable.Range(0, 4).Select(i =>
        {
            var bytes = FaceFile.Of($"Font {i}", "a").ToArray();
            return new RegisteredFont(FontPrograms.Open(bytes).Program.ReadFace(), () => PdfFileSource.FromMemory(bytes), 0);
        }).ToArray();
        var size = fonts[0].ReadMeasures(PdfLimitGuard.Default).Size;
        var cache = new FontMeasuresCache(PdfLimitGuard.Default, 3 * size);

        var first = cache.Get(fonts[0]);
        var second = cache.Get(fonts[1]);
        _ = cache.Get(fonts[2]);
        cache.Get(fonts[0]).Should().BeSameAs(first);
        _ = cache.Get(fonts[3]);

        cache.Count.Should().Be(3);
        cache.Get(fonts[0]).Should().BeSameAs(first);
        cache.Get(fonts[1]).Should().NotBeSameAs(second, "it was the one used the longest ago");

        // One larger than the room there is stays until another is asked for.
        var small = new FontMeasuresCache(PdfLimitGuard.Default, 1);
        small.Get(fonts[0]).Should().BeSameAs(small.Get(fonts[0]));
        _ = small.Get(fonts[1]);
        small.Count.Should().Be(1);
    }

    [Fact]
    public void Threads_that_ask_for_a_font_at_once_read_it_once()
    {
        var bytes = FaceFile.Of("Test", "a").ToArray();
        var opened = 0;
        var second = default(Thread)!;
        var font = new RegisteredFont(FontPrograms.Open(bytes).Program.ReadFace(), Open, 0);
        var cache = new FontMeasuresCache(PdfLimitGuard.Default, long.MaxValue);
        FontMeasures? other = null;
        second = new Thread(() => other = cache.Get(font));

        cache.Get(font).Should().NotBeNull();
        second.Join();

        opened.Should().Be(1);
        cache.Get(font).Should().BeSameAs(other);

        PdfFileSource Open()
        {
            // The second waits for what the first is reading.
            if (++opened == 1)
            {
                second.Start();
                SpinWait.SpinUntil(() => second.ThreadState.HasFlag(ThreadState.WaitSleepJoin), TimeSpan.FromSeconds(10));
            }

            return PdfFileSource.FromMemory(bytes);
        }
    }

    [Fact]
    public void A_web_font_is_measured_without_being_held_whole()
    {
        var bytes = File.ReadAllBytes(TestFonts.PathOf(TestFonts.NotoSansLatinWoff2));
        var registry = new PdfFontRegistry(options => options.AddFont(bytes));

        registry.Measure("Aé", InFamily("Noto Sans") with { Size = (PdfLength)1000 }).Should().BeApproximately(639 + 564, 1e-9);

        using var source = new DecodedFontSource(PdfFileSource.FromMemory(bytes));
        source.TryLend(0, 4, out _).Should().BeFalse();
        source.Read(0, new byte[4]).Should().Be(4);
        source.Dispose();
        FluentActions.Invoking(() => source.Read(0, new byte[4])).Should().Throw<ObjectDisposedException>();
    }

    private static PdfFamilyTextFont Asking(string family) => PdfTextFont.OfFamily((PdfFontFamily)family);

    private static PdfTextStyle InFamily(string family) => PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)family).Build();

    private static PdfTextStyle Standard() => PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Helvetica).Build();

    private void Write(string path, string family) => File.WriteAllBytes(Path.Combine(_folder, path), FaceFile.Of(family, "a").ToArray());
}
