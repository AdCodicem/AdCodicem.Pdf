using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The cross-reference section a full rewrite writes (M03, slice 4): <see cref="PdfCrossReferenceFormat.Auto"/> following
/// the input's newest section, a PDF/A-1 claim kept on a classic table, the caller's choice obeyed and a claim it breaks
/// reported, and what stays out of an object stream.
/// </summary>
public sealed class CrossReferenceOutputTests
{
    private const string PdfAPrefix = """<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">""";
    private const string PdfASuffix = "</rdf:RDF></x:xmpmeta>";

    [Fact]
    public void Auto_writes_a_table_after_a_table_and_no_object_stream()
    {
        var (sections, compressed, result) = Rewrite(Minimal().BuildClassic(1));

        sections.Should().Be(XRefSectionKind.Table);
        compressed.Should().Be(0);
        result.CrossReference.Should().Be(new CrossReferencePlan(Stream: false, ObjectStreams: false));
        result.CrossReference.NeedsPdf15.Should().BeFalse();
        result.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Auto_writes_a_stream_with_object_streams_after_a_stream()
    {
        var (sections, compressed, result) = Rewrite(Minimal().BuildWithXRefStream(1, compressedObjects: [2, 3]));

        sections.Should().Be(XRefSectionKind.Stream);
        compressed.Should().Be(3, "the catalog, the page tree and the page go into an object stream");
        result.CrossReference.NeedsPdf15.Should().BeTrue();
        result.ObjectsWritten.Should().Be(5, "three objects, their object stream and the cross-reference stream");
        result.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("documents/invoice/word-invoice-fr.pdf", true)]
    [InlineData("documents/report/qpdf-objstm-report.pdf", true)]
    [InlineData("vendor/uk-ogl/pdfmaker10-word-dh-care-bill-factsheet.pdf", true)]
    [InlineData("vendor/us-federal/indesign-irs-pub1-russian.pdf", false)]
    [InlineData("documents/invoice/libreoffice-invoice-fr.pdf", false)]
    public void Auto_follows_the_newest_section_of_corpus_files_and_never_writes_a_hybrid_one(string file, bool stream)
    {
        // A hybrid Word file, qpdf's and PDFMaker's streams, InDesign's plain table over a hybrid index, LibreOffice's table.
        var (sections, compressed, _) = Rewrite(Corpus.Read(file));

        sections.Should().Be(stream ? XRefSectionKind.Stream : XRefSectionKind.Table);
        (compressed > 0).Should().Be(stream);
    }

    [Fact]
    public void Auto_after_a_rebuilt_index_writes_a_stream_where_the_rebuild_found_one()
    {
        var streams = Minimal().BuildWithXRefStream(1, compressedObjects: [2, 3]);
        var table = Minimal().BuildClassic(1);

        Rewrite(BreakStartXRef(streams)).Sections.Should().Be(XRefSectionKind.Stream);
        Rewrite(BreakStartXRef(table)).Sections.Should().Be(XRefSectionKind.Table);

        // Cut before its cross-reference stream: the scan finds none, and the object stream's members say what the file was.
        var cut = Encoding.Latin1.GetString(streams).LastIndexOf(" 0 obj\n<< /Type /XRef", StringComparison.Ordinal);
        Rewrite(streams[..(cut - 1)]).Sections.Should().Be(XRefSectionKind.Stream);

        // No object stream: the cross-reference stream the scan met is all that says what the file was.
        Rewrite(BreakStartXRef(Minimal().BuildWithXRefStream(1))).Sections.Should().Be(XRefSectionKind.Stream);
    }

    [Fact]
    public void The_callers_format_is_obeyed()
    {
        var table = Minimal().BuildClassic(1);
        var streams = Minimal().BuildWithXRefStream(1, compressedObjects: [2, 3]);

        Rewrite(streams, new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Table }).Should().Match<(XRefSectionKind Sections, int Compressed, PdfSaveResult _)>(written => written.Sections == XRefSectionKind.Table && written.Compressed == 0);
        Rewrite(table, new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Stream }).Should().Match<(XRefSectionKind Sections, int Compressed, PdfSaveResult _)>(written => written.Sections == XRefSectionKind.Stream && written.Compressed == 3);
        Rewrite(table, new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Stream, ObjectStreams = PdfObjectStreamMode.Never }).Should().Match<(XRefSectionKind Sections, int Compressed, PdfSaveResult _)>(written => written.Sections == XRefSectionKind.Stream && written.Compressed == 0);
        Rewrite(table, new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate }).Should().Match<(XRefSectionKind Sections, int Compressed, PdfSaveResult _)>(written => written.Sections == XRefSectionKind.Stream && written.Compressed == 3, "object streams need a stream, which Auto writes for them");
        Rewrite(streams, new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Never }).Should().Match<(XRefSectionKind Sections, int Compressed, PdfSaveResult _)>(written => written.Sections == XRefSectionKind.Stream && written.Compressed == 0);
    }

    [Fact]
    public void Object_streams_asked_with_a_table_are_refused_before_anything_is_written()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1));
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output, new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Table, ObjectStreams = PdfObjectStreamMode.Generate }))
            .Should().Throw<ArgumentException>().WithParameterName("options").WithMessage("PdfSaveOptions.ObjectStreams is Generate and PdfSaveOptions.CrossReference is Table*");
        output.Length.Should().Be(0);
    }

    [Fact]
    public void An_undefined_format_or_mode_is_refused()
    {
        FluentActions.Invoking(() => new PdfSaveOptions { CrossReference = (PdfCrossReferenceFormat)3 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("CrossReference");
        FluentActions.Invoking(() => new PdfSaveOptions { ObjectStreams = (PdfObjectStreamMode)(-1) }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("ObjectStreams");

        var options = new PdfSaveOptions();
        options.CrossReference.Should().Be(PdfCrossReferenceFormat.Auto);
        options.ObjectStreams.Should().Be(PdfObjectStreamMode.Auto);
    }

    [Theory]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1" pdfaid:conformance="B"/>""")]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"><pdfaid:part> 1 </pdfaid:part><pdfaid:conformance>A</pdfaid:conformance></rdf:Description>""")]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"><broken>""")]
    [InlineData("""<rdf:Description rdf:about=""><broken></rdf:Description><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/>""")]
    public void A_pdf_a_1_document_read_with_a_stream_is_written_with_a_table_and_no_object_stream(string description)
    {
        var bytes = WithMetadata(description).BuildWithXRefStream(1, compressedObjects: [2, 3]);

        var (sections, compressed, result) = Rewrite(bytes);

        sections.Should().Be(XRefSectionKind.Table);
        compressed.Should().Be(0);
        result.Diagnostics.Should().BeEmpty("the claim is kept");
    }

    [Fact]
    public void A_pdf_a_1_document_written_with_streams_as_asked_reports_its_claim_lost()
    {
        var bytes = WithMetadata("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/>""").BuildClassic(1);

        var (sections, compressed, result) = Rewrite(bytes, new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Stream });
        sections.Should().Be(XRefSectionKind.Stream);
        compressed.Should().Be(0, "Auto writes no object stream for a document claiming PDF/A-1");
        var loss = result.Diagnostics.Should().ContainSingle().Subject;
        loss.Code.Should().Be(PdfDiagnosticCode.WriteConformanceLost);
        loss.Severity.Should().Be(PdfDiagnosticSeverity.ConformanceLoss);
        loss.Message.Should().Be("The document claims PDF/A-1, which admits no cross-reference stream and no object stream: the save wrote a cross-reference stream, as PdfSaveOptions asked, and the file written does not conform.");

        Rewrite(bytes, new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate }).Result.Diagnostics.Should().ContainSingle().Which.Message
            .Should().Contain("the save wrote a cross-reference stream and object streams,");
        Rewrite(bytes, new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Table }).Result.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_pdf_a_1_claim_is_read_when_object_streams_are_refused_but_the_format_is_left_to_choose()
    {
        const string Claim = """<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/>""";
        var never = new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Never };

        Rewrite(WithMetadata(Claim).BuildWithXRefStream(1, compressedObjects: [2, 3]), never).Sections.Should().Be(XRefSectionKind.Table, "the claim keeps a table");
        Rewrite(WithMetadata(Claim).BuildClassic(1), never with { CrossReference = PdfCrossReferenceFormat.Stream }).Result.Diagnostics.Should().ContainSingle()
            .Which.Code.Should().Be(PdfDiagnosticCode.WriteConformanceLost);
    }

    [Theory]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="2" pdfaid:conformance="B"/>""")]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="one"/>""")]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://example.com/not-pdfa/" pdfaid:part="1"/>""")]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"><pdfaid:part><b>1</b></pdfaid:part></rdf:Description>""")]
    public void A_document_claiming_another_part_or_nothing_readable_follows_its_input(string description)
    {
        var (sections, _, result) = Rewrite(WithMetadata(description).BuildWithXRefStream(1, compressedObjects: [2, 3]));

        sections.Should().Be(XRefSectionKind.Stream);
        result.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""<?xml version="1.0"?><!DOCTYPE lolz [<!ENTITY lol "lol"><!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;"><!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">]><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1" pdfaid:conformance="&lol3;"/></rdf:RDF></x:xmpmeta>""", true)]
    [InlineData("""<?xml version="1.0"?><!DOCTYPE x [<!ENTITY part SYSTEM "file:///etc/hostname">]><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="&part;"/></rdf:RDF></x:xmpmeta>""", false)]
    public void A_packet_with_a_dtd_is_read_as_written_never_expanded_nor_fetched(string packet, bool claims)
    {
        var bytes = Minimal("/Metadata 4 0 R").Stream(4, "/Type /Metadata /Subtype /XML", packet).BuildWithXRefStream(1, compressedObjects: [2, 3]);

        var (sections, _, result) = Rewrite(bytes);

        sections.Should().Be(claims ? XRefSectionKind.Table : XRefSectionKind.Stream, "a claim written as a number is read, and an entity is no number");
        result.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\x0B control character", "<dc:title>a\u000Bb</dc:title>", false)]
    [InlineData("Latin-1 byte", "<dc:title>caf\u00E9</dc:title>", false)]
    [InlineData("undeclared entity", "<dc:title>a&nbsp;b</dc:title>", false)]
    [InlineData("NUL in the xpacket instruction", "", true)]
    public void A_packet_xml_refuses_still_gives_its_claim(string shape, string before, bool nul)
    {
        var text = (nul ? "<?xpacket begin=\"\0\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>" : "  <?xml version=\"1.0\"?>") + PdfAPrefix
            + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">" + before + "</rdf:Description>"
            + "<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>1</pdfaid:part></rdf:Description>" + PdfASuffix;

        PdfAClaim.Part(Encoding.Latin1.GetBytes(text)).Should().Be(1, $"a packet with a {shape} still claims PDF/A-1");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void A_utf_16_packet_gives_its_claim(bool bigEndian, bool byteOrderMark)
    {
        var text = PdfAPrefix + """<rdf:Description rdf:about="" xmlns:id="http://www.aiim.org/pdfa/ns/id/" id:part = '1'/>""" + PdfASuffix;
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark);

        PdfAClaim.Part([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]).Should().Be(1);
    }

    [Theory]
    [InlineData("""<x xmlns:p="http://www.aiim.org/pdfa/ns/id/"><p:partial>1</p:partial><xp:part>1</xp:part><p:part/></x>""")]
    [InlineData("""<x xmlns:p="http://www.aiim.org/pdfa/ns/id/"></p:part><p:part>12345</p:part><p:part>1""")]
    [InlineData("""<x xmlns:p="http://www.aiim.org/pdfa/ns/id/" p:part="1>""")]
    [InlineData("""<x p:part="1">http://www.aiim.org/pdfa/ns/id/ xmlns="http://www.aiim.org/pdfa/ns/id/" xmlns:="http://www.aiim.org/pdfa/ns/id/"</x>""")]
    [InlineData("""<x xmlns:p="http://www.aiim.org/pdfa/ns/id/" p:part"1"/>""")]
    public void Only_the_property_under_a_bound_prefix_given_a_number_is_a_claim(string packet)
    {
        PdfAClaim.Part(Encoding.ASCII.GetBytes(packet)).Should().Be(0);
    }

    [Fact]
    public void A_packet_built_to_slow_the_scan_is_scanned_in_linear_time()
    {
        // Sixteen one-letter prefixes bound, then 64 MB of what each pass would stop at: one byte a match.
        var bindings = string.Concat(Enumerable.Range(0, 16).Select(i => $"<d xmlns:{(char)('a' + i)}=\"http://www.aiim.org/pdfa/ns/id/\"/>"));
        var packet = new byte[64 * 1024 * 1024];
        Encoding.ASCII.GetBytes(bindings).CopyTo(packet, 0);

        for (var i = bindings.Length; i + 6 < packet.Length; i += 6)
        {
            "a:part"u8.CopyTo(packet.AsSpan(i));
        }

        var started = ThreadCpuTime.Used;
        PdfAClaim.Part(packet).Should().Be(0);
        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(" {0}:part = \"0000\"", "{0}:part=\"3\"")]
    [InlineData(" <{0}:part> 0000 <", "<{0}:part>3<")]
    [InlineData(" <{0}:part xmlns:a=\"\"> 0000 <", "<{0}:part xmlns:a=\"\">3<")]
    public void A_packet_whose_every_match_reaches_the_value_is_scanned_in_linear_time(string record, string claim)
    {
        // Sixteen prefixes of the longest length followed, alike but for their last letter, then 64 MB of properties under
        // the last one: each match is read back over the whole prefix, compared with all sixteen, and its value read to its
        // end, a part numbered 0 that claims nothing — the deepest path a property takes short of a claim. The claim at
        // the end shows the scan went through every one of them.
        var prefixes = Enumerable.Range(0, 16).Select(i => new string('p', 63) + (char)('a' + i)).ToArray();
        var bindings = string.Concat(prefixes.Select(prefix => $"<d xmlns:{prefix}=\"http://www.aiim.org/pdfa/ns/id/\"/>"));
        var one = Encoding.ASCII.GetBytes(string.Format(CultureInfo.InvariantCulture, record, prefixes[^1]));
        var last = Encoding.ASCII.GetBytes(" " + string.Format(CultureInfo.InvariantCulture, claim, prefixes[^1]));
        var count = ((64 * 1024 * 1024) - bindings.Length - last.Length) / one.Length;
        var packet = new byte[bindings.Length + (count * one.Length) + last.Length];
        Encoding.ASCII.GetBytes(bindings).CopyTo(packet, 0);

        for (var i = 0; i < count; i++)
        {
            one.CopyTo(packet, bindings.Length + (i * one.Length));
        }

        last.CopyTo(packet, packet.Length - last.Length);
        PdfAClaim.Part(Encoding.ASCII.GetBytes(bindings + Encoding.ASCII.GetString(one))).Should().Be(0, "a property numbered 0 claims nothing");

        var started = ThreadCpuTime.Used;
        PdfAClaim.Part(packet).Should().Be(3);
        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData("""<d xmlns:p="http://www.aiim.org/pdfa/ns/id/extra" p:part="1"/>""", 0)]
    [InlineData("""<d xmlns:p="http://www.aiim.org/pdfa/ns/id/' p:part="1"/>""", 0)]
    [InlineData("""<d xmlns:p='http://www.aiim.org/pdfa/ns/id/' p:part='2'/>""", 2)]
    [InlineData("""<d xmlns:p = "http://www.aiim.org/pdfa/ns/id/"><p:part>3</p:part></d>""", 3)]
    [InlineData("""<d xmlns:x:p="http://www.aiim.org/pdfa/ns/id/" p:part="1"/>""", 0)]
    [InlineData("""<d axmlns:p="http://www.aiim.org/pdfa/ns/id/" p:part="1"/>""", 0)]
    [InlineData("""http://www.aiim.org/pdfa/ns/id/" p:part="1""", 0)]
    [InlineData("""<d xmlns:p="http://www.aiim.org/pdfa/ns/id/" x:p:part="1" p:part="  1x"/>""", 0)]
    [InlineData("""p:part="1" xmlns:p="http://www.aiim.org/pdfa/ns/id/" """, 1)]
    [InlineData("""xmlns:p="http://www.aiim.org/pdfa/ns/id/" p:part="1" """, 1)]
    [InlineData("""<d abcdefgp="http://www.aiim.org/pdfa/ns/id/" gp:part="1"/>""", 0)]
    [InlineData("""<d xmlns:p="http://www.aiim.org/pdfa/ns/id/"><p:part >1</p:part></d>""", 1)]
    public void Only_a_whole_binding_of_the_namespace_binds_a_prefix(string packet, int part)
    {
        PdfAClaim.Part(Encoding.ASCII.GetBytes(packet)).Should().Be(part);
    }

    [Theory]
    [InlineData("<d xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>\n            1\n         </pdfaid:part></d>", 1)]
    [InlineData("<d xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>1\n                </pdfaid:part></d>", 1)]
    [InlineData("<d xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\" pdfaid:part=\"                    1  \"/>", 1)]
    [InlineData("<d xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>12345</pdfaid:part><pdfaid:part>1 2</pdfaid:part><pdfaid:part>4</pdfaid:part></d>", 4)]
    [InlineData("<d xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" p:part=\"  1x\"/>", 0)]
    [InlineData("<d xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\"><p:part>1234</p:part></d>", 1234)]
    public void A_claimed_part_is_read_between_any_white_space(string packet, int part)
    {
        PdfAClaim.Part(Encoding.ASCII.GetBytes(packet)).Should().Be(part);
    }

    [Theory]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\">1</p:part>", 1)]
    [InlineData("<p:part\n xmlns:p = 'http://www.aiim.org/pdfa/ns/id/' xmlns=\"urn:d\" xmlns:q=\"a>b\" > 2 </p:part>", 2)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\"xmlns:q=\"q\">1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" rdf:ID=\"a\">1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlnsq=\"q\">1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:q>1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:q=q>1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:q=\"q>1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:q", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:q=", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\"/>1<", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" about=\"a\">1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:q/\"q\">1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:q=aqa>1</p:part>", 0)]
    [InlineData("<p:part xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:q=\">1</p:part>", 0)]
    public void A_part_element_that_declares_namespaces_gives_its_claim(string packet, int part)
    {
        PdfAClaim.Part(Encoding.ASCII.GetBytes(packet)).Should().Be(part);
    }

    [Theory]
    [InlineData(1024, 1)]
    [InlineData(1025, 0)]
    public void Declarations_longer_than_1024_bytes_are_not_read_past(int length, int part)
    {
        const string Binding = " xmlns:p=\"http://www.aiim.org/pdfa/ns/id/\"";
        const string Empty = " xmlns:q=\"\"";
        var declarations = Binding + " xmlns:q=\"" + new string('q', length - Binding.Length - Empty.Length) + "\"";
        declarations.Length.Should().Be(length);

        PdfAClaim.Part(Encoding.ASCII.GetBytes($"<p:part{declarations}>1</p:part>")).Should().Be(part);
    }

    [Fact]
    public void A_PDF_A_1_claim_whose_element_declares_its_namespace_keeps_a_save_on_a_table()
    {
        var packet = PdfAPrefix + """<rdf:Description rdf:about=""><pdfaid:part xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/">1</pdfaid:part></rdf:Description>""" + PdfASuffix;
        var bytes = Minimal("/Metadata 4 0 R").Stream(4, "/Type /Metadata /Subtype /XML", packet).BuildWithXRefStream(1, compressedObjects: [2, 3]);

        Rewrite(bytes).Sections.Should().Be(XRefSectionKind.Table, "PDF/A-1 admits no cross-reference stream");
    }

    [Fact]
    public void A_name_holding_a_colon_binds_no_prefix_and_takes_none_of_the_sixteen_places()
    {
        // Sixteen bindings under names that are no prefix, then the claim's own: only the last binds.
        var colons = string.Concat(Enumerable.Range(1, 16).Select(i => $"<d xmlns:a:b{i}=\"http://www.aiim.org/pdfa/ns/id/\"/>"));

        PdfAClaim.Part(Encoding.ASCII.GetBytes(colons + """<d xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/>""")).Should().Be(1);
    }

    [Fact]
    public void A_save_asked_for_a_table_decodes_no_metadata()
    {
        // 32 MB of white space before the claim, compressed to a few kilobytes: decoding it allocates the 32 MB.
        var packet = new byte[32 * 1024 * 1024];
        packet.AsSpan().Fill((byte)' ');
        var claim = Encoding.ASCII.GetBytes(PdfAPrefix + """<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/>""" + PdfASuffix);
        claim.CopyTo(packet, packet.Length - claim.Length);
        var compressed = new MemoryStream();

        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(packet);
        }

        // ASCIIHex over Flate, so that the builder's ASCII bodies carry the compressed bytes.
        var hex = Convert.ToHexString(compressed.ToArray()) + ">";
        var file = Minimal("/Metadata 4 0 R")
            .Stream(4, "/Type /Metadata /Subtype /XML /Filter [/ASCIIHexDecode /FlateDecode]", hex)
            .BuildWithXRefStream(1, compressedObjects: [2, 3]);

        foreach (var format in (PdfCrossReferenceFormat[])[PdfCrossReferenceFormat.Table, PdfCrossReferenceFormat.Auto])
        {
            using var document = new PdfReader().Open(file);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var result = document.Save(Stream.Null, new PdfSaveOptions { CrossReference = format });
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            if (format == PdfCrossReferenceFormat.Table)
            {
                allocated.Should().BeLessThan(16 * 1024 * 1024, "a table leaves the claim nothing to decide, under any object stream mode");
            }
            else
            {
                allocated.Should().BeGreaterThan(32 * 1024 * 1024, "Auto decodes the packet to read the claim");
                result.CrossReference.Stream.Should().BeFalse("the claim keeps the document on a table");
            }
        }
    }

    [Fact]
    public void The_claim_is_looked_for_under_sixteen_bindings_at_most()
    {
        static string Bindings(int count) => string.Concat(Enumerable.Range(0, count).Select(i => $"<d xmlns:p{i}=\"http://www.aiim.org/pdfa/ns/id/\"/>"));
        const string Last = """<d xmlns:last="http://www.aiim.org/pdfa/ns/id/" last:part="1"/>""";

        PdfAClaim.Part(Encoding.ASCII.GetBytes(Bindings(16) + Last)).Should().Be(0);
        PdfAClaim.Part(Encoding.ASCII.GetBytes(Bindings(15) + Last)).Should().Be(1);
    }

    [Fact]
    public void A_prefix_of_64_bytes_binds_and_one_of_65_does_not()
    {
        static string Packet(int length)
        {
            var prefix = new string('p', length);
            return $"<d xmlns:{prefix}=\"http://www.aiim.org/pdfa/ns/id/\" {prefix}:part=\"1\"/>";
        }

        PdfAClaim.Part(Encoding.ASCII.GetBytes(Packet(64))).Should().Be(1);
        PdfAClaim.Part(Encoding.ASCII.GetBytes(Packet(65))).Should().Be(0);
    }

    [Fact]
    public void A_claim_whose_packet_reaches_a_limit_under_ThrowOnLimit_is_read_as_absent()
    {
        var packet = PdfAPrefix + """<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/>""" + PdfASuffix;
        var bytes = Minimal("/Metadata 4 0 R")
            .Stream(4, "/Type /Metadata /Subtype /XML /Filter /ASCIIHexDecode", Convert.ToHexString(Encoding.ASCII.GetBytes(packet)) + ">")
            .BuildWithXRefStream(1, compressedObjects: [2, 3]);
        Rewrite(bytes).Sections.Should().Be(XRefSectionKind.Table, "the claim is read under the default limits");

        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 64 }, ThrowOnLimit = true };
        using var document = new PdfReader(options).Open(bytes);

        var result = document.Save(new MemoryStream());

        result.CrossReference.Stream.Should().BeTrue("the claim was not read, and the input's stream is followed");
    }

    [Theory]
    [InlineData("a-b")]
    [InlineData("a_b")]
    [InlineData("a.b")]
    [InlineData("a9b")]
    [InlineData("aZb")]
    [InlineData("a\u00E9b")]
    public void A_prefix_holds_every_byte_an_xml_name_holds(string prefix)
    {
        var packet = $"<d xmlns:{prefix}=\"http://www.aiim.org/pdfa/ns/id/\" {prefix}:part=\"1\"/>";

        PdfAClaim.Part(Encoding.Latin1.GetBytes(packet)).Should().Be(1);
    }

    [Fact]
    public void A_binding_repeated_or_binding_no_prefix_takes_no_place_among_the_sixteen()
    {
        static string Bindings(int count) => string.Concat(Enumerable.Range(0, count).Select(i => $"<d xmlns:p{i}=\"http://www.aiim.org/pdfa/ns/id/\"/>"));
        const string Last = """<d xmlns:last="http://www.aiim.org/pdfa/ns/id/" last:part="1"/>""";
        const string Default = """<d xmlns="http://www.aiim.org/pdfa/ns/id/"/>""";
        const string Repeated = """<d xmlns:p0="http://www.aiim.org/pdfa/ns/id/"/>""";

        PdfAClaim.Part(Encoding.ASCII.GetBytes(Default + Bindings(15) + Last)).Should().Be(1);
        PdfAClaim.Part(Encoding.ASCII.GetBytes(Bindings(15) + Repeated + Last)).Should().Be(1);
    }

    [Theory]
    [InlineData("""<d p:part="1" xmlns:p="http://www.aiim.org/pdfa/ns/id/""")]
    [InlineData("""<d xmlns:p="http://www.aiim.org/pdfa/ns/id/"/><p:part""")]
    public void A_packet_ending_where_the_scan_reads_on_claims_nothing(string packet)
    {
        PdfAClaim.Part(Encoding.ASCII.GetBytes(packet)).Should().Be(0);
    }

    [Fact]
    public void Metadata_that_is_no_stream_claims_nothing()
    {
        var bytes = Minimal("/Metadata 4 0 R").WithObject(4, "<< /Type /Metadata >>").BuildWithXRefStream(1, compressedObjects: [2, 3]);

        Rewrite(bytes).Sections.Should().Be(XRefSectionKind.Stream);
    }

    [Fact]
    public void A_signature_dictionary_and_a_stream_stay_out_of_object_streams()
    {
        var bytes = Minimal("/AcroForm << /Fields [4 0 R] >> /Extra [6 0 R 7 0 R 8 0 R]")
            .WithObject(4, "<< /FT /Sig /T (Signature1) /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /Contents <00> >>")
            .WithObject(6, "<< /Type /DocTimeStamp /Contents <00> >>")
            .WithObject(7, "<< /ByteRange [0 1 2 3] >>")
            .Stream(8, "", "0 0 m")
            .BuildWithXRefStream(1, compressedObjects: [2, 3]);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });

        using var written = new PdfReader().Open(output.ToArray());
        var field = (PdfReference)((PdfArray)((PdfDictionary)written.Catalog!.Get(PdfName.Get("AcroForm"))!)[PdfName.Get("Fields")]!)[0];
        var signature = (PdfReference)((PdfDictionary)written.GetObject(field.Id))[PdfName.Get("V")]!;
        var extra = (PdfArray)written.Catalog![PdfName.Get("Extra")]!;

        Kind(written, field.Id).Should().Be(XRefEntryKind.Compressed, "a signature field is not the signature dictionary");
        Kind(written, signature.Id).Should().Be(XRefEntryKind.Regular, "a /Sig dictionary keeps its /Contents at a byte position");
        Kind(written, ((PdfReference)extra[0]).Id).Should().Be(XRefEntryKind.Regular, "so does a /DocTimeStamp");
        Kind(written, ((PdfReference)extra[1]).Id).Should().Be(XRefEntryKind.Regular, "so does a dictionary giving a /ByteRange");
        Kind(written, ((PdfReference)extra[2]).Id).Should().Be(XRefEntryKind.Regular, "a stream is never in an object stream");
        written.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_catalog_version_dropped_goes_into_an_object_stream_all_the_same()
    {
        var bytes = Minimal("/Version /1.4").BuildWithXRefStream(1, compressedObjects: [2, 3]);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();
        var result = document.Save(output);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteCatalogVersionDropped).Should().BeTrue();
        using var written = new PdfReader().Open(output.ToArray());
        written.Catalog!.ContainsKey(PdfName.Version).Should().BeFalse();
        Kind(written, ((PdfReference)written.Trailer.GetRaw(PdfName.Root)!).Id).Should().Be(XRefEntryKind.Compressed);
    }

    [Fact]
    public void The_lengths_of_streams_are_written_direct_and_never_in_an_object_stream()
    {
        var bytes = Minimal("/Extra 4 0 R")
            .WithObject(4, "<< /Length 5 0 R >>\nstream\n0 0 m\nendstream")
            .WithObject(5, "5")
            .BuildWithXRefStream(1, compressedObjects: [2, 3, 5]);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();
        _ = document.Save(output);

        using var written = new PdfReader().Open(output.ToArray());
        var stream = (PdfStream)written.Catalog!.Get(PdfName.Get("Extra"))!;
        stream.Dictionary.GetRaw(PdfName.Length).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(5);
        written.Diagnostics.Should().BeEmpty();
    }

    /// <summary>Saves <paramref name="bytes"/> and reads back the kind of the output's one section and how many objects its object streams hold.</summary>
    private static (XRefSectionKind Sections, int Compressed, PdfSaveResult Result) Rewrite(byte[] bytes, PdfSaveOptions? options = null)
    {
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();
        var result = document.Save(output, options);

        using var written = new PdfReader().Open(output.ToArray());
        written.Diagnostics.Should().BeEmpty();
        written.Reader.Structure.Sections.Should().ContainSingle();

        var compressed = 0;

        foreach (var (_, entry) in written.Reader.Index)
        {
            compressed += entry.Kind == XRefEntryKind.Compressed ? 1 : 0;
        }

        return (written.Reader.Structure.Sections[0].Kind, compressed, result);
    }

    private static XRefEntryKind Kind(PdfDocument document, PdfObjectId id) =>
        document.Reader.Index.TryGet(id.Number, out var entry) ? entry.Kind : XRefEntryKind.Free;

    /// <summary>A file whose <c>startxref</c> names nothing: its index is rebuilt by a scan.</summary>
    private static byte[] BreakStartXRef(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10;
        var end = text.IndexOf('\n', at);
        return Encoding.Latin1.GetBytes(text[..at] + new string('9', end - at) + text[end..]);
    }

    private static TestPdfBuilder WithMetadata(string description) =>
        Minimal("/Metadata 4 0 R").Stream(4, "/Type /Metadata /Subtype /XML", PdfAPrefix + description + PdfASuffix);

    private static TestPdfBuilder Minimal(string catalogEntries = "") => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalogEntries} >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");
}
