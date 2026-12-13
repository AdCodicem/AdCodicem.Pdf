using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The version a save writes (M03, slice 7; ADR 40): the caller's choice or the version the document declares, raised to the
/// minimum the document needs — a row of <see cref="PdfVersionRequirements"/> each —, the raise and the versions ISO 32000
/// does not define reported.
/// </summary>
public sealed class OutputVersionTests
{
    private static readonly PdfName Title = PdfName.Get("Title");

    [Theory]
    [InlineData("1.4", null, "1.4")]
    [InlineData("1.0", null, "1.0")]
    [InlineData("1.7", null, "1.7")]
    [InlineData("2.0", null, "2.0")]
    [InlineData("1.4", PdfOutputVersion.Pdf17, "1.7")]
    [InlineData("1.4", PdfOutputVersion.Pdf20, "2.0")]
    [InlineData("1.7", PdfOutputVersion.Pdf20, "2.0")]
    [InlineData("2.0", PdfOutputVersion.Pdf20, "2.0")]
    public void The_version_written_is_the_one_chosen_or_the_one_the_document_declares(string header, PdfOutputVersion? choice, string written)
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: header));
        var output = new MemoryStream();

        var result = document.Save(output, new PdfSaveOptions { Version = choice });

        result.Version.Should().Be(PdfVersion.Create(written));
        Text(output).Should().StartWith($"%PDF-{written}\n");
        result.Diagnostics.Should().BeEmpty("neither a raise nor an unknown version was met");
        using var rewritten = new PdfReader().Open(output.ToArray());
        (rewritten.Version?.Value).Should().Be(written);
    }

    [Fact]
    public void A_document_is_never_written_below_the_version_it_declares()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "2.0"));

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Version = PdfOutputVersion.Pdf17 });

        result.Version.Should().Be(PdfVersion.Pdf20);
        var raise = result.Diagnostics.Should().ContainSingle().Subject;
        raise.Code.Should().Be(PdfDiagnosticCodes.WriteVersionRaised);
        raise.Severity.Should().Be(PdfDiagnosticSeverity.Information);
        raise.Message.Should().Be("The version written was raised from 1.7 to 2.0: the version the document declares, 2.0, needs it.");
    }

    [Fact]
    public void A_catalog_version_later_than_the_header_is_the_version_declared_and_stays()
    {
        using var document = new PdfReader().Open(Minimal("/Version /1.6").BuildClassic(1, version: "1.4"));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Pdf16);
        result.Diagnostics.Should().BeEmpty("a catalog /Version equal to the header written stays");
        Text(output).Should().Contain("/Version /1.6");
    }

    [Theory]
    [InlineData("1.8", "1.7", "The document declares the version 1.8, which ISO 32000 does not define: it was read as 1.7.")]
    [InlineData("1.9", "1.7", "The document declares the version 1.9, which ISO 32000 does not define: it was read as 1.7.")]
    [InlineData("2.1", "2.0", "The document declares the version 2.1, which ISO 32000 does not define: it was read as 2.0.")]
    [InlineData("3.0", "2.0", "The document declares the version 3.0, which ISO 32000 does not define: it was read as 2.0.")]
    [InlineData("0.9", "1.7", "The document declares the version 0.9, which ISO 32000 does not define: it was read as 1.7.")]
    [InlineData("x", "1.7", "The document declares no version — its header names none, nor its catalog —: it was written as a new document is, in 1.7.")]
    public void A_version_iso_32000_does_not_define_is_read_as_the_nearest_one_and_reported(string header, string written, string message)
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: header));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Create(written));
        Text(output).Should().StartWith($"%PDF-{written}\n");
        var unknown = result.Diagnostics.Should().ContainSingle().Subject;
        unknown.Code.Should().Be(PdfDiagnosticCodes.WriteVersionUnknown);
        unknown.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        unknown.Message.Should().Be(message);
    }

    [Fact]
    public void A_version_iso_32000_does_not_define_is_no_floor_above_the_one_chosen()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "1.8"));

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 });

        result.Version.Should().Be(PdfVersion.Pdf20);
        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCodes.WriteVersionUnknown);
    }

    [Theory]
    [InlineData("1.8", "1.4", "1.7")]
    [InlineData("3.0", "2.0", "2.0")]
    public void A_catalog_version_iso_32000_does_not_define_is_removed_once_read_as_the_version_written(string catalogVersion, string header, string written)
    {
        using var document = new PdfReader().Open(Minimal($"/Version /{catalogVersion}").BuildClassic(1, version: header));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Create(written));
        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCodes.WriteVersionUnknown, PdfDiagnosticCodes.WriteCatalogVersionDropped);
        result.Diagnostics[1].Message.Should().Be($"The catalog's /Version {catalogVersion} names a version ISO 32000 does not define, which the save read as the {written} the header names: it was removed.");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Catalog!.ContainsKey(PdfName.Version).Should().BeFalse();
        (rewritten.Version?.Value).Should().Be(written);
    }

    [Theory]
    [InlineData("2.0", "2.0", 1)]
    [InlineData("1.4", "1.4", 1)]
    [InlineData("1.8", "1.7", 2)]
    public void A_catalog_version_is_the_version_declared_when_the_header_names_none(string catalogVersion, string written, int unknown)
    {
        using var document = new PdfReader().Open(Minimal($"/Version /{catalogVersion}").BuildClassic(1, version: "x"));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Create(written));
        result.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionUnknown).Should().Be(unknown);
        result.Diagnostics[0].Message.Should().Be($"The document's header names no version: the {catalogVersion} its catalog's /Version names was taken.");
        using var rewritten = new PdfReader().Open(output.ToArray());
        (rewritten.Version?.Value).Should().Be(written, "a document is never written below the version its catalog declares");
    }

    [Theory]
    [InlineData("x.7", "1.4", "1.4", new string[0])]
    [InlineData("1x7", "1.4", "1.4", new string[0])]
    [InlineData("1.x", "1.4", "1.4", new string[0])]
    [InlineData("9.9", "1.4", "2.0", new[] { PdfDiagnosticCodes.WriteVersionUnknown, PdfDiagnosticCodes.WriteCatalogVersionDropped })]
    [InlineData("1.9", "1.4", "1.7", new[] { PdfDiagnosticCodes.WriteVersionUnknown, PdfDiagnosticCodes.WriteCatalogVersionDropped })]
    [InlineData("0.9", "x", "1.7", new[] { PdfDiagnosticCodes.WriteVersionUnknown, PdfDiagnosticCodes.WriteVersionUnknown, PdfDiagnosticCodes.WriteCatalogVersionDropped })]
    [InlineData("9.9", "x", "2.0", new[] { PdfDiagnosticCodes.WriteVersionUnknown, PdfDiagnosticCodes.WriteVersionUnknown, PdfDiagnosticCodes.WriteCatalogVersionDropped })]
    public void Only_a_catalog_version_written_as_one_digit_a_period_and_one_digit_is_a_declared_version(string catalogVersion, string header, string written, string[] codes)
    {
        using var document = new PdfReader().Open(Minimal($"/Version /{catalogVersion}").BuildClassic(1, version: header));

        var result = document.Save(new MemoryStream());

        result.Version.Should().Be(PdfVersion.Create(written));
        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(codes);
    }

    [Fact]
    public void A_catalog_version_lower_than_the_header_is_removed_as_a_lower_one()
    {
        using var document = new PdfReader().Open(Minimal("/Version /1.4").BuildClassic(1, version: "1.7"));

        var result = document.Save(new MemoryStream());

        result.Version.Should().Be(PdfVersion.Pdf17);
        result.Diagnostics.Should().ContainSingle().Which.Message.Should()
            .Be("The catalog's /Version 1.4 is lower than the 1.7 the header names, which a reader takes: it was removed.");
    }

    [Fact]
    public void A_catalog_version_the_caller_raised_is_the_version_declared()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "1.4"));
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Version, PdfName.Get("2.0"));
        document.SetObject(new PdfObjectId(1, 0), catalog);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Pdf20);
        result.Diagnostics.Should().BeEmpty();
        Text(output).Should().Contain("/Version /2.0");
    }

    [Fact]
    public void A_developer_extension_raises_the_version_to_its_base_version_and_is_written_as_read()
    {
        const string Extensions = "/Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 3 >> >>";
        using var document = new PdfReader().Open(Minimal(Extensions).BuildClassic(1, version: "1.4"));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Pdf17);
        var raise = result.Diagnostics.Should().ContainSingle().Subject;
        raise.Code.Should().Be(PdfDiagnosticCodes.WriteVersionRaised);
        raise.Message.Should().Be("The version written was raised from 1.4 to 1.7: the developer extension ADBE of level 3 the catalog's /Extensions names, on base version 1.7, needs it.");
        Text(output).Should().Contain("/Extensions <</ADBE <</BaseVersion /1.7 /ExtensionLevel 3>>>>");
    }

    [Fact]
    public void A_developer_extension_on_a_version_below_the_one_chosen_raises_nothing()
    {
        using var document = new PdfReader().Open(Minimal("/Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 8 >> >>").BuildClassic(1, version: "1.4"));

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 });

        result.Version.Should().Be(PdfVersion.Pdf20);
        result.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/ISO_ << /BaseVersion /2.0 /ExtensionLevel 32001 >>", "32001")]
    [InlineData("/ISO_ [<< /BaseVersion /2.0 /ExtensionLevel 32001 >> << /BaseVersion /2.0 /ExtensionLevel 32002 >>]", "32001")]
    [InlineData("/ISO_ [<< /BaseVersion /1.7 /ExtensionLevel 32003 >>]", "32003")]
    public void An_iso_developer_extension_raises_the_version_to_2_0(string entry, string level)
    {
        using var document = new PdfReader().Open(Minimal($"/Extensions << {entry} >>").BuildClassic(1, version: "1.7"));

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Version = PdfOutputVersion.Pdf17 });

        result.Version.Should().Be(PdfVersion.Pdf20);
        result.Diagnostics.Should().ContainSingle().Which.Message.Should()
            .Be($"The version written was raised from 1.7 to 2.0: the developer extension ISO_ of level {level} the catalog's /Extensions names, which PDF 2.0 alone defines, needs it.");
    }

    [Theory]
    [InlineData("/ADBE << /BaseVersion /1.8 /ExtensionLevel 3 >>", "1.7")]
    [InlineData("/ADBE << /BaseVersion /3.0 /ExtensionLevel 3 >>", "2.0")]
    [InlineData("/ADBE << /BaseVersion /0.5 /ExtensionLevel 3 >>", "1.4")]
    [InlineData("/ADBE << /BaseVersion /0.9 /ExtensionLevel 3 >>", "1.4")]
    [InlineData("/ADBE << /BaseVersion /1.7 >>", "1.4")]
    [InlineData("/ADBE << /BaseVersion (1.7) /ExtensionLevel 3 >>", "1.4")]
    [InlineData("/ADBE << /BaseVersion /17 /ExtensionLevel 3 >>", "1.4")]
    [InlineData("/ADBE 7", "1.4")]
    [InlineData("/Type /Extensions", "1.4")]
    [InlineData("/ADBE 4 0 R", "1.7")]
    [InlineData("/ADBE [4 0 R 5]", "1.7")]
    public void Only_a_well_formed_developer_extension_sets_a_minimum_and_a_base_version_is_read_as_a_declared_one(string entry, string written)
    {
        var bytes = Minimal($"/Extensions << {entry} >>").WithObject(4, "<< /BaseVersion /1.7 /ExtensionLevel 5 >>").BuildClassic(1, version: "1.4");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Create(written));
        result.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised).Should().Be(written == "1.4" ? 0 : 1);
        result.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionUnknown, "a base version is not the version the document declares");
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Catalog.GetDictionary(PdfName.Get("Extensions")).Should().NotBeNull("the entry is written as read, whatever it holds");
    }

    [Fact]
    public void The_cause_of_the_raise_is_the_first_row_that_needs_the_version_written()
    {
        using var document = new PdfReader().Open(Minimal("/Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 3 >> /XYZ_ << /BaseVersion /1.7 /ExtensionLevel 1 >> >>").BuildClassic(1, version: "1.4"));
        var diagnostics = new PdfDiagnostics();

        PdfVersionRequirements.Resolve(document, null, crossReferenceStreams: true, diagnostics).Should().Be(17);

        diagnostics.Should().ContainSingle().Which.Message.Should().Contain("the developer extension ADBE of level 3");
    }

    [Fact]
    public void A_cross_reference_stream_the_save_writes_needs_1_5()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "1.4"));
        var diagnostics = new PdfDiagnostics();

        PdfVersionRequirements.Resolve(document, null, crossReferenceStreams: true, diagnostics).Should().Be(PdfVersionRequirements.CrossReferenceStream);

        diagnostics.Should().ContainSingle().Which.Message.Should().Be("The version written was raised from 1.4 to 1.5: the cross-reference stream the save writes needs it.");
        PdfVersionRequirements.Resolve(document, PdfOutputVersion.Pdf17, crossReferenceStreams: true, new PdfDiagnostics()).Should().Be(17);
    }

    [Fact]
    public void A_utf8_text_string_the_caller_set_raises_the_version_to_2_0()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "1.7"));
        var info = new PdfDictionary();
        var nested = new PdfDictionary();
        nested.Set(Title, new PdfString(Utf8("Événement")));
        var items = new PdfArray();
        items.Add(PdfInteger.Create(1));
        items.Add(nested);
        info.Set(PdfName.Get("Items"), items);
        info.Set(PdfName.Get("Self"), info.Clone());
        var reference = document.AddObject(info);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Pdf20);
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised).Which.Message.Should()
            .Be($"The version written was raised from 1.7 to 2.0: the UTF-8 text string in object {reference.Id.Number} 0, which the caller set, needs it.");
    }

    [Fact]
    public void A_utf8_text_string_in_a_stream_dictionary_the_caller_set_raises_the_version_to_2_0()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "1.7"));
        var dictionary = new PdfDictionary();
        dictionary.Set(Title, new PdfString(Utf8("é")));
        _ = document.AddObject(new PdfStream(dictionary, PdfStreamData.FromMemory("abc"u8.ToArray())));

        PdfVersionRequirements.Resolve(document, null, crossReferenceStreams: false, new PdfDiagnostics()).Should().Be(20);
    }

    [Fact]
    public void A_text_string_the_caller_set_in_another_encoding_or_a_reference_raises_nothing()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "1.7"));
        var info = new PdfDictionary();
        info.Set(Title, PdfString.FromText("Événement ☃"));
        info.Set(PdfName.Get("Short"), new PdfString(new byte[] { 0xEF, 0xBB }));
        info.Set(PdfName.Get("Other"), new PdfReference(new PdfObjectId(1, 0)));
        var self = new PdfArray();
        info.Set(PdfName.Get("Array"), self);
        self.Add(info);
        _ = document.AddObject(info);
        document.RemoveObject(new PdfObjectId(3, 0));

        PdfVersionRequirements.Resolve(document, null, crossReferenceStreams: false, new PdfDiagnostics()).Should().Be(17);
    }

    [Fact(Timeout = 60_000)]
    public async Task An_array_the_caller_set_that_holds_itself_is_walked_once()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "1.7"));
        var array = new PdfArray();
        array.Add(PdfString.FromText("plain"));
        array.Add(array);
        _ = document.AddObject(array);

        var version = await Task.Run(() => PdfVersionRequirements.Resolve(document, null, crossReferenceStreams: false, new PdfDiagnostics()), TestContext.Current.CancellationToken);

        version.Should().Be(17);
    }

    [Fact]
    public void A_utf8_text_string_the_file_holds_is_written_as_read_and_raises_nothing()
    {
        var bytes = Minimal().WithObject(4, "<< /Title <EFBBBFC3A9> >>").BuildClassic(1, version: "1.7", trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Pdf17);
        result.Diagnostics.Should().BeEmpty();
        Text(output).Should().Contain("<EFBBBFC3A9>");
    }

    [Fact]
    public void An_output_version_the_enumeration_does_not_define_is_refused()
    {
        FluentActions.Invoking(() => new PdfSaveOptions { Version = (PdfOutputVersion)7 }).Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("Version");
        new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 }.Version.Should().Be(PdfOutputVersion.Pdf20);
        PdfSaveOptions.Default.Version.Should().BeNull();
    }

    [Theory]
    [InlineData(0, 17)]
    [InlineData(9, 17)]
    [InlineData(10, 10)]
    [InlineData(14, 14)]
    [InlineData(17, 17)]
    [InlineData(18, 17)]
    [InlineData(19, 17)]
    [InlineData(20, 20)]
    [InlineData(21, 20)]
    [InlineData(99, 20)]
    public void A_version_is_read_as_the_one_iso_32000_defines_nearest(int version, int normalized) =>
        PdfVersionRequirements.Normalize(version).Should().Be(normalized);

    [Theory]
    [InlineData("1.7", true, 17)]
    [InlineData("2.0", true, 20)]
    [InlineData("0.0", true, 0)]
    [InlineData("9.9", true, 99)]
    [InlineData("17", false, 0)]
    [InlineData("1.75", false, 0)]
    [InlineData("a.7", false, 0)]
    [InlineData("1,7", false, 0)]
    [InlineData("1.a", false, 0)]
    [InlineData(null, false, 0)]
    public void A_version_is_one_digit_a_period_and_one_digit(string? text, bool parsed, int version)
    {
        PdfVersionRequirements.TryParse(text, out var read).Should().Be(parsed);
        read.Should().Be(version);
    }

    [Fact]
    public void The_minimum_versions_are_the_ones_iso_32000_2_gives()
    {
        PdfVersionRequirements.CrossReferenceStream.Should().Be(15);
        PdfVersionRequirements.IsoExtension.Should().Be(20);
        PdfVersionRequirements.Utf8TextString.Should().Be(20);
        PdfVersionRequirements.NewDocument.Should().Be(17);
        PdfVersionRequirements.Format(15).Should().Be("1.5");
        PdfVersionRequirements.Format(20).Should().Be("2.0");
    }

    internal static TestPdfBuilder Minimal(string catalogEntries = "") => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalogEntries} >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");

    private static byte[] Utf8(string text) => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)];

    private static string Text(MemoryStream output) => Encoding.Latin1.GetString(output.ToArray());
}
