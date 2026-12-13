using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The comparer the round trips are held to sees each difference a rewrite must not make, and accepts only what a rewrite
/// does to a graph: renumbering, a reference to nothing written null, a direct stream or trailer dictionary written as an
/// object of its own.
/// </summary>
public sealed class PdfGraphComparerTests
{
    [Fact]
    public void A_graph_renumbered_is_the_same_graph()
    {
        using var expected = Open("/Extra 4 0 R", (4, "<< /A [1 2.5 (s) /N true null] >>"));
        using var actual = Open("/Extra 9 0 R", (9, "<< /A [1 2.5 (s) /N true null] >>"));

        PdfGraphComparer.Compare(expected, actual).Should().BeNull();
    }

    [Theory]
    [InlineData("<< /A 1 >>", "<< /A 2 >>", "/Root (1 0 R) /Extra (4 0 R) /A: 1 against 2.")]
    [InlineData("<< /A 1 /B 2 >>", "<< /A 1 >>", "/Root (1 0 R) /Extra (4 0 R): /B is missing.")]
    [InlineData("<< /A 1 >>", "<< /A 1 /B 2 >>", "/Root (1 0 R) /Extra (4 0 R): /B is added.")]
    [InlineData("[1 2]", "[1 2 3]", "/Root (1 0 R) /Extra (4 0 R): 2 elements against 3.")]
    [InlineData("<< /A /X >>", "<< /A (X) >>", "/Root (1 0 R) /Extra (4 0 R) /A: /X against \"X\".")]
    [InlineData("<< /A 1 >>", "<< /A 1.0 >>", "/Root (1 0 R) /Extra (4 0 R) /A: 1 against 1.0.")]
    public void A_value_changed_added_or_removed_is_a_difference(string before, string after, string difference)
    {
        using var expected = Open("/Extra 4 0 R", (4, before));
        using var actual = Open("/Extra 4 0 R", (4, after));

        PdfGraphComparer.Compare(expected, actual).Should().Be(difference);
    }

    [Fact]
    public void An_object_two_places_share_in_one_graph_and_not_in_the_other_is_a_difference()
    {
        using var expected = Open("/A 4 0 R /B 4 0 R", (4, "(shared)"));
        using var actual = Open("/A 4 0 R /B 5 0 R", (4, "(shared)"), (5, "(shared)"));

        PdfGraphComparer.Compare(expected, actual).Should().Contain("pairs with").And.Contain("paired otherwise before");
    }

    [Fact]
    public void Streams_whose_encoded_bytes_differ_are_a_difference_and_their_lengths_none()
    {
        using var expected = Open("/Extra 4 0 R", (4, "<< /Length 3 >>\nstream\nabc\nendstream"));
        using var same = Open("/Extra 4 0 R", (4, "<< /Length 5 0 R >>\nstream\nabc\nendstream"), (5, "3"));
        using var other = Open("/Extra 4 0 R", (4, "<< /Length 3 >>\nstream\nabd\nendstream"));

        PdfGraphComparer.Compare(expected, same).Should().BeNull("a stream's /Length is the writer's");
        PdfGraphComparer.Compare(expected, other).Should().Contain("the streams' encoded bytes differ");
    }

    [Fact]
    public void A_reference_to_nothing_is_null_and_a_null_entry_no_entry()
    {
        using var expected = Open("/A [9 0 R] /B 9 0 R", []);
        using var actual = Open("/A [null]", []);

        PdfGraphComparer.Compare(expected, actual).Should().BeNull();
    }

    [Fact]
    public void A_reference_against_a_direct_dictionary_is_a_difference()
    {
        using var expected = Open("/Extra 4 0 R", (4, "<< /A 1 >>"));
        using var actual = Open("/Extra << /A 1 >>", []);

        PdfGraphComparer.Compare(expected, actual).Should().Be("/Root (1 0 R) /Extra: a reference against a direct value.");
        PdfGraphComparer.Compare(actual, expected).Should().Be("/Root (1 0 R) /Extra: a direct value against a reference.");
    }

    [Fact]
    public void Two_direct_streams_written_as_one_object_are_a_difference()
    {
        using var expected = Open("/A <</Length 1>>stream\nx\nendstream /B <</Length 1>>stream\nx\nendstream", []);
        using var apart = Open("/A 4 0 R /B 5 0 R", (4, "<< /Length 1 >>\nstream\nx\nendstream"), (5, "<< /Length 1 >>\nstream\nx\nendstream"));
        using var shared = Open("/A 4 0 R /B 4 0 R", (4, "<< /Length 1 >>\nstream\nx\nendstream"));

        PdfGraphComparer.Compare(expected, apart).Should().BeNull("a direct stream is written as an object of its own");
        PdfGraphComparer.Compare(expected, shared).Should().Contain("which another place names");
    }

    [Fact]
    public void A_catalog_version_may_be_missing_only_when_its_removal_was_reported()
    {
        using var expected = Open("/Version /1.4", []);
        using var actual = Open(string.Empty, []);

        PdfGraphComparer.Compare(expected, actual).Should().Be("/Root (1 0 R): /Version is missing.");
        PdfGraphComparer.Compare(expected, actual, catalogVersionDropped: true).Should().BeNull();
    }

    /// <summary>A document whose catalog holds <paramref name="catalogEntries"/>, with the objects given beside its page tree.</summary>
    [Fact]
    public void Metadata_a_save_rewrote_is_left_out_and_nothing_else()
    {
        // A 2.0 save carries /Info into XMP: the trailer's /Info and the catalog's /Metadata change, added or not, and are
        // left out when the save says so; any other change is still a difference.
        using var expected = Open("/Metadata 4 0 R /Extra 6 0 R", "/Info 5 0 R", (4, "<< /Length 3 >>\nstream\nabc\nendstream"), (5, "<< /Title (T) >>"), (6, "(x)"));
        using var moved = Open("/Metadata 4 0 R /Extra 6 0 R", "/Info 5 0 R", (4, "<< /Length 3 >>\nstream\nxyz\nendstream"), (5, "<< /CreationDate (D:2026) >>"), (6, "(x)"));
        using var added = Open("/Extra 6 0 R", null, (6, "(x)"));
        using var changed = Open("/Metadata 4 0 R /Extra 6 0 R", "/Info 5 0 R", (4, "<< /Length 3 >>\nstream\nxyz\nendstream"), (5, "<< >>"), (6, "(y)"));

        PdfGraphComparer.Compare(expected, moved).Should().NotBeNull("the metadata differs");
        PdfGraphComparer.Compare(expected, moved, metadataRewritten: true).Should().BeNull();
        PdfGraphComparer.Compare(added, moved, metadataRewritten: true).Should().BeNull("a /Metadata added is left out too");
        PdfGraphComparer.Compare(moved, added, metadataRewritten: true).Should().BeNull("and a /Metadata removed");
        PdfGraphComparer.Compare(expected, changed, metadataRewritten: true).Should().Be("/Root (1 0 R) /Extra (6 0 R): \"x\" against \"y\".");
    }

    private static PdfDocument Open(string catalogEntries, params (int Number, string Body)[] objects) =>
        Open(catalogEntries, null, objects);

    private static PdfDocument Open(string catalogEntries, string? trailerEntries, params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalogEntries} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");

        foreach (var (number, body) in objects)
        {
            builder.WithObject(number, body);
        }

        return new PdfReader().Open(builder.BuildClassic(1, trailerEntries: trailerEntries));
    }
}
