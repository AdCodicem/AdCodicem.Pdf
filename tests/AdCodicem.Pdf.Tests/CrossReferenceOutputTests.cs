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

    [Fact]
    public void Auto_writes_a_stream_after_a_hybrid_file_and_never_a_hybrid_one()
    {
        var file = "documents/invoice/word-invoice-fr.pdf";
        var (sections, compressed, _) = Rewrite(Corpus.Read(file));

        sections.Should().Be(XRefSectionKind.Stream);
        compressed.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Auto_after_a_rebuilt_index_writes_a_stream_where_the_rebuild_found_one()
    {
        var streams = Minimal().BuildWithXRefStream(1, compressedObjects: [2, 3]);
        var table = Minimal().BuildClassic(1);

        Rewrite(BreakStartXRef(streams)).Sections.Should().Be(XRefSectionKind.Stream);
        Rewrite(BreakStartXRef(table)).Sections.Should().Be(XRefSectionKind.Table);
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
        using var document = PdfDocument.Open(Minimal().BuildClassic(1));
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
        loss.Code.Should().Be(PdfDiagnosticCodes.WriteConformanceLost);
        loss.Severity.Should().Be(PdfDiagnosticSeverity.ConformanceLoss);
        loss.Message.Should().Be("The document claims PDF/A-1, which admits no cross-reference stream and no object stream: the save wrote a cross-reference stream, as PdfSaveOptions asked, and the file written does not conform.");

        Rewrite(bytes, new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate }).Result.Diagnostics.Should().ContainSingle().Which.Message
            .Should().Contain("the save wrote a cross-reference stream and object streams,");
        Rewrite(bytes, new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Table }).Result.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="2" pdfaid:conformance="B"/>""")]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="one"/>""")]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://example.com/not-pdfa/" pdfaid:part="1"/>""")]
    [InlineData("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"><pdfaid:part><b>1</b></pdfaid:part></rdf:Description>""")]
    [InlineData("""<rdf:Description rdf:about=""><broken></rdf:Description><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/>""")]
    public void A_document_claiming_another_part_or_nothing_readable_follows_its_input(string description)
    {
        var (sections, _, result) = Rewrite(WithMetadata(description).BuildWithXRefStream(1, compressedObjects: [2, 3]));

        sections.Should().Be(XRefSectionKind.Stream);
        result.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""<?xml version="1.0"?><!DOCTYPE lolz [<!ENTITY lol "lol"><!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;"><!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">]><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1" pdfaid:conformance="&lol3;"/></rdf:RDF></x:xmpmeta>""")]
    [InlineData("""<?xml version="1.0"?><!DOCTYPE x [<!ENTITY part SYSTEM "file:///etc/hostname">]><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="&part;"/></rdf:RDF></x:xmpmeta>""")]
    public void A_packet_with_a_dtd_claims_nothing_and_is_never_expanded(string packet)
    {
        var bytes = Minimal("/Metadata 4 0 R").Stream(4, "/Type /Metadata /Subtype /XML", packet).BuildWithXRefStream(1, compressedObjects: [2, 3]);

        var (sections, _, result) = Rewrite(bytes);

        sections.Should().Be(XRefSectionKind.Stream, "a packet that does not parse claims nothing");
        result.Diagnostics.Should().BeEmpty();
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
        var bytes = Minimal("/AcroForm << /Fields [4 0 R] >> /Extra [6 0 R 7 0 R]")
            .WithObject(4, "<< /FT /Sig /T (Signature1) /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >>")
            .WithObject(6, "<< /Type /DocTimeStamp /Contents <00> >>")
            .WithObject(7, "<< /ByteRange [0 1 2 3] >>")
            .Stream(8, "", "0 0 m")
            .BuildWithXRefStream(1, compressedObjects: [2, 3]);
        using var document = PdfDocument.Open(bytes);
        var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { AllowInvalidatingSignatures = true });

        using var written = PdfDocument.Open(output.ToArray());
        var field = (PdfReference)((PdfArray)((PdfDictionary)written.Catalog!.Get(PdfName.Get("AcroForm"))!)[PdfName.Get("Fields")]!)[0];
        var signature = (PdfReference)((PdfDictionary)written.GetObject(field.Id))[PdfName.Get("V")]!;
        var extra = (PdfArray)written.Catalog![PdfName.Get("Extra")]!;

        Kind(written, field.Id).Should().Be(XRefEntryKind.Compressed, "a signature field is not the signature dictionary");
        Kind(written, signature.Id).Should().Be(XRefEntryKind.Regular, "a /Sig dictionary keeps its /Contents at a byte position");
        Kind(written, ((PdfReference)extra[0]).Id).Should().Be(XRefEntryKind.Regular, "so does a /DocTimeStamp");
        Kind(written, ((PdfReference)extra[1]).Id).Should().Be(XRefEntryKind.Regular, "so does a dictionary giving a /ByteRange");
        written.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_catalog_version_dropped_goes_into_an_object_stream_all_the_same()
    {
        var bytes = Minimal("/Version /1.4").BuildWithXRefStream(1, compressedObjects: [2, 3]);
        using var document = PdfDocument.Open(bytes);
        var output = new MemoryStream();
        var result = document.Save(output);

        result.Diagnostics.Contains(PdfDiagnosticCodes.WriteCatalogVersionDropped).Should().BeTrue();
        using var written = PdfDocument.Open(output.ToArray());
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
        using var document = PdfDocument.Open(bytes);
        var output = new MemoryStream();
        _ = document.Save(output);

        using var written = PdfDocument.Open(output.ToArray());
        var stream = (PdfStream)written.Catalog!.Get(PdfName.Get("Extra"))!;
        stream.Dictionary.GetRaw(PdfName.Length).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(5);
        written.Diagnostics.Should().BeEmpty();
    }

    /// <summary>Saves <paramref name="bytes"/> and reads back the kind of the output's one section and how many objects its object streams hold.</summary>
    private static (XRefSectionKind Sections, int Compressed, PdfSaveResult Result) Rewrite(byte[] bytes, PdfSaveOptions? options = null)
    {
        using var document = PdfDocument.Open(bytes);
        var output = new MemoryStream();
        var result = document.Save(output, options);

        using var written = PdfDocument.Open(output.ToArray());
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
