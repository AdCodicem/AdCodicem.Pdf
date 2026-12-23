using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The XMP packet as the library reads and edits it (M03, slice 8): every encoding XMP allows read and written back in it,
/// attributes in every layout XML allows, the values XML escapes, and the dates of both forms out of their ranges.
/// </summary>
public sealed class XmpPacketTests
{
    private const string Body = """
        <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="P"/>
        </rdf:RDF></x:xmpmeta>
        """;

    public static TheoryData<string> Encodings => ["utf-32be", "utf-32le", "utf-8 bom", "utf-16be bom", "utf-16le bom", "utf-16be", "utf-16le", "utf-8"];

    [Theory]
    [MemberData(nameof(Encodings))]
    public void A_packet_is_read_and_edited_in_the_encoding_it_was_written_in(string name)
    {
        var bytes = Encode(name, Body);

        var packet = XmpPacketReader.Read(bytes, out var reason);

        packet.Should().NotBeNull(reason);
        packet!.ValueOf(XmpProperty.Producer).Should().Be("P");
        var edited = XmpPacketWriter.Edit(packet, packet.SpansOf(XmpProperty.Producer), [new(XmpPropertyInfo.All[(int)XmpProperty.Producer], "Q")]);
        edited.Should().Equal(Encode(name, Body.Replace(" pdf:Producer=\"P\"", string.Empty, StringComparison.Ordinal)
            .Replace("</rdf:RDF>", """
              <rdf:Description rdf:about="" xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#" xmlns:pdf="http://ns.adobe.com/pdf/1.3/">
                <pdf:Producer>Q</pdf:Producer>
              </rdf:Description>
            </rdf:RDF>
            """.ReplaceLineEndings("\n"), StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("pdf:Producer = \"P\"")]
    [InlineData("pdf:Producer='P'")]
    [InlineData("pdf:Producer=\t'a\"b>c'")]
    public void An_attribute_is_taken_out_whatever_its_quotes_and_spaces(string attribute)
    {
        var text = $"""<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" {attribute} pdf:Keywords="k"/></rdf:RDF>""";
        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;

        var edited = Encoding.UTF8.GetString(XmpPacketWriter.Edit(packet, packet.SpansOf(XmpProperty.Producer), []));

        edited.Should().Be("""<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Keywords="k"/></rdf:RDF>""");
    }

    [Fact]
    public void An_empty_property_element_holding_a_quoted_end_is_taken_out_whole()
    {
        var text = """<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"><pdf:Producer xml:lang="a'/>'"/><pdf:Keywords>k</pdf:Keywords></rdf:Description></rdf:RDF>""";
        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;

        packet.ValueOf(XmpProperty.Producer).Should().BeEmpty();
        var edited = Encoding.UTF8.GetString(XmpPacketWriter.Edit(packet, packet.SpansOf(XmpProperty.Producer), []));

        edited.Should().Be("""<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"><pdf:Keywords>k</pdf:Keywords></rdf:Description></rdf:RDF>""");
    }

    [Fact]
    public void An_empty_item_with_a_language_is_read_as_empty_and_the_items_after_it_as_theirs()
    {
        const string Text = """<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title><rdf:Alt><rdf:li xml:lang="x-default"/><rdf:li xml:lang="fr">Rapport</rdf:li></rdf:Alt></dc:title></rdf:Description></rdf:RDF>""";

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(Text), out _)!;

        packet.ValueOf(XmpProperty.Title).Should().BeEmpty();
        packet.ItemCountOf(XmpProperty.Title).Should().Be(2);
        packet.OtherLanguagesOf(XmpProperty.Title).Should().Equal([new XmpLanguageItem("fr", "Rapport")]);
    }

    [Fact]
    public void A_property_that_declares_its_own_namespace_reads_as_one_that_does_not()
    {
        // pikepdf declares a property's namespace on each element it adds; the rdf ones are legal wherever they stand.
        const string Rdf = "xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"";
        const string Dc = "xmlns:dc=\"http://purl.org/dc/elements/1.1/\"";
        var text = $"""
            <rdf:RDF {Rdf}><rdf:Description rdf:about=""><pdfaid:part xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/">2</pdfaid:part>
            <conformance xmlns="http://www.aiim.org/pdfa/ns/id/">B</conformance>
            <dc:title {Dc}><rdf:Alt {Rdf}><rdf:li {Rdf} xml:lang="x-default">Rapport</rdf:li><rdf:li xml:lang="en">Report</rdf:li></rdf:Alt></dc:title>
            <dc:creator {Dc}><rdf:Seq><rdf:li>Jean</rdf:li></rdf:Seq></dc:creator><dc:description {Dc}/>
            <xmp:CreateDate xmlns:xmp="http://ns.adobe.com/xap/1.0/">2026-09-13T12:52:15+00:00</xmp:CreateDate></rdf:Description></rdf:RDF>
            """;

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;

        ConformanceClaims.Of(packet).PdfA.Should().Be("PDF/A-2b");
        packet.ValueOf(XmpProperty.Title).Should().Be("Rapport");
        packet.OtherLanguagesOf(XmpProperty.Title).Should().Equal([new XmpLanguageItem("en", "Report")]);
        packet.ValueOf(XmpProperty.Author).Should().Be("Jean");
        packet.ValueOf(XmpProperty.Subject).Should().BeEmpty();
        packet.ValueOf(XmpProperty.CreationDate).Should().Be("2026-09-13T12:52:15+00:00");
    }

    [Theory]
    [InlineData("<dc:title rdf:ID=\"a\"><rdf:Alt><rdf:li xml:lang=\"x-default\">T</rdf:li></rdf:Alt></dc:title>")]
    [InlineData("<dc:title rdf:resource=\"urn:t\"/>")]
    [InlineData("<dc:title><rdf:Alt rdf:ID=\"a\"><rdf:li xml:lang=\"x-default\">T</rdf:li></rdf:Alt></dc:title>")]
    [InlineData("<dc:title><rdf:Alt xml:lang=\"fr\"><rdf:li xml:lang=\"x-default\">T</rdf:li></rdf:Alt></dc:title>")]
    [InlineData("<dc:title><rdf:Alt><rdf:li rdf:ID=\"a\" xml:lang=\"x-default\">T</rdf:li></rdf:Alt></dc:title>")]
    public void An_attribute_that_is_no_namespace_declaration_leaves_the_property_unread(string title)
    {
        var text = $"""<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">{title}</rdf:Description></rdf:RDF>""";

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;

        packet.Has(XmpProperty.Title).Should().BeTrue();
        packet.ValueOf(XmpProperty.Title).Should().BeNull();
    }

    [Theory]
    [InlineData("aé\U0001F600b", true)]
    [InlineData("tab\tline\ncr\r", true)]
    [InlineData("bell\u0007", false)]
    [InlineData("noncharacter￾", false)]
    public void Text_xml_cannot_hold_is_told_apart(string text, bool representable) =>
        XmpPacketWriter.IsRepresentable(text).Should().Be(representable);

    [Fact]
    public void Half_of_a_surrogate_pair_alone_is_text_xml_cannot_hold()
    {
        // Built here: an attribute's string cannot carry half a pair, which its encoding replaces.
        XmpPacketWriter.IsRepresentable("half" + (char)0xD83D).Should().BeFalse();
        XmpPacketWriter.IsRepresentable((char)0xDE00 + "half").Should().BeFalse();
        XmpPacketWriter.IsRepresentable((char)0xD83D + "x").Should().BeFalse();
    }

    [Fact]
    public void Values_are_escaped_so_that_a_reader_reads_them_back_as_given()
    {
        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes("""<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="a&quot;b&#xA;c&#x9;d"/></rdf:RDF>"""), out _)!;
        var value = "x & <y> \"z\"\r\n\tw";

        var edited = XmpPacketWriter.Edit(packet, [], [new(XmpPropertyInfo.All[(int)XmpProperty.Keywords], value)]);

        var read = XmpPacketReader.Read(edited, out var reason);
        read.Should().NotBeNull(reason);
        read!.ValueOf(XmpProperty.Keywords).Should().Be(value);
        read.About.Should().Be("a\"b\nc\td");
    }

    [Theory]
    [InlineData("2024")]
    [InlineData("2024-1")]
    [InlineData("2024-01-0")]
    [InlineData("2024-01-01T1")]
    [InlineData("2024-01-01T10")]
    [InlineData("2024-01-01T10:0")]
    [InlineData("2024-01-01T10:00:0")]
    [InlineData("2024-01-01T10:00:00.")]
    [InlineData("2024-01-01T10:00:00+0100")]
    [InlineData("2024-01-01T10:00:00+24:00")]
    [InlineData("2024-01-01T10:00:00+01:60")]
    [InlineData("2024-01-01T10:00:00X")]
    [InlineData("2024-13")]
    [InlineData("2024-01-01T24:00")]
    [InlineData("2024-01-01Z")]
    public void An_xmp_date_out_of_its_form_is_none(string text)
    {
        var valid = text == "2024";

        MetadataDate.TryParseXmp(text, out _).Should().Be(valid);
    }

    [Theory]
    [InlineData("D:2024022912000000+01'6")]
    [InlineData("D:20240229120000+01'60'")]
    [InlineData("D:20240229120000Z01'00")]
    [InlineData("D:2024022912000000")]
    public void A_pdf_date_whose_offset_is_out_of_its_form_is_none(string text) =>
        MetadataDate.TryParsePdf(text, out _).Should().BeFalse();

    [Fact]
    public void An_unparsable_packet_in_2_0_with_nothing_to_move_says_nothing()
    {
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /CreationDate (D:2020) >>")
            .Stream(5, "/Type /Metadata /Subtype /XML", "<not xml").BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 });

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataNotMoved).Should().BeFalse("only the dates, which PDF 2.0 keeps, were in /Info");
    }

    [Fact]
    public void A_packet_whose_data_a_guard_cut_is_not_edited()
    {
        // The stream's /Length is an object a lowered limit cuts, and what follows its endstream is no object of the file:
        // where the data ends is the guard's, and a decoding with no filter says nothing more of it.
        var packet = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"></rdf:RDF></x:xmpmeta>";
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Title (T) >>")
            .WithObject(5, $"<< /Type /Metadata /Subtype /XML /Length 9 0 R >>\nstream\n{packet}\nendstream\nendobj\n(not an object)")
            .WithObject(9, $"{new string(' ', 4096)}{packet.Length}").BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 2048 } }).Open(bytes);
        document.Catalog.GetStream(PdfName.Metadata)!.Data.CutByGuard.Should().BeTrue("the shape this test is for");

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 });

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataNotMoved)
            .Which.Message.Should().Contain("its data does not decode whole");
    }

    private static byte[] Encode(string name, string text) => name switch
    {
        "utf-32be" => [0x00, 0x00, 0xFE, 0xFF, .. new UTF32Encoding(bigEndian: true, byteOrderMark: false).GetBytes(text)],
        "utf-32le" => [0xFF, 0xFE, 0x00, 0x00, .. new UTF32Encoding(bigEndian: false, byteOrderMark: false).GetBytes(text)],
        "utf-8 bom" => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)],
        "utf-16be bom" => [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)],
        "utf-16le bom" => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)],
        "utf-16be" => Encoding.BigEndianUnicode.GetBytes(text),
        "utf-16le" => Encoding.Unicode.GetBytes(text),
        _ => Encoding.UTF8.GetBytes(text),
    };
}
