using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Tests.Fonts;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M08's fourth slice: a document generated with the standard 14 fonts passes <c>qpdf --check</c>, and poppler and MuPDF, two engines that
/// share nothing, extract the text it was drawn with.
/// </summary>
[Collection(RefereeCollection.Name)]
public partial class GeneratedTextRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    /// <summary>What is drawn, a line each: French, whose colon follows a narrow no-break space and whose thousands a no-break one, some of the marks WinAnsi adds, and a name the font lacks.</summary>
    private static readonly string[] Latin =
    [
        "Pièce n° 2 — « Été »",
        "Œuvre reçue : 1 234,50 €",
        "‘one’ “two” … ™ • ½",
        "M. Ж. Попов",
        "Wrapped text",
    ];

    [Theory]
    [InlineData(PdfOutputVersion.Pdf17, true)]
    [InlineData(PdfOutputVersion.Pdf17, false)]
    [InlineData(PdfOutputVersion.Pdf20, true)]
    public async Task Generated_text_extracts_as_it_was_written(PdfOutputVersion version, bool compress)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf($"generated-text-{version}-{compress}.pdf");
        await File.WriteAllBytesAsync(path, Generate(new PdfGenerationOptions { Version = version, Compress = compress }), TestContext.Current.CancellationToken);

        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        (check, stderr).Should().Be((0, string.Empty), stdout);

        var (poppler, repairs) = await new PopplerReferee(referee).TextAsync(path);
        repairs.Should().BeEmpty();
        string[] drawn = [.. Enumerable.Repeat(Latin, 12).SelectMany(lines => lines), "αβγ ≤ ∞"];

        // Poppler finds no word in a line of ornaments, whose spaces it leaves out.
        Lines(poppler!).Should().Equal([.. drawn, "✓✔✗"]);

        var (exitCode, mupdf, errors) = await referee.RunAsync("mutool", "draw", "-F", "txt", referee.Map(path));
        exitCode.Should().Be(0, errors);
        Lines(mupdf).Should().Equal([.. drawn, "✓ ✔ ✗"]);
    }

    [Fact]
    public async Task A_text_whose_font_the_length_limit_cuts_is_extracted_from_the_font_that_draws_it_instead()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Client = "Client: Иванов Сергей";
        var path = output.PathOf("generated-font-past-limit.pdf");
        await File.WriteAllBytesAsync(path, GenerateWithCutFont(Client), TestContext.Current.CancellationToken);

        var (poppler, repairs) = await new PopplerReferee(referee).TextAsync(path);
        repairs.Should().BeEmpty();
        Lines(poppler!).Should().Equal(Client);
        var (exitCode, mupdf, errors) = await referee.RunAsync("mutool", "draw", "-F", "txt", referee.Map(path));
        exitCode.Should().Be(0, errors);
        Lines(mupdf).Should().Equal(Client);
    }

    /// <summary>Draws a text with a font whose advances lie past the limit, registered before one that is whole.</summary>
    private static byte[] GenerateWithCutFont(string text)
    {
        var whole = TestFonts.Read(TestFonts.NotoSans);
        var cut = (byte[])[.. whole, .. new byte[4]];
        var hmtx = cut.AsSpan(cut.AsSpan().IndexOf("hmtx"u8), 16);
        cut = [.. cut, .. cut.AsSpan((int)BinaryPrimitives.ReadUInt32BigEndian(hmtx[8..]), (int)BinaryPrimitives.ReadUInt32BigEndian(hmtx[12..]))];
        BinaryPrimitives.WriteInt32BigEndian(cut.AsSpan(cut.AsSpan().IndexOf("hmtx"u8) + 8), whole.Length + 4);
        var fonts = new PdfFontRegistry(options => options.AddFont(cut).AddFont(whole).Limit(limits => limits.CapFontLength(whole.Length)));
        using var file = new MemoryStream();
        var document = new PdfGenerator(PdfGenerationOptions.Default, fonts).Begin(file);
        document.AddPage(PdfPageSize.A4).DrawText(text, 72, 700, PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Noto Sans").OfSize(12).Build());
        _ = document.Finish();
        return file.ToArray();
    }

    [Fact]
    public async Task An_accent_a_font_gives_a_width_is_extracted_with_its_letter_and_takes_no_room()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf("generated-wide-accents.pdf");
        await File.WriteAllBytesAsync(path, GenerateAccents(), TestContext.Current.CancellationToken);

        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        (check, stderr).Should().Be((0, string.Empty), stdout);

        var (poppler, repairs) = await new PopplerReferee(referee).TextAsync(path);
        repairs.Should().BeEmpty();
        Lines(poppler!).Should().Equal(Accented);
        var (exitCode, mupdf, errors) = await referee.RunAsync("mutool", "draw", "-F", "txt", referee.Map(path));
        exitCode.Should().Be(0, errors);
        Lines(mupdf).Should().Equal(Accented);

        // The last letter of each word is as far as it is in the word without accents, for who reads the page.
        (exitCode, var words, errors) = await referee.RunAsync("pdftotext", "-bbox", referee.Map(path), "-");
        exitCode.Should().Be(0, errors);
        double[] ends = [.. XMax().Matches(words).Select(word => double.Parse(word.Groups[1].Value, CultureInfo.InvariantCulture))];
        ends.Should().HaveCount(4);
        ends[1].Should().BeApproximately(ends[0], 0.01);
        ends[3].Should().BeApproximately(ends[2], 0.01);
    }

    /// <summary>Words, each without accents and then with ones no font has a letter whole with.</summary>
    private static readonly string[] Accented = ["xMx", "x\u0302M\u0304x", "замок", "за\u0301мок"];

    /// <summary>Draws them with a font that gives each letter and each accent a cell, as DejaVu Sans Mono does.</summary>
    private static byte[] GenerateAccents()
    {
        const string characters = "xMзамок\u0302\u0304\u0301";
        var font = FontFile.Font(false, [FontFile.Simple(100, 0, 500, 700), .. characters.Select(character => character < '\u0300' || character > '\u036F' ? FontFile.Simple(100, 0, 500, 500) : FontFile.Simple(200, 600, 400, 700))])
            .With("head", FontFile.Head(1000))
            .With("hhea", FontFile.Hhea(1))
            .With("hmtx", FontFile.Words([600, 100, .. characters.Select(_ => 100)]))
            .With("name", FontFile.Name((3, 1, 0x409, 1, "Cells")))
            .With("cmap", FontFile.Cmap((3, 10, FaceFile.Characters(characters))))
            .ToArray();
        using var file = new MemoryStream();
        var document = new PdfGenerator(PdfGenerationOptions.Default, new PdfFontRegistry(options => options.AddFont(font))).Begin(file);
        var page = document.AddPage(PdfPageSize.A4);

        for (var i = 0; i < Accented.Length; i++)
        {
            page.DrawText(Accented[i], 72, 760 - (i * 40), style => style.InFamily((PdfFontFamily)"Cells").OfSize(12));
        }

        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        return file.ToArray();
    }

    [GeneratedRegex("<word [^>]*xMax=\"([0-9.]+)\"")]
    private static partial Regex XMax();

    [Fact]
    public async Task The_text_of_a_form_is_extracted_from_every_page_that_shows_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf("generated-form.pdf");
        await File.WriteAllBytesAsync(path, GenerateForm(new PdfGenerationOptions { Language = (PdfLanguage)"fr-FR" }), TestContext.Current.CancellationToken);

        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        (check, stderr).Should().Be((0, string.Empty), stdout);

        var (poppler, repairs) = await new PopplerReferee(referee).TextAsync(path);
        repairs.Should().BeEmpty();
        Lines(poppler!).Should().Equal("Société Exemple", "Page 1", "Société Exemple", "Page 2");
        var (exitCode, fonts, errors) = await referee.RunAsync("pdffonts", referee.Map(path));
        exitCode.Should().Be(0, errors);

        // Two lines of heading, then one a font.
        Lines(fonts).Should().HaveCount(3).And.Subject.Last().Should().StartWith("Helvetica ");
    }

    /// <summary>Draws a letterhead once, and two pages that show it.</summary>
    internal static byte[] GenerateForm(PdfGenerationOptions options)
    {
        using var file = new MemoryStream();
        var document = new PdfGenerator(options).Begin(file);
        var style = PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Helvetica).OfSize(12).Build();
        var letterhead = document.AddForm(new PdfRectangle(0, 0, 595, 60), form => form.DrawText("Société Exemple", 40, 24, style));

        for (var number = 1; number <= 2; number++)
        {
            var page = document.AddPage(PdfPageSize.A4);
            page.Content.Save().Transform(1, 0, 0, 1, 0, 782).DrawForm(letterhead).Restore();
            page.DrawText($"Page {number}", 72, 700, style);
        }

        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        return file.ToArray();
    }

    /// <summary>Draws a page for each of the twelve Latin fonts, and one for the two of symbols.</summary>
    private static byte[] Generate(PdfGenerationOptions options)
    {
        using var file = new MemoryStream();
        var document = new PdfGenerator(options).Begin(file);
        var fonts = PdfStandardFont.KnownValues.Where(font => font != PdfStandardFont.Symbol && font != PdfStandardFont.ZapfDingbats).ToList();
        fonts.Should().HaveCount(12);

        foreach (var font in fonts)
        {
            var page = document.AddPage(PdfPageSize.A4);
            var style = PdfTextStyle.CreateBuilder().UseStandardFont(font).OfSize(12).InLanguage((PdfLanguage)"fr").Build();

            for (var i = 0; i < Latin.Length - 1; i++)
            {
                page.DrawText(i == 1 ? "Œuvre reçue\u202F: 1\u00A0234,50 €" : Latin[i], 72, 760 - (i * 40), style);
            }

            _ = page.DrawText(Latin[^1], new PdfRectangle(72, 500, 400, 560), style with { CharacterSpacing = 0.2, HorizontalScale = 90 }, block => block.AlignRight());
        }

        var symbols = document.AddPage(PdfPageSize.A4);
        symbols.DrawText("αβγ ≤ ∞", 72, 760, style => style.UseStandardFont(PdfStandardFont.Symbol));
        symbols.DrawText("✓ ✔ ✗", 72, 720, style => style.UseStandardFont(PdfStandardFont.ZapfDingbats));
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        return file.ToArray();
    }

    /// <summary>The lines a text has. Both engines give any white space as a space.</summary>
    private static string[] Lines(string text) => text.Split(['\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
