using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a full rewrite does with the document's two forms of metadata (M03, slice 8; ADR 40): in PDF 2.0 output, the
/// entries of <c>/Info</c> with an XMP equivalent carried into the packet, XMP winning a conflict, a packet that does not
/// parse leaving <c>/Info</c> as it is; in 1.7 output, the two forms brought in step when the change set touches one.
/// </summary>
public sealed class Pdf20MetadataTests
{
    private static readonly PdfSaveOptions Pdf20 = new() { Version = PdfOutputVersion.Pdf20 };

    public static TheoryData<string, string, int, string> EveryProperty => new()
    {
        { "Title", "(Annual report)", (int)XmpProperty.Title, "Annual report" },
        { "Author", "<FEFF00C900760065>", (int)XmpProperty.Author, "Éve" },
        { "Subject", "(Accounts & <notes>)", (int)XmpProperty.Subject, "Accounts & <notes>" },
        { "Keywords", "(ledger, audit)", (int)XmpProperty.Keywords, "ledger, audit" },
        { "Creator", "(Writer)", (int)XmpProperty.Creator, "Writer" },
        { "Producer", "(LibreOffice 7.6)", (int)XmpProperty.Producer, "LibreOffice 7.6" },
        { "Trapped", "/True", (int)XmpProperty.Trapped, "True" },
        { "CreationDate", "(D:20201220180732+03'00')", (int)XmpProperty.CreationDate, "2020-12-20T18:07:32+03:00" },
        { "ModDate", "(D:20240229)", (int)XmpProperty.ModDate, "2024-02-29" },
    };

    [Theory]
    [MemberData(nameof(EveryProperty))]
    public void Each_entry_with_an_xmp_equivalent_is_carried_into_a_new_packet(string key, string value, int index, string expected)
    {
        var property = (XmpProperty)index;
        using var document = new PdfReader().Open(WithInfo($"/{key} {value}"));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var packet = PacketOf(rewritten);
        packet.ValueOf(property).Should().Be(expected);
        var info = XmpPropertyInfo.All[(int)property];

        if (info.StaysInInfo)
        {
            rewritten.Info!.ContainsKey(info.Key).Should().BeTrue("PDF 2.0 keeps the two dates in /Info");
            result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.WriteMetadataSynchronized);
        }
        else
        {
            rewritten.Trailer.ContainsKey(PdfName.Info).Should().BeFalse("an /Info left with nothing is not written");
            var moved = result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataMovedToXmp).Subject;
            moved.Severity.Should().Be(PdfDiagnosticSeverity.Information);
            moved.Message.Should().Contain($"/{key}");
        }
    }

    [Fact]
    public void Info_keeps_its_two_dates_and_its_custom_keys()
    {
        using var document = new PdfReader().Open(WithInfo(
            "/Title (T) /Author (A) /Subject (S) /Keywords (K) /Creator (C) /Producer (P) /Trapped /False /CreationDate (D:2020) /ModDate (D:2021) /Department (Sales)"));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info!.Keys.Select(key => key.Value).Should().BeEquivalentTo("CreationDate", "ModDate", "Department");
        var packet = PacketOf(rewritten);
        Enum.GetValues<XmpProperty>().Select(packet.ValueOf).Should().Equal("T", "A", "S", "K", "C", "P", "False", "2020", "2021");
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataMovedToXmp)
            .Which.Message.Should().Be("PDF 2.0 deprecates /Title, /Author, /Subject, /Keywords, /Creator, /Producer and /Trapped in /Info: they were carried into the XMP metadata, and removed from /Info.");
    }

    [Fact]
    public void A_new_packet_is_wrapped_padded_and_invents_nothing()
    {
        using var document = new PdfReader().Open(WithInfo("/Title (T)"));
        var first = new MemoryStream();
        var second = new MemoryStream();

        _ = document.Save(first, Pdf20);
        _ = document.Save(second, Pdf20);

        second.ToArray().Should().Equal(first.ToArray(), "a save is deterministic");
        using var rewritten = new PdfReader().Open(first.ToArray());
        var metadata = rewritten.Catalog.GetStream(PdfName.Metadata)!;
        metadata.Dictionary.GetName(PdfName.Type)!.Value.Should().Be("Metadata");
        metadata.Dictionary.GetName(PdfName.Subtype)!.Value.Should().Be("XML");
        metadata.Dictionary.ContainsKey(PdfName.Filter).Should().BeFalse("a packet is written uncompressed");
        var text = Encoding.UTF8.GetString(metadata.Decode().Span);
        text.Should().StartWith("<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>").And.EndWith($"{new string(' ', 63)}\n<?xpacket end=\"w\"?>");
        text.Should().NotContain("InstanceID").And.NotContain("DocumentID").And.NotContain("MetadataDate").And.NotContain("CreateDate");
        text.Should().Contain(string.Concat(Enumerable.Repeat($"{new string(' ', 63)}\n", XmpPacketWriter.Padding / 64)));
    }

    [Fact]
    public void A_packet_that_holds_every_value_already_is_written_as_read()
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P)", packet));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Catalog.GetStream(PdfName.Metadata)!.Decode().ToArray().Should().Equal(Encoding.ASCII.GetBytes(packet));
        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.WriteMetadataMovedToXmp);
    }

    [Fact]
    public void A_packet_lacking_values_is_given_them_in_a_description_of_its_own_and_keeps_the_rest()
    {
        var original = Packet("""
            <rdf:Description rdf:about="uuid:1" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="4" pdfaid:rev="2020"/>
            """);
        using var document = new PdfReader().Open(WithInfo("/Title (T) /CreationDate (D:20200101120000Z)", original));
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var text = Encoding.UTF8.GetString(rewritten.Catalog.GetStream(PdfName.Metadata)!.Decode().Span);
        text.Should().Contain("""pdfaid:part="4" pdfaid:rev="2020"/>""");
        text.Should().Contain("""<rdf:Description rdf:about="uuid:1" xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:xmp="http://ns.adobe.com/xap/1.0/">""");
        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;
        packet.ValueOf(XmpProperty.Title).Should().Be("T");
        packet.ValueOf(XmpProperty.CreationDate).Should().Be("2020-01-01T12:00:00Z");
        PdfAClaim.Part(Encoding.UTF8.GetBytes(text)).Should().Be(4);
    }

    public static TheoryData<string, string, string> Conflicts => new()
    {
        { "/Title (Info)", """<dc:title><rdf:Alt><rdf:li xml:lang="x-default">XMP</rdf:li></rdf:Alt></dc:title>""", "/Title differs from dc:title" },
        { "/Author (Info)", "<dc:creator><rdf:Seq><rdf:li>X</rdf:li><rdf:li>Y</rdf:li></rdf:Seq></dc:creator>", "/Author differs from dc:creator" },
        { "/Subject (Info)", """<dc:description><rdf:Alt><rdf:li xml:lang="x-default">XMP</rdf:li></rdf:Alt></dc:description>""", "/Subject differs from dc:description" },
        { "/Keywords (Info)", "<pdf:Keywords>XMP</pdf:Keywords>", "/Keywords differs from pdf:Keywords" },
        { "/Creator (Info)", "<xmp:CreatorTool>XMP</xmp:CreatorTool>", "/Creator differs from xmp:CreatorTool" },
        { "/Producer (Info)", "<pdf:Producer>XMP</pdf:Producer>", "/Producer differs from pdf:Producer" },
        { "/Trapped /True", "<pdf:Trapped>False</pdf:Trapped>", "/Trapped differs from pdf:Trapped" },
        { "/Producer (Info)", """<pdf:Producer rdf:parseType="Resource"><pdf:x>1</pdf:x></pdf:Producer>""", "/Producer differs from pdf:Producer, held in a form the library does not read" },
    };

    [Theory]
    [MemberData(nameof(Conflicts))]
    public void A_value_the_packet_holds_differently_wins_and_the_conflict_is_reported(string infoEntry, string property, string message)
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}>{property}</rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo(infoEntry, packet));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        var conflict = result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict).Subject;
        conflict.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        conflict.Message.Should().Be($"{message}: the XMP metadata, which is authoritative, was kept.");
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataMovedToXmp)
            .Which.Message.Should().Be($"PDF 2.0 deprecates {infoEntry.Split(' ')[0]} in /Info: the packet's value superseded it, and it was removed from /Info.");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Trailer.ContainsKey(PdfName.Info).Should().BeFalse();
        rewritten.Catalog.GetStream(PdfName.Metadata)!.Decode().ToArray().Should().Equal(Encoding.ASCII.GetBytes(packet), "the packet wins, unchanged");
    }

    [Theory]
    [InlineData("/CreationDate (D:20201220150732Z)", "<xmp:CreateDate>2020-12-20T18:07:32+03:00</xmp:CreateDate>", false, null)]
    [InlineData("/CreationDate (D:20201220180732)", "<xmp:CreateDate>2020-12-20T18:07:32+03:00</xmp:CreateDate>", false, null)]
    [InlineData("/CreationDate (D:20201220180732)", "<xmp:CreateDate>2020-12-20T18:07:32.25Z</xmp:CreateDate>", false, null)]
    [InlineData("/ModDate (D:20201220)", "<xmp:ModifyDate>2021-01-01T10:00+01:00</xmp:ModifyDate>", true, "D:202101011000+01'00")]
    [InlineData("/ModDate (D:2020)", "<xmp:ModifyDate>2021</xmp:ModifyDate>", true, "D:2021")]
    public void A_date_naming_another_moment_takes_the_packets(string infoEntry, string property, bool conflict, string? written)
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}>{property}</rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo(infoEntry, packet));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().Be(conflict);
        using var rewritten = new PdfReader().Open(output.ToArray());
        var key = PdfName.Get(infoEntry[1..infoEntry.IndexOf(' ', StringComparison.Ordinal)]);

        if (written is not null)
        {
            rewritten.Info.GetText(key).Should().Be(written);
        }
        else
        {
            rewritten.Info.GetText(key).Should().Be(infoEntry[(infoEntry.IndexOf('(', StringComparison.Ordinal) + 1)..^1], "the same moment, written otherwise, is no conflict");
        }
    }

    public static TheoryData<string, string> UnreadablePackets => new()
    {
        {
            "not well-formed",
            "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"></x:xmpmeta>"
        },
        {
            "billion laughs",
            """
            <?xml version="1.0"?>
            <!DOCTYPE lolz [
              <!ENTITY lol "lol">
              <!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
              <!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">
              <!ENTITY lol4 "&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;">
              <!ENTITY lol5 "&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;">
              <!ENTITY lol6 "&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;">
              <!ENTITY lol7 "&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;">
              <!ENTITY lol8 "&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;">
              <!ENTITY lol9 "&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;">
            ]>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"><pdf:Producer>&lol9;</pdf:Producer></rdf:Description>
            </rdf:RDF></x:xmpmeta>
            """
        },
        {
            "external entity",
            """
            <!DOCTYPE x [ <!ENTITY secret SYSTEM "file:///etc/passwd"> ]>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"><pdf:Producer>&secret;</pdf:Producer></rdf:Description>
            </rdf:RDF></x:xmpmeta>
            """
        },
        {
            // A lone surrogate, which PdfString.FromText would refuse, reaches no value: XML holds none.
            "a reference to a lone surrogate",
            """
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"><pdf:Producer>&#xD800;</pdf:Producer></rdf:Description>
            </rdf:RDF></x:xmpmeta>
            """
        },
        {
            "UTF-16 holding a lone surrogate",
            """
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"><pdf:Producer>LONE</pdf:Producer></rdf:Description>
            </rdf:RDF></x:xmpmeta>
            """
        },
        { "no rdf:RDF", "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"/>" },
        { "an empty rdf:RDF", "<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"/>" },
        { "not text", "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">ÿ</x:xmpmeta>" },
    };

    [Theory]
    [MemberData(nameof(UnreadablePackets))]
    public void A_packet_that_does_not_parse_leaves_info_as_it_is(string shape, string packet)
    {
        // "not text" is Latin-1 bytes that are no UTF-8; "UTF-16 holding a lone surrogate" the packet in UTF-16BE behind its
        // mark, its Producer's value a lone U+D800 the strict decoder refuses; every other shape is ASCII.
        var bytes = shape switch
        {
            "not text" => Encoding.Latin1.GetBytes(packet),
            // Spliced as bytes: an encoder would write U+FFFD in its place.
            "UTF-16 holding a lone surrogate" =>
            [
                0xFE, 0xFF,
                .. Encoding.BigEndianUnicode.GetBytes(packet[..packet.IndexOf("LONE", StringComparison.Ordinal)]),
                0xD8, 0x00,
                .. Encoding.BigEndianUnicode.GetBytes(packet[(packet.IndexOf("LONE", StringComparison.Ordinal) + 4)..]),
            ],
            _ => Encoding.ASCII.GetBytes(packet),
        };
        using var document = new PdfReader().Open(WithInfo("/Producer (P) /CreationDate (D:2020)", bytes));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        var notMoved = result.Diagnostics.Should().ContainSingle().Subject;
        notMoved.Code.Should().Be(PdfDiagnosticCode.WriteMetadataNotMoved);
        notMoved.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        notMoved.Message.Should().StartWith("The packet of the catalog's /Metadata cannot be added to — ").And.EndWith("—: /Info keeps /Producer, which PDF 2.0 deprecates, rather than lose them.");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("P");
        rewritten.Catalog.GetStream(PdfName.Metadata)!.Decode().ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void A_hostile_packet_is_refused_before_any_entity_is_expanded_or_fetched()
    {
        var packet = UnreadablePackets.First(row => row.Data.Item1 == "billion laughs").Data.Item2;

        XmpPacketReader.Read(Encoding.ASCII.GetBytes(packet), out var reason).Should().BeNull();

        reason.Should().Contain("declares a document type");
        Allocations.Least(() => XmpPacketReader.Read(Encoding.ASCII.GetBytes(packet), out _), out _).Should().BeLessThan(1024 * 1024, "nothing was expanded");
    }

    [Fact]
    public void An_entry_that_holds_no_value_of_its_kind_stays_in_info()
    {
        using var document = new PdfReader().Open(WithInfo("/Title 42 /Trapped /Maybe /CreationDate (yesterday) /Subject (bell \x07) /Producer (P)"));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataNotMoved)
            .Which.Message.Should().Be("/Title, /Subject, /Trapped and /CreationDate hold no value of their kind, or text XML cannot hold: they were left where they stand.");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info!.Keys.Select(key => key.Value).Should().BeEquivalentTo("Title", "Trapped", "CreationDate", "Subject");
        PacketOf(rewritten).ValueOf(XmpProperty.Producer).Should().Be("P");
    }

    [Theory]
    [InlineData("true", "True")]
    [InlineData("false", "False")]
    public void A_trapped_boolean_pdf_1_3_wrote_is_carried_as_its_name(string value, string expected)
    {
        using var document = new PdfReader().Open(WithInfo($"/Trapped {value}"));
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Trapped).Should().Be(expected);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("2", true)]
    [InlineData("3", true)]
    [InlineData("4", false)]
    public void A_pdf_a_1_2_or_3_claim_is_reported_lost_in_pdf_2_0(string part, bool lost)
    {
        var packet = Packet($"""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"><pdfaid:part>{part}</pdfaid:part></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo(string.Empty, packet));

        var result = document.Save(new MemoryStream(), Pdf20);
        var kept = document.Save(new MemoryStream());

        var loss = result.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteConformanceLost);
        if (lost)
        {
            loss.Should().ContainSingle().Which.Severity.Should().Be(PdfDiagnosticSeverity.ConformanceLoss);
        }
        else
        {
            loss.Should().BeEmpty();
        }

        kept.Diagnostics.Should().BeEmpty("the version it declares keeps its claim");
    }

    [Fact]
    public void A_document_without_info_or_packet_gets_no_packet()
    {
        using var document = new PdfReader().Open(OutputVersionTests.Minimal().BuildClassic(1));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Should().BeEmpty();
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse();
    }

    [Theory]
    [InlineData("/Metadata 9 0 R", "9 0 obj << /Type /Metadata >> endobj")]
    [InlineData("/Metadata 9 0 R", null)]
    public void A_metadata_entry_that_names_no_stream_is_given_the_new_packet(string catalogEntry, string? object9)
    {
        var builder = OutputVersionTests.Minimal(catalogEntry).WithObject(4, "<< /Title (T) >>");

        if (object9 is not null)
        {
            builder = builder.WithObject(9, "<< /Type /Metadata >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1, trailerEntries: "/Info 4 0 R"));
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("T");
    }

    [Fact]
    public void A_direct_metadata_stream_an_invalid_file_writes_is_read_and_replaced()
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="4"/>""");
        var bytes = OutputVersionTests.Minimal($"/Metadata << /Type /Metadata /Subtype /XML /Length {packet.Length} >>\nstream\n{packet}\nendstream")
            .WithObject(4, "<< /Title (T) >>").BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.ValueOf(XmpProperty.Title).Should().Be("T");
        PdfAClaim.Part(rewritten.Catalog!).Should().Be(4);
    }

    [Fact]
    public void A_packet_in_utf_16_is_edited_in_utf_16()
    {
        var text = Packet("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="P"/>""");
        byte[] bytes = [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)];
        using var document = new PdfReader().Open(WithInfo("/Title (\\351t\\351)", bytes));
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var written = rewritten.Catalog.GetStream(PdfName.Metadata)!.Decode().ToArray();
        written[..2].Should().Equal(0xFE, 0xFF);
        var packet = XmpPacketReader.Read(written, out _)!;
        packet.Encoding.Should().BeOfType<UnicodeEncoding>();
        packet.ValueOf(XmpProperty.Title).Should().Be("été");
        packet.ValueOf(XmpProperty.Producer).Should().Be("P");
    }

    [Fact]
    public void A_round_trip_in_1_7_touches_neither_form_even_where_they_disagree()
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="XMP"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (Info)", packet));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Pdf17);
        result.Diagnostics.Should().BeEmpty();
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("Info");
        rewritten.Catalog.GetStream(PdfName.Metadata)!.Decode().ToArray().Should().Equal(Encoding.ASCII.GetBytes(packet));
    }

    [Fact]
    public void An_info_edit_in_1_7_brings_the_packet_in_step()
    {
        var packet = Packet("""
            <rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="Old" pdf:Keywords="k"/>
            <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Old</rdf:li></rdf:Alt></dc:title></rdf:Description>
            """);
        using var document = new PdfReader().Open(WithInfo("/Producer (Old) /Title (Old) /Keywords (k)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Producer"), PdfString.FromText("New"));
        info.Set(PdfName.Get("Title"), PdfString.FromText("Nouveau é"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            "The metadata was brought in step with the other form: /Title to dc:title and /Producer to pdf:Producer.");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("New", "1.7 output keeps both forms");
        var text = Encoding.UTF8.GetString(rewritten.Catalog.GetStream(PdfName.Metadata)!.Decode().Span);
        text.Should().Contain("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Keywords="k"/>""", "the old values are taken out, the rest kept");
        text.Should().NotContain("Old");
        var read = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;
        read.ValueOf(XmpProperty.Producer).Should().Be("New");
        read.ValueOf(XmpProperty.Title).Should().Be("Nouveau é");
        read.SpansOf(XmpProperty.Producer).Should().ContainSingle();
    }

    [Fact]
    public void An_info_edit_in_1_7_gives_a_document_without_a_packet_one()
    {
        using var document = new PdfReader().Open(OutputVersionTests.Minimal().BuildClassic(1));
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Author"), PdfString.FromText("A"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.WriteMetadataSynchronized);
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Author).Should().Be("A");
        rewritten.Info.GetText(PdfName.Get("Author")).Should().Be("A");
    }

    [Fact]
    public void A_packet_edit_in_1_7_brings_info_in_step()
    {
        using var document = new PdfReader().Open(WithInfo("/Producer (Old) /Author (Kept)", Packet(string.Empty)));
        var edited = Packet("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" xmlns:xmp="http://ns.adobe.com/xap/1.0/" pdf:Producer="Nouveau Ω" pdf:Trapped="Unknown" xmp:ModifyDate="2021-03-04T05:06:07-02:30"/>""");
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.UTF8.GetBytes(edited))));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            "The metadata was brought in step with the other form: /Author to dc:creator, pdf:Producer to /Producer, pdf:Trapped to /Trapped and xmp:ModifyDate to /ModDate.");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("Nouveau Ω");
        rewritten.Info!.Get(PdfName.Get("Producer")).Should().BeOfType<PdfString>().Which.Bytes.Span[..2].ToArray().Should().Equal(0xFE, 0xFF);
        rewritten.Info.GetName(PdfName.Get("Trapped"))!.Value.Should().Be("Unknown");
        rewritten.Info.GetText(PdfName.Get("ModDate")).Should().Be("D:20210304050607-02'30");
        rewritten.Info.GetText(PdfName.Get("Author")).Should().Be("Kept", "nothing is removed from the form that follows");
    }

    [Fact]
    public void A_packet_set_again_unchanged_beside_an_info_edit_lets_the_info_edit_lead()
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="XMP"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (Info)", packet));
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Producer"), PdfString.FromText("Mine"));
        info.Set(PdfName.Get("Title"), PdfString.FromText("Only here"));
        document.SetInfo(info);
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(packet))));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("the caller changed /Producer in /Info only (#643)");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("Mine");
        PacketOf(rewritten).ValueOf(XmpProperty.Producer).Should().Be("Mine");
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("Only here");
    }

    [Fact]
    public void An_info_edit_in_2_0_leads_a_packet_the_caller_did_not_touch()
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="Old"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (Old)", packet));
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Producer"), PdfString.FromText("New"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("the caller's edit is the newer value");
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataSynchronized).Should().BeTrue();
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Producer).Should().Be("New");
        rewritten.Trailer.ContainsKey(PdfName.Info).Should().BeFalse();
    }

    [Fact]
    public void A_packet_edit_in_2_0_is_followed_without_a_conflict()
    {
        using var document = new PdfReader().Open(WithInfo("/Producer (Old)", Packet(string.Empty)));
        var edited = Packet("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="New"/>""");
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(edited))));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.WriteMetadataMovedToXmp);
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Producer).Should().Be("New");
    }

    [Fact]
    public void A_value_from_the_packet_info_cannot_hold_is_reported()
    {
        using var document = new PdfReader().Open(WithInfo(string.Empty, Packet(string.Empty)));
        var edited = Packet("""<rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Trapped="Perhaps"/>""");
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(edited))));

        var result = document.Save(new MemoryStream());

        result.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            "pdf:Trapped holds no value of its kind, or text XML cannot hold: it was left where it stands.");
    }

    [Fact]
    public void A_property_holding_markup_item_after_item_is_read_in_time_linear_in_its_length()
    {
        var items = string.Concat(Enumerable.Repeat("a<b/>", 200_000));
        var packet = Encoding.ASCII.GetBytes(Packet($"""<rdf:Description rdf:about="" {Namespaces}><pdf:Producer>{items}</pdf:Producer></rdf:Description>"""));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var read = XmpPacketReader.Read(packet, out _);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5), "a megabyte of markup is read once, not once for each element");
        read!.Has(XmpProperty.Producer).Should().BeTrue();
        read.ValueOf(XmpProperty.Producer).Should().BeNull("a value that holds markup is not read");
    }

    [Theory]
    [InlineData("D:00000101000000+05'00", "0000-01-01T00:00:00+05:00", true)]
    [InlineData("D:99991231235959-23'59", "9999-12-31T23:59:59-23:59", true)]
    [InlineData("D:20200228230000-02'00", "2020-02-29T01:00:00Z", true)]
    [InlineData("D:20210228230000-02'00", "2021-03-01T01:00:00Z", true)]
    [InlineData("D:20201231230000-02'00", "2021-01-01T01:00:00Z", true)]
    [InlineData("D:20200101", "2020-01-01T00:00:01Z", false)]
    public void Two_dates_name_the_same_moment_across_the_calendars_edges(string pdf, string xmp, bool same)
    {
        MetadataDate.TryParsePdf(pdf, out var left).Should().BeTrue();
        MetadataDate.TryParseXmp(xmp, out var right).Should().BeTrue();

        left.SameMoment(right).Should().Be(same);
    }

    [Theory]
    [InlineData("D:20240229120000Z'", "2024-02-29T12:00:00Z")]
    [InlineData("D:20240229120000Z00'00'", "2024-02-29T12:00:00Z")]
    [InlineData("D:20240229120000+01'00'", "2024-02-29T12:00:00+01:00")]
    [InlineData("20240229", "2024-02-29")]
    public void A_pdf_date_as_producers_write_it_reads(string pdf, string xmp)
    {
        MetadataDate.TryParsePdf(pdf, out var date).Should().BeTrue();

        date.ToXmp().Should().Be(xmp);
    }

    [Theory]
    [InlineData("D:2024022912000Z")]
    [InlineData("D:20241329")]
    [InlineData("D:20240229120000Z''")]
    [InlineData("D:20240229120000+24'00")]
    [InlineData("D:20240229120000X")]
    public void A_pdf_date_out_of_its_form_is_none(string pdf) =>
        MetadataDate.TryParsePdf(pdf, out _).Should().BeFalse();

    [Theory]
    [InlineData("documents/invoice/libreoffice-invoice-fr.pdf")]
    [InlineData("documents/report/libreoffice-report-fr.pdf")]
    [InlineData("documents/archival/libreoffice-report-pdfa2b.pdf")]
    public void Libreoffice_dates_are_carried_into_xmp(string file)
    {
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));
        var output = new MemoryStream();

        var result = original.Save(output, Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataNotMoved).Should().BeFalse("LibreOffice's Z' is a date");
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.CreationDate).Should().NotBeNull();
    }

    [Fact]
    public void Simple_text_where_xmp_asks_for_an_array_is_read_as_its_value()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title>T</dc:title><dc:creator>A</dc:creator></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Title (T) /Author (A)", packet));

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("FOP writes a title as text, and it is the same");
    }

    [Fact]
    public void The_indirect_values_of_the_entries_moved_are_not_counted_as_objects_nothing_refers_to()
    {
        var bytes = OutputVersionTests.Minimal().WithObject(4, "<< /Title 5 0 R /Producer 6 0 R >>").WithObject(5, "(T)").WithObject(6, "(P)")
            .BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteUnreferencedDropped).Should().BeFalse("they went into the packet, reported so");
    }

    [Fact]
    public void A_replaced_packet_s_indirect_length_is_not_counted_as_an_object_nothing_refers_to()
    {
        var packet = Packet(string.Empty);
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Title (T) /CreationDate (D:2020) >>")
            .WithObject(5, $"<< /Type /Metadata /Subtype /XML /Length 6 0 R >>\nstream\n{packet}\nendstream").WithObject(6, packet.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteUnreferencedDropped).Should().BeFalse();
    }

    [Fact]
    public void An_unqualified_about_is_repeated_by_the_description_added()
    {
        var packet = Packet("""<rdf:Description about="uuid:9" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Title (T)", packet));
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        Encoding.UTF8.GetString(rewritten.Catalog.GetStream(PdfName.Metadata)!.Decode().Span).Should().Contain("""<rdf:Description rdf:about="uuid:9" """);
    }

    [Fact]
    public void An_info_that_names_the_catalog_is_left_as_it_is()
    {
        var bytes = OutputVersionTests.Minimal("/Title (T)").BuildClassic(1, trailerEntries: "/Info 1 0 R");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Catalog!.GetName(PdfName.Type)!.Value.Should().Be("Catalog");
        rewritten.Catalog!.ContainsKey(PdfName.Pages).Should().BeTrue();
    }

    [Fact]
    public void A_packet_whose_data_does_not_decode_whole_is_not_edited()
    {
        var packet = Encoding.ASCII.GetBytes(Packet(string.Empty));
        var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(packet);
        }

        var cut = compressed.ToArray()[..^8];
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Title (T) >>")
            .Stream(5, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", cut).BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataNotMoved)
            .Which.Message.Should().Contain("its data does not decode whole");
    }

    [Fact]
    public void An_empty_entry_is_removed_and_not_carried()
    {
        using var document = new PdfReader().Open(WithInfo("/Subject () /Title (T)"));
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var packet = PacketOf(rewritten);
        packet.Has(XmpProperty.Subject).Should().BeFalse("an empty text carries nothing");
        packet.ValueOf(XmpProperty.Title).Should().Be("T");
        rewritten.Trailer.ContainsKey(PdfName.Info).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public void An_entry_the_caller_cleared_clears_the_packet_s(PdfOutputVersion? version)
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Old</rdf:li></rdf:Alt></dc:title></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Title (Old)", packet));
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText(string.Empty));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output, new PdfSaveOptions { Version = version });

        result.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized && diagnostic.Message.Contains("dc:title cleared as /Title is", StringComparison.Ordinal));
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).Has(XmpProperty.Title).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public void An_entry_the_caller_cleared_clears_the_packet_s_translations_beside_an_empty_default(PdfOutputVersion? version)
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title><rdf:Alt><rdf:li xml:lang="x-default"></rdf:li><rdf:li xml:lang="fr">Rapport</rdf:li></rdf:Alt></dc:title></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Title (Old)", packet));
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText(string.Empty));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output, new PdfSaveOptions { Version = version });

        result.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized && diagnostic.Message.Contains("dc:title cleared as /Title is", StringComparison.Ordinal));
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).Has(XmpProperty.Title).Should().BeFalse("a reader that picks the title by locale would show the translation");
    }

    [Fact]
    public void An_entry_the_caller_changed_keeps_the_packet_s_translations()
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Contract</rdf:li><rdf:li xml:lang="fr">Contrat</rdf:li></rdf:Alt></dc:title></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Title (Contract)", packet));
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText("Agreement"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("Agreement");
        PacketOf(rewritten).OtherLanguagesOf(XmpProperty.Title).Should().Equal([new XmpLanguageItem("fr", "Contrat")], "a save edits the document's own title, an assembly's information replaces the base part's");
    }

    [Fact]
    public void An_entry_that_agrees_with_a_property_that_declares_its_namespace_is_no_conflict()
    {
        var packet = Packet("""<rdf:Description rdf:about=""><dc:title xmlns:dc="http://purl.org/dc/elements/1.1/"><rdf:Alt><rdf:li xml:lang="x-default">Rapport</rdf:li></rdf:Alt></dc:title><xmp:CreateDate xmlns:xmp="http://ns.adobe.com/xap/1.0/">2026-09-13T12:52:15+00:00</xmp:CreateDate></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Title (Rapport) /CreationDate (D:20260913125215Z)", packet));

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse();
    }

    [Fact]
    public void An_empty_entry_removed_in_2_0_is_reported_as_removed_not_carried()
    {
        using var document = new PdfReader().Open(WithInfo("/Title () /Author (A)"));

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataMovedToXmp).Select(diagnostic => diagnostic.Message).Should().Equal(
            "PDF 2.0 deprecates /Title in /Info, which holds an empty text, which carries nothing: it was removed from /Info.",
            "PDF 2.0 deprecates /Author in /Info: it was carried into the XMP metadata, and removed from /Info.");
    }

    [Fact]
    public void A_packet_whose_flate_data_lacks_its_checksum_is_edited()
    {
        var packet = Encoding.ASCII.GetBytes(Packet(string.Empty));
        var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(packet);
        }

        var unchecked_ = compressed.ToArray()[..^4];
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Title (T) >>")
            .Stream(5, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", unchecked_).BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataNotMoved).Should().BeFalse("the data decoded whole, unchecked");
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("T");
    }

    [Fact]
    public void A_moved_value_the_caller_changed_is_not_counted_as_an_object_nothing_refers_to()
    {
        var bytes = OutputVersionTests.Minimal().WithObject(4, "<< /Title 6 0 R >>").WithObject(6, "(Old)").BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);
        document.SetObject(new PdfObjectId(6, 0), PdfString.FromText("New"));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteUnreferencedDropped).Should().BeFalse();
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("New");
    }

    [Fact]
    public void An_info_that_names_a_page_leaves_the_page_as_it_is()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Title (T) >>")
            .BuildClassic(1, trailerEntries: "/Info 3 0 R");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var page = rewritten.Catalog.GetDictionary(PdfName.Pages).GetArray(PdfName.Kids)![0].Resolved().Should().BeOfType<PdfDictionary>().Subject;
        page.GetName(PdfName.Type)!.Value.Should().Be("Page");
        page.ContainsKey(PdfName.MediaBox).Should().BeTrue();
        page.ContainsKey(PdfName.Get("Title")).Should().BeTrue("the page is written as the file holds it");
        rewritten.Info!.ContainsKey(PdfName.Get("Title")).Should().BeFalse("the information dictionary's title went into the packet");
        rewritten.Info.Should().NotBeSameAs(page);
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("T");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public void An_empty_entry_carried_over_from_the_file_clears_nothing(PdfOutputVersion? version)
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Real title</rdf:li></rdf:Alt></dc:title></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Title () /Author (A)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Author"), PdfString.FromText("B"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output, new PdfSaveOptions { Version = version });

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("an empty text holds no value to conflict");
        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.ValueOf(XmpProperty.Title).Should().Be("Real title", "the caller changed /Author, not /Title");
        read.ValueOf(XmpProperty.Author).Should().Be("B");
    }

    [Fact]
    public void An_empty_entry_against_a_packet_value_is_no_conflict_in_a_round_trip()
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:description><rdf:Alt><rdf:li xml:lang="x-default">Real</rdf:li></rdf:Alt></dc:description></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Subject ()", packet));

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Select(diagnostic => diagnostic.Message).Should().Equal(
            "PDF 2.0 deprecates /Subject in /Info, which holds an empty text, which carries nothing: it was removed from /Info.");
    }

    [Theory]
    [InlineData("<FEFF>")]
    [InlineData("(Old)")]
    public void An_entry_carried_over_unchanged_from_the_file_does_not_lead_the_packet(string title)
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title><rdf:Alt><rdf:li xml:lang="x-default">X</rdf:li></rdf:Alt></dc:title></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo($"/Title {title} /Author (A)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Author"), PdfString.FromText("B"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("X", "the caller changed /Author, and XMP is authoritative for the rest");
        PacketOf(rewritten).ValueOf(XmpProperty.Author).Should().Be("B");
    }

    [Fact]
    public void An_entry_the_caller_emptied_through_its_indirect_value_clears_the_packet_s()
    {
        var packet = Packet("""<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Old</rdf:li></rdf:Alt></dc:title></rdf:Description>""");
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Title 6 0 R >>").WithObject(6, "(Old)")
            .Stream(5, "/Type /Metadata /Subtype /XML", Encoding.ASCII.GetBytes(packet)).BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);
        document.SetObject(new PdfObjectId(6, 0), PdfString.FromText(string.Empty));
        document.SetInfo(document.Info!.Clone());
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).Has(XmpProperty.Title).Should().BeFalse();
    }

    // The tests below hold the defenses of the packet's reading, of the text XML can hold, of the dates and of the plan's
    // refusals: each fails on a mutant of them (ADR 53).

    public static TheoryData<string, byte[], Encoding, byte[]> MisencodedPackets => new()
    {
        { "UTF-32BE", [0x00, 0x00, 0xFE, 0xFF], new UTF32Encoding(bigEndian: true, byteOrderMark: false), [0x00, 0x11, 0x00, 0x00] },
        { "UTF-32LE", [0xFF, 0xFE, 0x00, 0x00], new UTF32Encoding(bigEndian: false, byteOrderMark: false), [0x00, 0x00, 0x11, 0x00] },
        { "UTF-8 with its mark", [0xEF, 0xBB, 0xBF], new UTF8Encoding(false), [0xFF] },
        { "UTF-16BE with its mark", [0xFE, 0xFF], new UnicodeEncoding(bigEndian: true, byteOrderMark: false), [0xD8, 0x00] },
        { "UTF-16LE with its mark", [0xFF, 0xFE], new UnicodeEncoding(bigEndian: false, byteOrderMark: false), [0x00, 0xD8] },
        { "UTF-16BE", [], new UnicodeEncoding(bigEndian: true, byteOrderMark: false), [0xD8, 0x00] },
        { "UTF-16LE", [], new UnicodeEncoding(bigEndian: false, byteOrderMark: false), [0x00, 0xD8] },
        { "UTF-8", [], new UTF8Encoding(false), [0xFF] },
    };

    [Theory]
    [MemberData(nameof(MisencodedPackets))]
    public void A_byte_sequence_its_encoding_does_not_hold_makes_the_packet_unreadable(string encodingName, byte[] mark, Encoding encoding, byte[] invalid)
    {
        _ = encodingName;
        var text = Packet($"""<rdf:Description rdf:about="" {Namespaces}><pdf:Producer>P#</pdf:Producer></rdf:Description>""");
        var cut = text.IndexOf('#', StringComparison.Ordinal);
        byte[] bytes = [.. mark, .. encoding.GetBytes(text[..cut]), .. invalid, .. encoding.GetBytes(text[(cut + 1)..])];

        XmpPacketReader.Read(bytes, out var reason).Should().BeNull();

        reason.Should().Be("its bytes are not text in the encoding they announce");
    }

    [Theory]
    [InlineData("\r")]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void A_packet_s_places_are_found_whatever_breaks_its_lines(string lineBreak)
    {
        var description = $"""<rdf:Description rdf:about=""{lineBreak} {Namespaces}>{lineBreak}<pdf:Producer>P</pdf:Producer>{lineBreak}</rdf:Description>""";
        var text = Packet(description).ReplaceLineEndings(lineBreak) + lineBreak;

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out var reason);

        packet.Should().NotBeNull(reason);
        packet!.InsertAt.Should().Be(text.IndexOf("</rdf:RDF>", StringComparison.Ordinal));
        var span = packet.SpansOf(XmpProperty.Producer).Should().ContainSingle().Subject;
        text[span.Start..span.End].Should().Be("<pdf:Producer>P</pdf:Producer>");
    }

    [Fact]
    public void An_empty_property_the_library_does_not_know_hides_none_after_it()
    {
        var packet = XmpPacketReader.Read(
            Encoding.UTF8.GetBytes(Packet($"""<rdf:Description rdf:about="" {Namespaces} xmlns:foo="urn:foo"><foo:bar/><pdf:Producer>P</pdf:Producer></rdf:Description>""")),
            out var reason);

        packet.Should().NotBeNull(reason);
        packet!.ValueOf(XmpProperty.Producer).Should().Be("P");
    }

    [Theory]
    [InlineData("a<rdf:Seq><rdf:li>b</rdf:li></rdf:Seq>")]
    [InlineData("<![CDATA[a]]><rdf:Seq><rdf:li>b</rdf:li></rdf:Seq>")]
    [InlineData("<rdf:Seq><rdf:li>a</rdf:li></rdf:Seq><rdf:Seq><rdf:li>b</rdf:li></rdf:Seq>")]
    public void An_array_beside_text_or_another_array_is_not_read(string content)
    {
        var packet = XmpPacketReader.Read(
            Encoding.UTF8.GetBytes(Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:creator>{content}</dc:creator></rdf:Description>""")),
            out var reason);

        packet.Should().NotBeNull(reason);
        packet!.Has(XmpProperty.Author).Should().BeTrue();
        packet.ValueOf(XmpProperty.Author).Should().BeNull("a value that holds more than one array is not read");
    }

    [Theory]
    [InlineData("""pdf:Producer="" """, """ pdf:Producer="" """)]
    [InlineData("""pdf:Producer = 'P' """, """ pdf:Producer = 'P' """)]
    public void A_property_written_as_an_attribute_is_placed_through_its_closing_quote(string attribute, string expected)
    {
        var text = Packet($"""<rdf:Description rdf:about="" {attribute}{Namespaces}/>""");

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out var reason);

        packet.Should().NotBeNull(reason);
        var span = packet!.SpansOf(XmpProperty.Producer).Should().ContainSingle().Subject;
        text[span.Start..span.End].Should().Be(expected.TrimEnd());
    }

    [Theory]
    [InlineData("""<pdf:Producer rdf:resource="a>b"/>""")]
    [InlineData("""<pdf:Producer rdf:resource='a>b'/>""")]
    [InlineData("""<pdf:Producer rdf:resource='a">b' xml:lang="x>y"/>""")]
    public void An_empty_property_is_placed_through_the_end_of_its_tag_whatever_its_quoted_values_hold(string element)
    {
        var text = Packet($"""<rdf:Description rdf:about="" {Namespaces}>{element}</rdf:Description>""");

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out var reason);

        packet.Should().NotBeNull(reason);
        var span = packet!.SpansOf(XmpProperty.Producer).Should().ContainSingle().Subject;
        text[span.Start..span.End].Should().Be(element);
    }

    [Theory]
    [InlineData('\u001F')]
    [InlineData('\uFFFF')]
    public void The_last_control_character_and_the_last_noncharacter_are_text_xml_cannot_hold(char c) =>
        XmpPacketWriter.IsRepresentable($"a{c}b").Should().BeFalse();

    [Theory]
    [InlineData("D:202")]
    [InlineData("D:20240001")]
    [InlineData("D:20240100")]
    [InlineData("D:20240132")]
    [InlineData("D:2024010124")]
    [InlineData("D:202401011060")]
    [InlineData("D:20240101100060")]
    [InlineData("D:20240101120000+01'00'x")]
    public void A_pdf_date_with_a_field_out_of_its_range_or_its_length_is_none(string pdf) =>
        MetadataDate.TryParsePdf(pdf, out _).Should().BeFalse();

    [Theory]
    [InlineData("2024-01-01T10:00.5")]
    [InlineData("2024-01-01x")]
    public void An_xmp_date_with_a_fraction_but_no_seconds_or_with_text_after_it_is_none(string xmp) =>
        MetadataDate.TryParseXmp(xmp, out _).Should().BeFalse();

    public static TheoryData<string, string, PdfReaderLimits> PacketsDecodedInPart
    {
        get
        {
            var hex = Convert.ToHexString(Encoding.ASCII.GetBytes(Packet(string.Empty)));
            return new()
            {
                { "/Filter [/ASCIIHexDecode /ASCIIHexDecode]", Convert.ToHexString(Encoding.ASCII.GetBytes(hex)), PdfReaderLimits.Default with { MaxFilterChainLength = 1 } },
                { "/Filter /ASCIIHexDecode", hex, PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } },
                { string.Empty, Packet(string.Empty), PdfReaderLimits.Default with { MaxStreamLength = 100 } },
                { "/Filter 9 0 R", hex, PdfReaderLimits.Default with { MaxObjectLength = 1000 } },
            };
        }
    }

    [Theory]
    [MemberData(nameof(PacketsDecodedInPart))]
    public void A_packet_a_guard_left_encoded_or_cut_is_not_edited(string filter, string data, PdfReaderLimits limits)
    {
        // The filter the last row names is an object past the guard on an object's length.
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Title (T) >>")
            .Stream(5, $"/Type /Metadata /Subtype /XML {filter}", data).WithObject(9, $"[/ASCIIHexDecode{new string(' ', 2000)}]")
            .BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(bytes);

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataNotMoved)
            .Which.Message.Should().Contain("its data does not decode whole");
    }

    [Fact]
    public void An_info_that_names_the_catalog_gives_none_of_the_catalog_s_entries_to_a_packet()
    {
        var bytes = OutputVersionTests.Minimal("/Title (T)").BuildClassic(1, trailerEntries: "/Info 1 0 R");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataMovedToXmp).Should().BeFalse("the catalog is no information dictionary");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse();
        rewritten.Catalog!.GetText(PdfName.Get("Title")).Should().Be("T");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public void An_entry_the_caller_removed_from_info_is_taken_out_of_the_packet(PdfOutputVersion? version)
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:creator><rdf:Seq><rdf:li>A</rdf:li></rdf:Seq></dc:creator><pdf:Producer>P</pdf:Producer></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Author (A) /Producer (P)", packet));
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get("Author"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output, new PdfSaveOptions { Version = version });

        result.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized && diagnostic.Message.Contains("dc:creator removed as /Author is", StringComparison.Ordinal));
        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.Has(XmpProperty.Author).Should().BeFalse("the caller removed /Author");
        read.ValueOf(XmpProperty.Producer).Should().Be("P");
        (rewritten.Info?.ContainsKey(PdfName.Get("Author")) ?? false).Should().BeFalse();
    }

    [Fact]
    public void Info_removed_whole_takes_its_entries_out_of_the_packet()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P" pdf:Keywords="K"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P)", packet));
        document.SetInfo(null);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.Has(XmpProperty.Producer).Should().BeFalse("the caller removed /Info, and /Producer with it");
        read.ValueOf(XmpProperty.Keywords).Should().Be("K", "/Info never held /Keywords");
        rewritten.Info!.Keys.Select(key => key.Value).Should().Equal(["Keywords"], "an entry the caller did not touch is given to the form that lacks it");
    }

    [Fact]
    public void A_property_the_caller_did_not_change_in_the_packet_does_not_lead_info()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="XMP"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (Info) /Title (T)", original));
        var edited = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="XMP" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" pdfuaid:part="1"/>""");
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(edited))));

        var result = document.Save(new MemoryStream());

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict)
            .Which.Message.Should().StartWith("/Producer differs from pdf:Producer", "the file's disagreement is the file's, not the caller's edit");
    }

    [Fact]
    public void A_property_the_caller_left_out_of_a_new_packet_is_given_back_from_info()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P" pdf:Keywords="K"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P) /Keywords (K)", original));
        var edited = Packet("""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="2" pdfaid:conformance="B"/>""");
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(edited))));
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("P", "a caller who writes a new packet rarely means to drop what /Info holds");
        var read = PacketOf(rewritten);
        read.ValueOf(XmpProperty.Producer).Should().Be("P");
        read.ValueOf(XmpProperty.Keywords).Should().Be("K");
    }

    [Theory]
    [InlineData("/CreationDate (Tue Sep 14 2009)", "CreationDate", (int)XmpProperty.CreationDate, "<xmp:CreateDate>2009-09-14</xmp:CreateDate>")]
    [InlineData("/Producer (P\\001)", "Producer", (int)XmpProperty.Producer, "<pdf:Producer>P</pdf:Producer>")]
    public void An_unreadable_entry_the_caller_removed_takes_the_packet_s_value_out(string entry, string key, int index, string xmp)
    {
        var property = (XmpProperty)index;
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}>{xmp}</rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo($"{entry} /Author (A)", packet));
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get(key));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).Has(property).Should().BeFalse();
        rewritten.Info!.ContainsKey(PdfName.Get(key)).Should().BeFalse("the removal is not given back");
    }

    [Fact]
    public void An_empty_entry_the_caller_removed_takes_nothing_out_of_the_packet()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:description><rdf:Alt><rdf:li xml:lang="x-default">x</rdf:li></rdf:Alt></dc:description></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Subject () /Author (A)", packet));
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get("Subject"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Subject).Should().Be("x", "the removed entry carried nothing");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public void Both_forms_edited_lead_entry_by_entry(PdfOutputVersion? version)
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Old</rdf:li></rdf:Alt></dc:title><pdf:Producer>P</pdf:Producer></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Title (Old) /Producer (P)", original));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Title"), PdfString.FromText("New"));
        document.SetInfo(info);
        var edited = Packet($"""<rdf:Description rdf:about="" {Namespaces} xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" pdfuaid:part="1"><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Old</rdf:li></rdf:Alt></dc:title><pdf:Producer>Q</pdf:Producer></rdf:Description>""");
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(edited))));
        var output = new MemoryStream();

        var result = document.Save(output, new PdfSaveOptions { Version = version });

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("each entry was changed in one form only");
        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.ValueOf(XmpProperty.Title).Should().Be("New", "the caller changed /Title in /Info");
        read.ValueOf(XmpProperty.Producer).Should().Be("Q", "the caller changed pdf:Producer in the packet");

        if (version is null)
        {
            rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("Q");
        }
    }

    [Fact]
    public void An_entry_both_forms_changed_differently_leaves_xmp_the_winner_and_says_so()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P)", original));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Producer"), PdfString.FromText("Mine"));
        document.SetInfo(info);
        var edited = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Theirs"/>""");
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(edited))));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict)
            .Which.Message.Should().StartWith("/Producer differs from pdf:Producer, both changed");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("Theirs");
    }

    [Fact]
    public void A_date_the_caller_rewrote_as_the_same_moment_does_not_lead_the_packet()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><xmp:CreateDate>2021-01-01T00:00:00Z</xmp:CreateDate></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/CreationDate (D:20200101000000Z) /Author (A)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("CreationDate"), PdfString.FromText("D:20200101010000+01'00"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeTrue("the file's dates disagree, and the caller changed neither moment");
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.CreationDate).Should().Be("2021-01-01T00:00:00Z");
    }

    [Fact]
    public void Trapped_compares_without_the_white_space_around_the_packet_s_value()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><pdf:Trapped> True </pdf:Trapped></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Trapped /True", packet));

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse();
    }

    [Fact]
    public void A_guard_the_file_s_replaced_packet_reaches_under_throw_on_limit_does_not_fail_the_save()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>{new string(' ', 8192)}""");
        var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(Encoding.ASCII.GetBytes(original));
        }

        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Producer (P) >>")
            .Stream(5, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", compressed.ToArray()).BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 4096 } }).Open(bytes);
        var edited = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Q"/>""");
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(edited))));
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("Q", "the caller's packet leads, the file's old one being unread");
    }

    [Fact]
    public void An_info_the_file_named_as_its_catalog_holds_no_entry_whose_removal_clears_the_packet()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">T</rdf:li></rdf:Alt></dc:title></rdf:Description>""");
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R /Title (T)")
            .Stream(5, "/Type /Metadata /Subtype /XML", Encoding.ASCII.GetBytes(packet)).BuildClassic(1, trailerEntries: "/Info 1 0 R");
        using var document = new PdfReader().Open(bytes);
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Author"), PdfString.FromText("A"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("T", "the catalog's /Title was never an entry of /Info");
    }

    [Fact]
    public void A_property_the_caller_rewrote_into_a_form_not_read_is_said_to_disagree_with_info()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P)", original));
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces}><pdf:Producer rdf:parseType="Resource"><pdf:x>1</pdf:x></pdf:Producer></rdf:Description>"""));

        var result = document.Save(new MemoryStream());

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict)
            .Which.Message.Should().StartWith("/Producer differs from pdf:Producer, held in a form the library does not read");
    }

    [Fact]
    public void An_empty_info_entry_left_against_a_rewrite_into_a_form_not_read_is_no_disagreement()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer ()", original));
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces}><pdf:Producer rdf:parseType="Resource"><pdf:x>1</pdf:x></pdf:Producer></rdf:Description>"""));

        var result = document.Save(new MemoryStream());

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("an empty entry holds no value to disagree with");
    }

    [Fact]
    public void A_date_of_a_byte_order_mark_alone_the_caller_removed_takes_nothing_out_of_the_packet()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><xmp:ModifyDate>2021-01-01</xmp:ModifyDate></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/ModDate <FEFF> /Author (A)", packet));
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get("ModDate"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.ModDate).Should().Be("2021-01-01", "the removed date carried nothing");
    }

    [Fact]
    public void An_info_entry_the_caller_emptied_against_a_packet_value_they_changed_is_said_to_disagree()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P)", original));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Producer"), PdfString.FromText(string.Empty));
        document.SetInfo(info);
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Q"/>"""));

        var result = document.Save(new MemoryStream());

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict)
            .Which.Message.Should().StartWith("/Producer differs from pdf:Producer, both changed");
    }

    [Fact]
    public void A_value_the_packet_superseded_in_2_0_is_reported_superseded_not_carried()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P) /Keywords (K)", original));
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Q"/>"""));

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataMovedToXmp).Select(diagnostic => diagnostic.Message).Should().BeEquivalentTo(
            "PDF 2.0 deprecates /Producer in /Info: the packet's value superseded it, and it was removed from /Info.",
            "PDF 2.0 deprecates /Keywords in /Info: it was carried into the XMP metadata, and removed from /Info.");
    }

    [Fact]
    public void Values_the_packet_superseded_in_2_0_are_reported_together()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P" xmp:CreatorTool="C"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P) /Creator (C)", original));
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Q" xmp:CreatorTool="D"/>"""));

        var result = document.Save(new MemoryStream(), Pdf20);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataMovedToXmp)
            .Which.Message.Should().Contain("the packet's values superseded them, and they were removed from /Info.");
    }

    [Fact]
    public void A_file_metadata_entry_that_is_no_stream_tells_no_property_apart()
    {
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Producer (P) >>").WithObject(5, "<< /Type /Metadata >>")
            .BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Q"/>"""));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("only the packet changed");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("Q", "the caller's packet leads an /Info they left alone");
    }

    [Fact]
    public void A_null_info_entry_the_caller_removed_takes_nothing_out_of_the_packet()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""");
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Producer 9 0 R /Author (A) >>").WithObject(9, "null")
            .Stream(5, "/Type /Metadata /Subtype /XML", Encoding.ASCII.GetBytes(packet)).BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get("Producer"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Producer).Should().Be("P", "the removed null carried nothing");
    }

    [Fact]
    public void An_entry_removed_from_info_while_its_packet_value_changed_is_said_to_disagree()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P) /Author (A)", original));
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get("Producer"));
        document.SetInfo(info);
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Q"/>"""));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict)
            .Which.Message.Should().StartWith("/Producer removed, pdf:Producer changed");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("Q", "the packet's value is kept");
    }

    [Fact]
    public void A_date_removed_in_2_0_against_a_changed_packet_value_is_said_to_disagree()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces}><xmp:ModifyDate>2021-01-01</xmp:ModifyDate></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/ModDate (D:20210101) /Author (A)", original));
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get("ModDate"));
        document.SetInfo(info);
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces}><xmp:ModifyDate>2022-02-02</xmp:ModifyDate></rdf:Description>"""));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict)
            .Which.Message.Should().StartWith("/ModDate removed, xmp:ModifyDate changed", "2.0 keeps the dates in /Info");
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.ModDate).Should().Be("2022-02-02", "the caller's packet value is kept");
    }

    [Fact]
    public void A_guard_the_file_s_info_reaches_under_throw_on_limit_does_not_fail_the_save()
    {
        var bytes = OutputVersionTests.Minimal().WithObject(4, "<< /Title 6 0 R >>").WithObject(6, $"{new string(' ', 4096)}(T)")
            .BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 2048 } }).Open(bytes);
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText("New"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Title).Should().Be("New");
    }

    [Fact]
    public void A_guard_the_file_s_info_dictionary_reaches_under_throw_on_limit_does_not_fail_the_save_that_removes_it()
    {
        var bytes = OutputVersionTests.Minimal().WithObject(4, $"{new string(' ', 4096)}<< /Title (T) >>")
            .BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 2048 } }).Open(bytes);
        document.SetInfo(null);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.Should().BeNull("the dictionary the caller removed is not written");
    }

    [Fact]
    public void An_empty_date_the_caller_removed_takes_nothing_out_of_the_packet()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><xmp:ModifyDate>2021-01-01</xmp:ModifyDate></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/ModDate () /Author (A)", packet));
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get("ModDate"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.ModDate).Should().Be("2021-01-01", "the removed date carried nothing");
    }

    [Theory]
    [InlineData("unknown filter")]
    [InlineData("filter a guard cut")]
    [InlineData("checksum mismatch")]
    [InlineData("guard cut")]
    public void A_file_packet_that_does_not_decode_whole_tells_no_property_apart(string shape)
    {
        // The file's packet decodes to XML that parses, but not whole — left encoded, faulted, or cut by a guard —: refused.
        // Read, it would hold the caller's pdf:Producer unchanged, an untouched disagreement with /Info; refused, the
        // caller's packet leads /Info, with no conflict.
        var original = Encoding.ASCII.GetBytes(Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="X"/>"""));
        var builder = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Producer (P) >>");
        var limits = PdfReaderLimits.Default;

        switch (shape)
        {
            case "unknown filter":
                builder = builder.Stream(5, "/Type /Metadata /Subtype /XML /Filter /UnknownDecode", original);
                break;
            case "filter a guard cut":
                // The filter's name is an object a lowered limit cuts: decoding ends before it, the data left encoded, and
                // nothing more is said of it in the decoding's record.
                builder = builder.Stream(5, "/Type /Metadata /Subtype /XML /Filter 8 0 R", original).WithObject(8, $"{new string(' ', 4096)}/FlateDecode");
                limits = limits with { MaxObjectLength = 2048 };
                break;
            case "checksum mismatch":
                var compressed = new MemoryStream();
                using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                {
                    zlib.Write(original);
                }

                var data = compressed.ToArray();
                data[^1] ^= 0xFF;
                builder = builder.Stream(5, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", data);
                break;
            default:
                var text = Encoding.ASCII.GetString(original);
                builder = builder.WithObject(5, $"<< /Type /Metadata /Subtype /XML /Length 9 0 R >>\nstream\n{text}\nendstream\nendobj\n(not an object)")
                    .WithObject(9, $"{new string(' ', 4096)}{original.Length}");
                limits = limits with { MaxObjectLength = 2048 };
                break;
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(builder.BuildClassic(1, trailerEntries: "/Info 4 0 R"));
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="X"/>"""));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("the file's packet tells nothing apart");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info.GetText(PdfName.Get("Producer")).Should().Be("X");
    }

    [Fact]
    public void A_deprecated_entry_removed_in_2_0_against_a_changed_packet_value_is_no_disagreement()
    {
        var original = Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""");
        using var document = new PdfReader().Open(WithInfo("/Producer (P) /Author (A)", original));
        var info = document.Info!.Clone();
        _ = info.Remove(PdfName.Get("Producer"));
        document.SetInfo(info);
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Q"/>"""));

        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("2.0 removes /Producer from /Info anyway");
        using var rewritten = new PdfReader().Open(output.ToArray());
        PacketOf(rewritten).ValueOf(XmpProperty.Producer).Should().Be("Q", "the caller's packet value is kept");
        (rewritten.Info?.ContainsKey(PdfName.Get("Producer")) ?? false).Should().BeFalse("2.0 removes the deprecated entry");
    }

    public static TheoryData<string, string, string, string> GuardsUnderThePacket
    {
        get
        {
            var hex = Convert.ToHexString(Encoding.ASCII.GetBytes(Packet(string.Empty)));
            return new()
            {
                { "/Filter /ASCIIHexDecode", hex, PdfDiagnosticCodes.LimitDecodedStream, "PdfReaderLimits.MaxDecodedStreamLength" },
                { "/Filter [/ASCIIHexDecode /ASCIIHexDecode]", Convert.ToHexString(Encoding.ASCII.GetBytes(hex)), PdfDiagnosticCodes.LimitFilterChain, "PdfReaderLimits.MaxFilterChainLength" },
            };
        }
    }

    [Theory]
    [MemberData(nameof(GuardsUnderThePacket))]
    public void A_guard_the_packet_s_decoding_reaches_is_reported_with_the_property_that_lifts_it(string filter, string data, string code, string property)
    {
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Title (T) >>")
            .Stream(5, $"/Type /Metadata /Subtype /XML {filter}", data).BuildClassic(1, trailerEntries: "/Info 4 0 R");
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100, MaxFilterChainLength = code == PdfDiagnosticCodes.LimitFilterChain ? 1 : 8 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(bytes);

        var result = document.Save(new MemoryStream(), Pdf20);

        var reached = result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code.Value == code).Subject;
        reached.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        reached.Message.Should().Contain(property);
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataNotMoved).Should().BeTrue("the packet is not edited");
    }

    [Fact]
    public void A_guard_the_file_s_replaced_packet_reaches_is_reported_with_the_property_that_lifts_it()
    {
        var hex = Convert.ToHexString(Encoding.ASCII.GetBytes(Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="P"/>""")));
        var bytes = OutputVersionTests.Minimal("/Metadata 5 0 R").WithObject(4, "<< /Producer (P) >>")
            .Stream(5, "/Type /Metadata /Subtype /XML /Filter /ASCIIHexDecode", hex).BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } }).Open(bytes);
        SetPacket(document, Packet($"""<rdf:Description rdf:about="" {Namespaces} pdf:Producer="Q"/>"""));

        var result = document.Save(new MemoryStream());

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitDecodedStream)
            .Which.Message.Should().Contain("PdfReaderLimits.MaxDecodedStreamLength");
    }

    public static TheoryData<string, string, int, string> EmptyXmpValues => new()
    {
        { "/Title (T)", """<dc:title><rdf:Alt><rdf:li xml:lang="x-default"/></rdf:Alt></dc:title>""", (int)XmpProperty.Title, "T" },
        { "/Title (T)", """<dc:title><rdf:Alt><rdf:li xml:lang="x-default"></rdf:li></rdf:Alt></dc:title>""", (int)XmpProperty.Title, "T" },
        { "/Author (A)", "<dc:creator><rdf:Seq/></dc:creator>", (int)XmpProperty.Author, "A" },
        { "/Producer (P)", "<pdf:Producer></pdf:Producer>", (int)XmpProperty.Producer, "P" },
        { "/Keywords (K)", "<pdf:Keywords/>", (int)XmpProperty.Keywords, "K" },
        { "/ModDate (D:20210101)", "<xmp:ModifyDate></xmp:ModifyDate>", (int)XmpProperty.ModDate, "2021-01-01" },
    };

    [Theory]
    [MemberData(nameof(EmptyXmpValues))]
    public void An_empty_xmp_value_never_displaces_a_real_info_value_in_2_0(string infoEntry, string property, int index, string expected)
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}>{property}</rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo(infoEntry, packet));
        var output = new MemoryStream();

        var result = document.Save(output, Pdf20);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("an empty value carries nothing");
        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.ValueOf((XmpProperty)index).Should().Be(expected, "/Info's value takes the empty one's place");
        read.SpansOf((XmpProperty)index).Should().ContainSingle("the empty value is taken out");
    }

    [Theory]
    [MemberData(nameof(EmptyXmpValues))]
    public void An_empty_xmp_value_never_displaces_a_real_info_value_in_1_7(string infoEntry, string property, int index, string expected)
    {
        // An edit of another entry makes the save bring the two forms in step.
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}>{property}</rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo($"{infoEntry} /Custom (1)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Custom"), PdfString.FromText("2"));
        document.SetInfo(info);
        var key = XmpPropertyInfo.All[index].Key;
        var before = document.Info!.Get(key)!.ToString();
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict).Should().BeFalse("an empty value carries nothing");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info!.Get(key)!.ToString().Should().Be(before, "/Info keeps its value");
        PacketOf(rewritten).ValueOf((XmpProperty)index).Should().Be(expected);
    }

    [Fact]
    public void An_empty_xmp_value_is_never_given_to_info_in_1_7()
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default"/></rdf:Alt></dc:title></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Custom (1)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Custom"), PdfString.FromText("2"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Should().BeEmpty();
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Info!.ContainsKey(PdfName.Get("Title")).Should().BeFalse("an empty value carries nothing to give");
    }

    [Fact]
    public void An_info_edit_replaces_only_the_x_default_item_of_a_multilingual_title()
    {
        var packet = Packet($"""
            <rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="x-default">Old</rdf:li><rdf:li xml:lang="fr-FR">Rapport &amp; annexes</rdf:li><rdf:li xml:lang="de">Bericht</rdf:li></rdf:Alt></dc:title></rdf:Description>
            """);
        using var document = new PdfReader().Open(WithInfo("/Title (Old)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Title"), PdfString.FromText("New"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.WriteMetadataSynchronized);
        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.ValueOf(XmpProperty.Title).Should().Be("New");
        read.OtherLanguagesOf(XmpProperty.Title).Should().Equal(new XmpLanguageItem("fr-FR", "Rapport & annexes"), new XmpLanguageItem("de", "Bericht"));
    }

    [Fact]
    public void An_info_value_filling_an_alternative_without_an_x_default_item_replaces_the_item_read_as_its_value()
    {
        var packet = Packet($"""
            <rdf:Description rdf:about="" {Namespaces}><dc:description xml:lang="en"><rdf:Alt><rdf:li>Old</rdf:li><rdf:li xml:lang="fr">Ancien</rdf:li></rdf:Alt></dc:description></rdf:Description>
            """);
        using var document = new PdfReader().Open(WithInfo("/Subject (Old)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Subject"), PdfString.FromText("New"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.ValueOf(XmpProperty.Subject).Should().Be("New");
        read.OtherLanguagesOf(XmpProperty.Subject).Should().Equal(new XmpLanguageItem("en", "New"), new XmpLanguageItem("fr", "Ancien"));
    }

    [Theory]
    [InlineData("x-default")]
    [InlineData("X-Default")]
    public void An_info_edit_replaces_a_language_s_copy_of_the_default_value(string defaultTag)
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:title><rdf:Alt><rdf:li xml:lang="{defaultTag}">Old</rdf:li><rdf:li xml:lang="en-US">Old</rdf:li><rdf:li xml:lang="fr">Ancien</rdf:li></rdf:Alt></dc:title></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Title (Old)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Title"), PdfString.FromText("New"));
        document.SetInfo(info);
        var output = new MemoryStream();

        _ = document.Save(output, Pdf20);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.ValueOf(XmpProperty.Title).Should().Be("New");
        read.OtherLanguagesOf(XmpProperty.Title).Should().Equal(new XmpLanguageItem("en-US", "New"), new XmpLanguageItem("fr", "Ancien"));
    }

    [Theory]
    [InlineData("<rdf:li>A</rdf:li><rdf:li>B</rdf:li>", "C; D", 2)]
    [InlineData("<rdf:li>A</rdf:li><rdf:li>B</rdf:li>", "C", 1)]
    [InlineData("<rdf:li>A; B</rdf:li>", "C; D", 1)]
    public void An_author_edit_keeps_the_creator_s_items_as_the_packet_held_them(string items, string author, int count)
    {
        var packet = Packet($"""<rdf:Description rdf:about="" {Namespaces}><dc:creator><rdf:Seq>{items}</rdf:Seq></dc:creator></rdf:Description>""");
        using var document = new PdfReader().Open(WithInfo("/Author (A; B)", packet));
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Author"), PdfString.FromText(author));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.WriteMetadataSynchronized);
        using var rewritten = new PdfReader().Open(output.ToArray());
        var read = PacketOf(rewritten);
        read.ValueOf(XmpProperty.Author).Should().Be(author, "the items read back joined as /Author holds them");
        read.ItemCountOf(XmpProperty.Author).Should().Be(count);
    }

    internal static void SetPacket(PdfDocument document, string packet)
    {
        var reference = (PdfReference)document.Catalog!.GetRaw(PdfName.Metadata)!;
        document.SetObject(reference.Id, new PdfStream(Dictionary("/Type /Metadata /Subtype /XML"), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(packet))));
    }

    /// <summary>Reads the packet of <paramref name="document"/>'s catalog.</summary>
    internal static XmpPacket PacketOf(PdfDocument document)
    {
        var metadata = document.Catalog.GetStream(PdfName.Metadata);
        metadata.Should().NotBeNull("the document has a packet");
        var packet = XmpPacketReader.Read(metadata!.Decode().Span, out var reason);
        packet.Should().NotBeNull(reason);
        return packet!;
    }

    internal const string Namespaces =
        """xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" xmlns:xmp="http://ns.adobe.com/xap/1.0/" """;

    /// <summary>A packet in its wrapper, holding <paramref name="descriptions"/>.</summary>
    internal static string Packet(string descriptions) => $"""
        <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/">
          <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            {descriptions}
          </rdf:RDF>
        </x:xmpmeta>
        <?xpacket end="w"?>
        """;

    internal static byte[] WithInfo(string infoEntries, string packet) => WithInfo(infoEntries, Encoding.ASCII.GetBytes(packet));

    /// <summary>A 1.7 document whose <c>/Info</c> holds <paramref name="infoEntries"/>, with the packet given, if any.</summary>
    internal static byte[] WithInfo(string infoEntries, byte[]? packet = null)
    {
        var builder = OutputVersionTests.Minimal(packet is null ? string.Empty : "/Metadata 5 0 R").WithObject(4, $"<< {infoEntries} >>");

        if (packet is not null)
        {
            builder = builder.Stream(5, "/Type /Metadata /Subtype /XML", packet);
        }

        return builder.BuildClassic(1, trailerEntries: "/Info 4 0 R");
    }

    private static PdfDictionary Dictionary(string entries)
    {
        using var document = new PdfReader().Open(OutputVersionTests.Minimal().WithObject(4, $"<< {entries} >>").BuildClassic(1));
        return ((PdfDictionary)document.GetObject(new PdfObjectId(4, 0))).Clone();
    }
}
