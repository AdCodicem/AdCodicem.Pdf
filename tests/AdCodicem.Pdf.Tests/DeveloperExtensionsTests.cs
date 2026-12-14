using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The developer extensions model (M03, slice 7; ISO 32000-2, 7.12): what it reads from a catalog's <c>/Extensions</c>, the
/// union a merge writes, and the dictionary that names it.
/// </summary>
public sealed class DeveloperExtensionsTests
{
    [Fact]
    public void Each_well_formed_developer_extensions_dictionary_is_an_extension()
    {
        var model = Read("<< /Type /Extensions /ADBE << /Type /DeveloperExtensions /BaseVersion /1.7 /ExtensionLevel 3 /URL (https://example.com) >> /ISO_ [<< /BaseVersion /2.0 /ExtensionLevel 32001 >> 7 << /BaseVersion /2.0 /ExtensionLevel 32002 /ExtensionRevision (:2020) >>] /BAD_ << /BaseVersion /1.7 >> /NUM_ 4 >>");

        Describe(model).Should().Equal("ADBE 1.7 3 dictionary", "ISO_ 2.0 32001 array", "ISO_ 2.0 32002 array");
        model.Extensions[0].IsIso.Should().BeFalse();
        model.Extensions[1].IsIso.Should().BeTrue();
        model.Extensions[0].Dictionary.GetText(PdfName.Get("URL")).Should().Be("https://example.com", "the dictionary read is kept, entries and all");
    }

    [Fact]
    public void No_extensions_dictionary_is_no_extension()
    {
        PdfDeveloperExtensions.Read(null).Should().BeSameAs(PdfDeveloperExtensions.Empty);
        PdfDeveloperExtensions.Read(new PdfDictionary()).Should().BeSameAs(PdfDeveloperExtensions.Empty);
        Read("<< /Type /Extensions /BAD_ 7 >>").Should().BeSameAs(PdfDeveloperExtensions.Empty);
        PdfDeveloperExtensions.Empty.ToCatalogEntry().Count.Should().Be(0);
    }

    [Fact]
    public void The_type_entry_of_the_extensions_dictionary_names_no_prefix() =>
        Read("<< /Type << /BaseVersion /1.7 /ExtensionLevel 3 >> >>").Should().BeSameAs(PdfDeveloperExtensions.Empty);

    [Theory]
    [InlineData("0.9", true)]
    [InlineData("9.9", true)]
    [InlineData("1.0", true)]
    [InlineData("x.7", false)]
    [InlineData("1x7", false)]
    [InlineData("1.x", false)]
    public void Only_a_base_version_written_as_one_digit_a_period_and_one_digit_makes_an_extension(string baseVersion, bool extension) =>
        Read($"<< /ADBE << /BaseVersion /{baseVersion} /ExtensionLevel 3 >> >>").Extensions.Count.Should().Be(extension ? 1 : 0);

    [Fact]
    public void The_union_of_two_prefixes_holds_both_ordered_by_prefix()
    {
        var union = PdfDeveloperExtensions.Combine(
            Read("<< /XYZ_ << /BaseVersion /1.7 /ExtensionLevel 1 >> >>"),
            Read("<< /ADBE << /BaseVersion /1.7 /ExtensionLevel 3 >> >>"));

        Describe(union).Should().Equal("ADBE 1.7 3 dictionary", "XYZ_ 1.7 1 dictionary");
        Serialize(union.ToCatalogEntry()).Should().Be("<</ADBE <</BaseVersion /1.7 /ExtensionLevel 3>> /XYZ_ <</BaseVersion /1.7 /ExtensionLevel 1>>>>");
    }

    [Theory]
    [InlineData(3, 8, 8)]
    [InlineData(8, 3, 8)]
    [InlineData(5, 5, 5)]
    public void The_union_of_one_prefix_at_two_levels_keeps_the_highest(int first, int second, int kept)
    {
        var union = PdfDeveloperExtensions.Combine(
            Read($"<< /ADBE << /BaseVersion /1.7 /ExtensionLevel {first} /Side (first) >> >>"),
            Read($"<< /ADBE << /BaseVersion /1.7 /ExtensionLevel {second} /Side (second) >> >>"));

        union.Extensions.Should().ContainSingle().Which.Level.Should().Be(kept);
        union.Extensions[0].Dictionary.GetText(PdfName.Get("Side")).Should().Be(first >= second ? "first" : "second", "at equal levels the first's is kept");
        union.ToCatalogEntry().Get(PdfName.Get("ADBE")).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void The_union_of_the_iso_array_form_keeps_each_level_once_in_order()
    {
        var union = PdfDeveloperExtensions.Combine(
            Read("<< /ISO_ [<< /BaseVersion /2.0 /ExtensionLevel 32002 /Side (first) >> << /BaseVersion /2.0 /ExtensionLevel 32001 >>] >>"),
            Read("<< /ISO_ [<< /BaseVersion /2.0 /ExtensionLevel 32002 /Side (second) >> << /BaseVersion /2.0 /ExtensionLevel 32003 >>] >>"));

        Describe(union).Should().Equal("ISO_ 2.0 32001 array", "ISO_ 2.0 32002 array", "ISO_ 2.0 32003 array");
        union.Extensions[1].Dictionary.GetText(PdfName.Get("Side")).Should().Be("first");
        var written = union.ToCatalogEntry().Get(PdfName.Get("ISO_")).Should().BeOfType<PdfArray>().Subject;
        written.Count.Should().Be(3);
    }

    [Fact]
    public void A_prefix_one_side_names_in_the_array_form_is_written_in_it()
    {
        var union = PdfDeveloperExtensions.Combine(
            Read("<< /ISO_ << /BaseVersion /2.0 /ExtensionLevel 32001 >> >>"),
            Read("<< /ISO_ [<< /BaseVersion /2.0 /ExtensionLevel 32002 >>] >>"));

        Describe(union).Should().Equal("ISO_ 2.0 32001 array", "ISO_ 2.0 32002 array");
        union.ToCatalogEntry().Get(PdfName.Get("ISO_")).Should().BeOfType<PdfArray>().Which.Count.Should().Be(2);
    }

    [Fact]
    public void A_single_extension_read_in_the_array_form_is_written_in_it()
    {
        var model = Read("<< /ISO_ [<< /BaseVersion /2.0 /ExtensionLevel 32001 >>] >>");

        Serialize(model.ToCatalogEntry()).Should().Be("<</ISO_ [<</BaseVersion /2.0 /ExtensionLevel 32001>>]>>");
        Serialize(PdfDeveloperExtensions.Combine(model, PdfDeveloperExtensions.Empty).ToCatalogEntry()).Should().Be("<</ISO_ [<</BaseVersion /2.0 /ExtensionLevel 32001>>]>>");
    }

    [Fact]
    public void The_union_with_nothing_is_the_extensions_themselves()
    {
        var model = Read("<< /ADBE << /BaseVersion /1.7 /ExtensionLevel 3 >> >>");

        Describe(PdfDeveloperExtensions.Combine(PdfDeveloperExtensions.Empty, model)).Should().Equal(Describe(model));
        Describe(PdfDeveloperExtensions.Combine(PdfDeveloperExtensions.Empty, PdfDeveloperExtensions.Empty)).Should().BeEmpty();
        PdfDeveloperExtensions.Of([]).Should().BeSameAs(PdfDeveloperExtensions.Empty);
        FluentActions.Invoking(() => PdfDeveloperExtensions.Combine(null!, model)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfDeveloperExtensions.Combine(model, null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void An_extension_held_through_a_reference_is_read()
    {
        var bytes = OutputVersionTests.Minimal("/Extensions 4 0 R")
            .WithObject(4, "<< /ADBE 5 0 R /ISO_ [6 0 R] >>")
            .WithObject(5, "<< /BaseVersion /1.7 /ExtensionLevel 5 >>")
            .WithObject(6, "<< /BaseVersion /2.0 /ExtensionLevel 32001 >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        Describe(PdfDeveloperExtensions.Read(document.Catalog.GetDictionary(PdfName.Get("Extensions")))).Should().Equal("ADBE 1.7 5 dictionary", "ISO_ 2.0 32001 array");
    }

    private static PdfDeveloperExtensions Read(string extensions)
    {
        using var document = new PdfReader().Open(OutputVersionTests.Minimal($"/Extensions {extensions}").WithObject(4, "<< /BaseVersion /1.7 >>").BuildClassic(1));
        return PdfDeveloperExtensions.Read(document.Catalog.GetDictionary(PdfName.Get("Extensions")));
    }

    private static List<string> Describe(PdfDeveloperExtensions model) =>
        [.. model.Extensions.Select(extension => $"{extension.Prefix.Value} {extension.BaseVersion} {extension.Level} {(extension.InArray ? "array" : "dictionary")}")];

    private static string Serialize(PdfObject value)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        new PdfObjectSerializer(PdfObjectParser.DefaultMaxDepth).Write(value, buffer);
        return System.Text.Encoding.Latin1.GetString(buffer.WrittenSpan);
    }
}
