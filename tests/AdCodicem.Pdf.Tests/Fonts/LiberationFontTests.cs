using System.Security.Cryptography;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>The Liberation set: the release's own files, whose glyphs advance as those of the fonts they stand for.</summary>
public class LiberationFontTests
{
    /// <summary>The SHA-256 of each file of the 2.1.5 release, <c>liberation-fonts-ttf-2.1.5.tar.gz</c>.</summary>
    public static TheoryData<string, string> Release => new()
    {
        { "LiberationMono-Bold.ttf", "BD62A0672D0B9B6710B01DF434C80AD54FA5F0835207EB7B17B7A761463067BB" },
        { "LiberationMono-BoldItalic.ttf", "79451F3C09FE25116098853B7A2CA6E2436220CCC11AF022979ADBCF195BE130" },
        { "LiberationMono-Italic.ttf", "605C01C711B44480A7508D349DFBF3264E81FA43D69E61CFA7D10B86E764C4D1" },
        { "LiberationMono-Regular.ttf", "F2B83C763E8AFD21709333370BED4774337FAE82267937E2B5AEA7E2FBD922C1" },
        { "LiberationSans-Bold.ttf", "788ABEE4C806D660E8AEE46689DD8540CD4BB98DA03DCC9D171CE3EFD99A9173" },
        { "LiberationSans-BoldItalic.ttf", "698DA70FC191CC5F33AD4D6D3FE830FE4624B898EA2E3169955928B7C491F1EE" },
        { "LiberationSans-Italic.ttf", "E5BAE5C4CDE31F22142753855F4F8FB86DA6FF39955ED3C0A11248B0D16948B0" },
        { "LiberationSans-Regular.ttf", "76D04C18EA243F426B7DE1F3AD208E927008F961DC5945E5AAD352D0DFDE8EE8" },
        { "LiberationSerif-Bold.ttf", "D754BA427CFE0BCA54AE052384BAA8F842DA5BD6550AD4DA024AC441E7A7D5CE" },
        { "LiberationSerif-BoldItalic.ttf", "F17DB8AF71E24D2066B587546021D4F0B296BE389512B658DEC3C09AFFEB11A7" },
        { "LiberationSerif-Italic.ttf", "0E3DEA9F8D613E006CCFA62201F33E265D19167BD0907725C3E145368B04FC2E" },
        { "LiberationSerif-Regular.ttf", "058EA80864AEF09A23F45CBEC2BB5400BC3DFBDEA01C3F10538A21FCB497FB74" },
    };

    [Theory]
    [MemberData(nameof(Release))]
    public void A_face_is_the_file_of_the_release(string file, string hash)
    {
        var read = LiberationFace.All.Single(face => face.FileName == file).Read();

        Convert.ToHexString(SHA256.HashData(read)).Should().Be(hash);
    }

    [Fact]
    public void The_core_carries_the_regular_sans_of_the_set()
    {
        OwnFace.Read().Should().Equal(LiberationFace.All[0].Read());
        LiberationFace.All.Should().HaveCount(12);
    }

    [Fact]
    public void Every_face_may_be_embedded_and_cut()
    {
        foreach (var face in LiberationFace.All)
        {
            Open(face.FileName).ReadFace().Permissions.Embedding.Should().Be(PdfFontEmbedding.Installable, face.FileName);
        }
    }

    /// <summary>
    /// The characters of <c>WinAnsiEncoding</c> to which Adobe's Helvetica, Times or both give another width than Arial and Times New Roman,
    /// which the set follows.
    /// </summary>
    private const string AdobeAlone = "\u00AF\u00B1\u00B5\u00B7\u00F7";

    /// <summary>The documents that leave out Arial, Times New Roman or Courier New, and give the widths Word, Distiller or PDFMaker read in them.</summary>
    public static TheoryData<string, int, string> Documents => new()
    {
        { "word2019-ccs-contract-schedule.pdf", 2, "" },
        { "distiller6-pscript5-va-bariatric-bibliography.pdf", 3, AdobeAlone },
        { "pdfmaker7-powerpoint-va-cancer-database-course.pdf", 4, "" },
        { "pdfmaker707-word-va-esig-developer-guide.pdf", 9, "" },
        { "pdfmaker707-word-law-library-iraq-legal-history.pdf", 4, "" },
        { "distiller952-pscript5-kb-pdf-risk-inventory.pdf", 7, "" },
    };

    [Theory]
    [MemberData(nameof(Documents))]
    public void The_ofl_set_substitutes_without_moving_a_glyph(string name, int fonts, string moves)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(Corpus.PathsWhere(entry => entry.File.EndsWith(name, StringComparison.Ordinal))[0]));
        var compared = 0;
        var moved = new List<char>();

        foreach (var font in DocumentFonts.List(document).Where(font => !font.IsEmbedded && StandsFor(font.Name!) is not null))
        {
            var dictionary = (PdfDictionary)document.GetObject(font.Object);
            var widths = dictionary.GetRaw(PdfName.Get("Widths")).AsArray();

            if (widths is null)
            {
                continue;
            }

            compared++;
            var encoding = dictionary[PdfName.Get("Encoding")];
            (encoding.AsName() ?? encoding.AsDictionary()?.GetName(PdfName.Get("BaseEncoding"))).Should().Be(PdfName.Get("WinAnsiEncoding"), font.Name);
            var face = Open(StandsFor(font.Name!)!);
            var first = (int)dictionary.GetInteger(PdfName.Get("FirstChar"), 0);

            for (var index = 0; index < widths.Count; index++)
            {
                var width = widths[index].AsNumber() ?? 0;

                if (width == 0)
                {
                    continue;
                }

                if (SimpleEncoding.WinAnsi.CharacterOf((byte)(first + index)) is not { } character)
                {
                    (first + index).Should().BeLessThan(32, "the codes that WinAnsiEncoding lacks above are drawn by no producer");
                }
                else
                {
                    var advance = face.AdvanceOf(face.GlyphOf(character)) * 1000.0 / face.UnitsPerEm;

                    if (Math.Abs(advance - width) > 1)
                    {
                        font.Name.Should().StartWith(moves.Length > 0 ? "Times-" : "none", $"{character} is {width} wide, and {advance:0.#} in {StandsFor(font.Name!)}");
                        moved.Add(character);
                    }
                }
            }
        }

        string.Concat(moved).Should().Be(moves);
        compared.Should().Be(fonts);
    }

    [Fact]
    public void The_set_has_the_widths_of_the_standard_fonts_but_for_five_characters()
    {
        var moved = new SortedSet<char>();

        foreach (var font in StandardFontMetrics.All)
        {
            if (StandsFor(font.Name) is not { } file)
            {
                continue;
            }

            var face = Open(file);

            for (var code = 0; code < 256; code++)
            {
                if (SimpleEncoding.WinAnsi.CharacterOf((byte)code) is not { } character)
                {
                    continue;
                }

                var advance = face.AdvanceOf(face.GlyphOf(character)) * 1000.0 / face.UnitsPerEm;
                face.GlyphOf(character).Should().BePositive($"{file} has U+{(int)character:X4}");

                if (Math.Abs(advance - font.WidthOf((byte)code, SimpleEncoding.WinAnsi)) > 1)
                {
                    moved.Add(character);
                }
            }
        }

        string.Concat(moved).Should().Be(AdobeAlone);
    }

    /// <summary>A name a style asks for, and the family of the set it gives.</summary>
    public static TheoryData<string, string> Names => new()
    {
        { "Arial", "Liberation Sans" },
        { "helvetica", "Liberation Sans" },
        { "sans-serif", "Liberation Sans" },
        { "Times", "Liberation Serif" },
        { "Times New Roman", "Liberation Serif" },
        { "serif", "Liberation Serif" },
        { "Courier", "Liberation Mono" },
        { "Courier New", "Liberation Mono" },
        { "monospace", "Liberation Mono" },
    };

    [Theory]
    [MemberData(nameof(Names))]
    public void The_set_stands_for_the_fonts_it_has_the_widths_of(string name, string family)
    {
        var fonts = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Own", "Ét").ToArray()).AddLiberationFonts());
        var font = PdfTextFont.OfFamily((PdfFontFamily)name) with { Weight = PdfFontWeight.Bold, Slope = PdfFontSlope.Italic };

        var face = fonts.Resolve("Été", font).Should().ContainSingle().Which.Face;

        face.Family.Should().Be((PdfFontFamily)family);
        (face.Weight, face.Slope).Should().Be((PdfFontWeight.Bold, PdfFontSlope.Italic));
        fonts.Faces.Should().HaveCount(13);
        fonts.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_font_registered_under_the_name_is_drawn_rather_than_the_set(bool isFirst)
    {
        var fonts = new PdfFontRegistry(options =>
        {
            if (!isFirst)
            {
                options.AddLiberationFonts();
            }

            options.AddFont(FaceFile.Of("Arial", "a").ToArray()).AddFont(FaceFile.Of("Own", "a").ToArray()).UseForSerif((PdfFontFamily)"Own");

            if (isFirst)
            {
                options.AddLiberationFonts();
            }
        });

        FamilyOf(fonts, "Arial").Should().Be("Arial");
        FamilyOf(fonts, "serif").Should().Be("Own");
        FamilyOf(fonts, "Helvetica").Should().Be("Liberation Sans");
        FamilyOf(fonts, "Times").Should().Be("Liberation Serif");
    }

    [Fact]
    public void A_generic_family_set_to_a_font_not_registered_gives_the_set()
    {
        var absent = (PdfFontFamily)"Absent";
        var fonts = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Own", "a").ToArray()).AddLiberationFonts()
            .UseForSansSerif(absent).UseForSerif(absent).UseForMonospace(absent, (PdfFontFamily)"Arial"));

        FamilyOf(fonts, "sans-serif").Should().Be("Liberation Sans");
        FamilyOf(fonts, "serif").Should().Be("Liberation Serif");
        FamilyOf(fonts, "monospace").Should().Be("Liberation Sans", "a family the options name comes first, by what stands for it too");
    }

    [Fact]
    public void A_generic_family_set_to_a_font_registered_is_that_one_alone()
    {
        var fonts = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("Other", "b").ToArray()).AddFont(FaceFile.Of("Own", "a").ToArray()).AddLiberationFonts().UseForSerif((PdfFontFamily)"Own"));

        var runs = fonts.Resolve("ab", PdfTextFont.OfFamily(PdfFontFamily.Serif));

        runs.Select(run => run.Face.Family!.Value.Value).Should().Equal("Own", "Other");
    }

    [Fact]
    public void A_registry_without_the_set_draws_with_the_fonts_it_has()
    {
        var fonts = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Own", "a").ToArray()));

        FamilyOf(fonts, "Arial").Should().Be("Own");
        fonts.Faces.Should().ContainSingle();
    }

    [Fact]
    public void A_registry_given_no_font_draws_with_the_one_of_the_core()
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            foreach (var fonts in new[] { new PdfFontRegistry(), new PdfFontRegistry(options => options.AddFolder(folder.FullName)) })
            {
                var face = fonts.Faces.Should().ContainSingle().Which;
                (face.Family, face.Weight, face.Slope).Should().Be(((PdfFontFamily)"Liberation Sans", PdfFontWeight.Regular, PdfFontSlope.Upright));
                fonts.Resolve("Été", PdfTextFont.OfFamily(PdfFontFamily.SansSerif)).Should().ContainSingle().Which.Face.Should().BeSameAs(face);
                fonts.Measure("A", PdfTextStyle.Default with { Size = (PdfLength)1000 }).Should().BeApproximately(667, 0.5);
                fonts.Diagnostics.Should().BeEmpty();
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_limits_a_caller_sets_are_not_for_the_font_of_the_core()
    {
        var fonts = new PdfFontRegistry(options => options.Limit(limits => limits.CapFontLength(1).CapCharstringOperations(1)));

        fonts.Measure("A", PdfTextStyle.Default with { Size = (PdfLength)1000 }).Should().BeApproximately(667, 0.5);
        fonts.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_set_is_added_to_a_builder()
    {
        FluentActions.Invoking(() => PdfLiberationFontsExtensions.AddLiberationFonts(null!)).Should().Throw<ArgumentNullException>().WithParameterName("builder");
        PdfFontRegistryOptions.CreateBuilder().AddLiberationFonts().Build().Fonts.Should().HaveCount(12);
    }

    private static string FamilyOf(PdfFontRegistry fonts, string name) =>
        fonts.Resolve("a", PdfTextFont.OfFamily((PdfFontFamily)name))[0].Face.Family!.Value.Value;

    /// <summary>Gives the file of the face that stands for a font by its PostScript name, or as Word and PDFMaker name it; null for another font.</summary>
    private static string? StandsFor(string name)
    {
        var family = name.StartsWith("Arial", StringComparison.Ordinal) || name.StartsWith("Helvetica", StringComparison.Ordinal) ? "Sans"
            : name.StartsWith("Times", StringComparison.Ordinal) ? "Serif"
            : name.StartsWith("Courier", StringComparison.Ordinal) ? "Mono"
            : null;
        var style = (name.Contains("Bold", StringComparison.Ordinal) ? "Bold" : "") +
            (name.Contains("Italic", StringComparison.Ordinal) || name.Contains("Oblique", StringComparison.Ordinal) ? "Italic" : "");

        return family is null ? null : $"Liberation{family}-{(style.Length == 0 ? "Regular" : style)}.ttf";
    }

    private static PdfFontProgram Open(string file) =>
        PdfFontProgram.Open(PdfFileSource.FromMemory(LiberationFace.All.Single(face => face.FileName == file).Read()), PdfLimitGuard.Default, new PdfDiagnostics());
}
