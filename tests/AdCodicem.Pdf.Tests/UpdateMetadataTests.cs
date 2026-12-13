using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;
using static AdCodicem.Pdf.Tests.Pdf20MetadataTests;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The metadata of a document saved as an incremental update (#647): the document information dictionary carried into XMP
/// when the update raises the version to 2.0, and the two forms kept in step in 1.7 where the change set touches either —
/// the packet, the stream it replaces or a new one, the catalog naming it and <c>/Info</c> written as objects of the
/// revision, with a full rewrite's reports.
/// </summary>
public sealed class UpdateMetadataTests
{
    private static readonly PdfName Title = PdfName.Get("Title");

    private static PdfSaveOptions Incremental { get; } = new() { Mode = PdfSaveMode.Incremental };

    private static PdfSaveOptions Pdf20 { get; } = Incremental with { Version = PdfOutputVersion.Pdf20 };

    [Fact]
    public void An_info_edit_in_1_7_is_brought_into_the_packet_written_again_under_its_number()
    {
        var input = WithInfo("/Title (T)", Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">T</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));
        using var document = new PdfReader().Open(input);
        document.SetInfo(InfoWith("/Title", "U"));

        var (result, output) = Save(document, Incremental);

        result.Diagnostics.Contains(PdfDiagnosticCodes.WriteMetadataSynchronized).Should().BeTrue();
        var tail = Tail(output, input);
        tail.Should().Contain("5 0 obj").And.NotContain("1 0 obj", "the catalog names the packet already");
        using var updated = new PdfReader().Open(output);
        updated.Info.GetText(Title).Should().Be("U");
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("U");
        updated.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void An_info_edit_in_1_7_without_a_packet_gives_the_catalog_a_new_one()
    {
        var input = WithInfo("/Title (T)");
        using var document = new PdfReader().Open(input);
        document.SetInfo(InfoWith("/Title", "U"));

        var (_, output) = Save(document, Incremental);

        Tail(output, input).Should().Contain("1 0 obj").And.Contain("/Metadata 5 0 R");
        using var updated = new PdfReader().Open(output);
        updated.Catalog!.GetRaw(PdfName.Metadata).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(5));
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("U");
    }

    [Fact]
    public void A_packet_edit_in_1_7_is_brought_into_info_written_as_a_new_object()
    {
        var input = WithInfo("/Title (T)", Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">T</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));
        using var document = new PdfReader().Open(input);
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Q</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));

        var (result, output) = Save(document, Incremental);

        result.Diagnostics.Contains(PdfDiagnosticCodes.WriteMetadataSynchronized).Should().BeTrue();
        using var updated = new PdfReader().Open(output);
        updated.Info.GetText(Title).Should().Be("Q");
        updated.Trailer.GetRaw(PdfName.Info).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(6), "the file's /Info, which another value may share, is not written over");
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("Q");
    }

    [Fact]
    public void A_packet_the_caller_set_and_the_plan_edits_is_written_once_as_the_plan_s()
    {
        var input = WithInfo("/Title (T) /Author (A)", Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">T</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));
        using var document = new PdfReader().Open(input);
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Q</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));

        var (_, output) = Save(document, Incremental);

        Occurrences(Tail(output, input), "5 0 obj").Should().Be(1);
        using var updated = new PdfReader().Open(output);
        var packet = PacketOf(updated);
        packet.ValueOf(XmpProperty.Title).Should().Be("Q");
        packet.ValueOf(XmpProperty.Author).Should().Be("A", "the packet is given what /Info held that it lacked");
    }

    [Fact]
    public void Two_edits_that_disagree_in_an_update_are_reported_and_xmp_leads()
    {
        var input = WithInfo("/Title (T)", Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">T</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));
        using var document = new PdfReader().Open(input);
        document.SetInfo(InfoWith("/Title", "U"));
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Q</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));

        var (result, output) = Save(document, Incremental);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteMetadataConflict)
            .Which.Message.Should().StartWith("/Title differs from dc:title, both changed");
        var tail = Tail(output, input);
        Occurrences(tail, "4 0 obj").Should().Be(1, "the /Info the caller set is written once, as the plan's");
        using var updated = new PdfReader().Open(output);
        updated.Info.GetText(Title).Should().Be("Q");
    }

    [Fact]
    public void An_update_raised_to_2_0_carries_info_into_xmp_and_keeps_the_dates()
    {
        var input = WithInfo("/Title (T) /CreationDate (D:20200101000000Z)");
        using var document = new PdfReader().Open(input);

        var (result, output) = Save(document, Pdf20);

        result.Version.Should().Be(PdfVersion.Pdf20);
        result.Diagnostics.Contains(PdfDiagnosticCodes.WriteMetadataMovedToXmp).Should().BeTrue();
        using var updated = new PdfReader().Open(output);
        updated.Version.Should().Be(PdfVersion.Pdf20);
        updated.Info!.ContainsKey(Title).Should().BeFalse();
        updated.Info.ContainsKey(PdfName.Get("CreationDate")).Should().BeTrue();
        var packet = PacketOf(updated);
        packet.ValueOf(XmpProperty.Title).Should().Be("T");
        packet.ValueOf(XmpProperty.CreationDate).Should().NotBeNull();
        updated.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void An_update_raised_to_2_0_writes_an_info_left_with_nothing_empty_not_the_previous_one()
    {
        var input = WithInfo("/Title (T)");
        using var document = new PdfReader().Open(input);

        var (_, output) = Save(document, Pdf20);

        using var updated = new PdfReader().Open(output);
        updated.Info.Should().NotBeNull().And.Subject.As<PdfDictionary>().Count.Should().Be(0, "a trailer without /Info would let the previous trailer's be read");
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("T");
    }

    [Fact]
    public void An_update_a_utf8_string_raises_to_2_0_carries_it_into_xmp()
    {
        using var document = new PdfReader().Open(WithInfo("/Author (A)"));
        var info = new PdfDictionary();
        info.Set(Title, new PdfString(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a' }));
        document.SetInfo(info);

        var (result, output) = Save(document, Incremental);

        result.Version.Should().Be(PdfVersion.Pdf20);
        using var updated = new PdfReader().Open(output);
        updated.Info?.ContainsKey(Title).Should().NotBe(true);
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("a");
    }

    [Fact]
    public void An_info_the_caller_set_is_written_as_the_plan_s_under_its_number_in_2_0()
    {
        var input = WithInfo("/Title (T) /ModDate (D:20200101000000Z)");
        using var document = new PdfReader().Open(input);
        var info = document.Info!.Clone();
        info.Set(Title, PdfString.FromText("U"));
        document.SetInfo(info);

        var (_, output) = Save(document, Pdf20);

        Occurrences(Tail(output, input), "4 0 obj").Should().Be(1);
        using var updated = new PdfReader().Open(output);
        updated.Trailer.GetRaw(PdfName.Info).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(4));
        updated.Info!.ContainsKey(Title).Should().BeFalse();
        updated.Info.ContainsKey(PdfName.Get("ModDate")).Should().BeTrue();
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("U");
    }

    [Fact]
    public void A_packet_the_caller_set_directly_in_the_catalog_is_written_as_an_object_of_the_revision()
    {
        var input = WithInfo("/Title (T)");
        using var document = new PdfReader().Open(input);
        var catalog = document.Catalog!.Clone();
        var data = Encoding.ASCII.GetBytes(Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Q</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));
        catalog.Set(PdfName.Metadata, new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(data)));
        document.SetObject(new PdfObjectId(1), catalog);

        var (_, output) = Save(document, Incremental);

        using var updated = new PdfReader().Open(output);
        updated.Catalog!.GetRaw(PdfName.Metadata).Should().BeOfType<PdfReference>();
        updated.Info.GetText(Title).Should().Be("Q");
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("Q");
    }

    [Fact]
    public void An_info_held_directly_in_the_trailer_is_written_as_an_object_of_the_revision()
    {
        var input = OutputVersionTests.Minimal().BuildClassic(1, trailerEntries: "/Info << /Title (T) /ModDate (D:20200101000000Z) >>");
        using var document = new PdfReader().Open(input);

        var (_, output) = Save(document, Pdf20);

        using var updated = new PdfReader().Open(output);
        updated.Trailer.GetRaw(PdfName.Info).Should().BeOfType<PdfReference>();
        updated.Info!.ContainsKey(Title).Should().BeFalse();
        updated.Info.ContainsKey(PdfName.Get("ModDate")).Should().BeTrue();
    }

    [Fact]
    public void A_rebuilt_file_lists_the_packet_it_writes_again_once()
    {
        var input = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Title (T) >>")
            .Stream(5, "/Type /Metadata /Subtype /XML", Encoding.ASCII.GetBytes(Packet($"""<rdf:Description rdf:about="" {Namespaces}/>""")))
            .BuildClassic(1, includeXRef: false, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(input);
        document.SetInfo(InfoWith("/Title", "U"));
        document.WasRepaired.Should().BeTrue();

        var (_, output) = Save(document, Incremental);

        using var updated = new PdfReader().Open(output);
        updated.WasRepaired.Should().BeFalse("the section appended lists every object once, where it is");
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("U");
    }

    [Fact]
    public void An_update_that_touches_no_metadata_in_1_7_writes_none()
    {
        var input = WithInfo("/Title (T)");
        using var document = new PdfReader().Open(input);
        var page = ((PdfDictionary)document.GetObject(3)).Clone();
        page.Set(PdfName.Get("Rotate"), PdfInteger.Create(90));
        document.SetObject(new PdfObjectId(3), page);

        var (result, output) = Save(document, Incremental);

        result.ObjectsWritten.Should().Be(1);
        Tail(output, input).Should().NotContain("/Metadata");
    }

    [Fact]
    public void An_info_the_caller_removed_is_written_empty_so_that_no_earlier_trailer_s_is_read()
    {
        var input = WithInfo("/Title (T)", Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">T</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));
        using var document = new PdfReader().Open(input);
        document.SetInfo(null);

        var (_, output) = Save(document, Incremental);

        using var updated = new PdfReader().Open(output);
        updated.Info?.ContainsKey(Title).Should().NotBe(true, "the /Info the caller removed is not read from the previous trailer");
        PacketOf(updated).ValueOf(XmpProperty.Title).Should().BeNull("the removal takes the packet's value out too");
    }

    [Fact]
    public void An_info_object_the_caller_removed_is_not_the_number_the_plan_writes_it_under()
    {
        var input = WithInfo("/Author (A)", Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">T</rdf:li></rdf:Alt></dc:title></rdf:Description>"""));
        using var document = new PdfReader().Open(input);
        document.RemoveObject(new PdfObjectId(4));

        var (_, output) = Save(document, Incremental);

        using var updated = new PdfReader().Open(output);
        updated.Trailer.GetRaw(PdfName.Info).Should().BeOfType<PdfReference>().Which.Id.Number.Should().NotBe(4);
        updated.Info.GetText(Title).Should().Be("T", "the packet's title is given to the /Info the plan writes");
    }

    [Fact]
    public void An_info_naming_the_catalog_is_not_written_over_it()
    {
        var input = OutputVersionTests.Minimal("/Metadata 5 0 R")
            .Stream(5, "/Type /Metadata /Subtype /XML", Encoding.ASCII.GetBytes(Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">T</rdf:li></rdf:Alt></dc:title></rdf:Description>""")))
            .BuildClassic(1, trailerEntries: "/Info 1 0 R");
        using var document = new PdfReader().Open(input);
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Lang"), PdfString.FromText("fr"));
        document.SetObject(new PdfObjectId(1), catalog);

        var (_, output) = Save(document, Incremental);

        using var updated = new PdfReader().Open(output);
        updated.Catalog!.ContainsKey(PdfName.Get("Pages")).Should().BeTrue("the catalog stays the catalog");
        updated.Catalog.GetText(PdfName.Get("Lang")).Should().Be("fr");
    }

    [Fact]
    public void A_packet_a_catalog_not_held_as_an_object_cannot_name_is_not_added_reported()
    {
        var bytes = WithInfo("/Title (T)");
        var text = Encoding.Latin1.GetString(bytes).Replace("/Root 1 0 R", "/Root << /Type /Catalog /Pages 2 0 R >>", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        document.Catalog.Should().NotBeNull("the reader takes a /Root held directly");
        document.SetInfo(InfoWith("/Title", "U"));

        var (result, output) = Save(document, Incremental);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteMetadataNotMoved)
            .Which.Message.Should().Contain("names no catalog object");
        using var updated = new PdfReader().Open(output);
        updated.Info.GetText(Title).Should().Be("U");
    }

    private static PdfDictionary InfoWith(string key, string value)
    {
        var info = new PdfDictionary();
        info.Set(PdfName.Get(key[1..]), PdfString.FromText(value));
        return info;
    }

    private static (PdfSaveResult Result, byte[] Output) Save(PdfDocument document, PdfSaveOptions options)
    {
        var output = new MemoryStream();
        var result = document.Save(output, options);
        return (result, output.ToArray());
    }

    /// <summary>The revision: what <paramref name="output"/> appends to <paramref name="input"/>, which it must begin with.</summary>
    private static string Tail(byte[] output, byte[] input)
    {
        output.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("an update leaves the file's bytes as they are");
        return Encoding.Latin1.GetString(output, input.Length, output.Length - input.Length);
    }

    private static int Occurrences(string text, string value)
    {
        var count = 0;

        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
