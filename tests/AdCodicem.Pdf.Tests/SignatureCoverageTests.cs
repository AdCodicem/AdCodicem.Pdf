using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A signature's coverage (M04, slice 5): a row of <see cref="PdfSignatureCoverage"/> for each shape of byte range, placed
/// against the revisions' ends, and every hostile range and <c>/Contents</c> the milestone names read as malformed, never
/// trusted.
/// </summary>
public sealed class SignatureCoverageTests
{
    [Fact]
    public void A_range_that_leaves_out_its_own_contents_up_to_the_end_of_the_only_revision_covers_the_whole_file()
    {
        var bytes = SignedFiles.WholeFile();

        var signature = Single(bytes, bytes.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeFile);
        signature.Revision.Should().Be(0);
        var (start, end) = SignedFiles.ContentsOf(bytes);
        signature.Contents.Should().Be(new PdfFileRange(start, end - start));
        signature.ByteRange.Should().Equal(0, start, end, bytes.Length - end);
    }

    [Theory]
    [InlineData("\n", 1)]
    [InlineData("\r", 1)]
    [InlineData("\r\n", 2)]
    [InlineData("", 0)]
    public void A_range_that_ends_right_after_the_eof_marker_or_after_its_line_end_covers_the_revision(string lineEnd, int length)
    {
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildClassic(1);
        byte[] bytes = [.. built.AsSpan(0, built.Length - 1), .. Encoding.ASCII.GetBytes(lineEnd)];
        var marker = bytes.Length - length;

        Single(SignedFiles.Cover(bytes, marker), bytes.Length).Coverage.Should().Be(PdfSignatureCoverage.WholeFile, "a range may end before the line end");
        Single(SignedFiles.Cover(bytes, bytes.Length), bytes.Length).Coverage.Should().Be(PdfSignatureCoverage.WholeFile, "or after it");
    }

    [Fact]
    public void A_range_that_ends_three_bytes_short_of_a_revision_reads_no_byte_to_tell()
    {
        // No line end is three bytes long: the bytes between the range's end and the revision's are not read (#723).
        var signed = SignedFiles.WholeFile();
        var bytes = SignedFiles.Cover([.. signed, .. "\r\n\n"u8], signed.Length);
        using var source = new CountingSource(bytes);
        using var document = PdfDocument.Open(source, options: null, ownsSource: false);
        _ = Coverage(document, new RevisionBoundaries([signed.Length], isReliable: true));

        var before = source.BytesRead;
        Coverage(document, new RevisionBoundaries([signed.Length], isReliable: true)).Should().Be(PdfSignatureCoverage.WholeRevision);
        var exact = source.BytesRead - before;
        before = source.BytesRead;
        Coverage(document, new RevisionBoundaries([bytes.Length], isReliable: true)).Should().Be(PdfSignatureCoverage.Partial);

        (source.BytesRead - before).Should().Be(exact);
    }

    [Fact]
    public void A_range_that_ends_two_bytes_short_of_a_revision_but_not_at_a_line_end_is_partial()
    {
        var bytes = SignedFiles.WholeFile();
        var cut = SignedFiles.Cover(bytes, bytes.Length - 2);

        var signature = Single(cut, cut.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.Partial);
        signature.Revision.Should().BeNull();
    }

    [Fact]
    public void A_signature_over_a_revision_that_later_revisions_follow_covers_that_revision_alone()
    {
        var first = SignedFiles.WholeFile();
        var updated = TestPdfBuilder.AppendIncrementalUpdate(first, 1, [(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>")]);

        var signature = Single(updated, first.Length, updated.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData(false, "[0 0 0 0]")]
    [InlineData(false, "[0 10 20 30]")]
    [InlineData(true, "[0 10 20 30]")]
    public void A_listing_reads_a_window_for_each_signature_and_no_index_again(bool rewritten, string range)
    {
        // Three hundred signatures over an index of two thousand objects more, the dictionaries rewritten by a later revision
        // or not: each is lexed where the newest index places it, and no index is read again for any of them.
        const int Count = 300;
        var fields = new StringBuilder();
        var rewrites = new (int Number, string Body)[Count];

        for (var i = 0; i < Count; i++)
        {
            rewrites[i] = (10 + i, $"<< /Type /Sig /ByteRange {range} /Contents <3082> >>");
            fields.Append(CultureInfo.InvariantCulture, $"<< /FT /Sig /T (S{i}) /V {10 + i} 0 R >> ");
        }

        var builder = SignedFiles.Builder($"/AcroForm << /Fields [{fields}] >>", "null");

        foreach (var (number, body) in rewrites)
        {
            builder.WithObject(number, body);
        }

        for (var i = 0; i < 2000; i++)
        {
            builder.WithObject(1000 + i, "null");
        }

        var first = builder.BuildClassic(1);
        var bytes = rewritten ? TestPdfBuilder.AppendIncrementalUpdate(first, 1, rewrites) : first;
        var source = new CountingSource(bytes);
        using var document = PdfDocument.Open(source, options: null, ownsSource: false);
        _ = document.GetRevisions();
        var before = source.BytesRead;

        document.GetSignatures().Should().HaveCount(Count);

        // Each signature's lexing reads its first window, 8 KB, twice at most; the rest, the file three times at most: twice
        // for the listing, and once for the search by which settling the index finds that the file spells no cross-reference
        // stream's type, so that the free rows the builder writes for the numbers it leaves unused hide no hybrid file's
        // object streams (#635, #798).
        (source.BytesRead - before).Should().BeLessThan((Count * 2L * 8192) + (3L * bytes.Length));
    }

    [Fact]
    public void A_signature_over_the_last_revision_that_trailing_bytes_follow_covers_the_revision_not_the_file()
    {
        var signed = SignedFiles.WholeFile();
        byte[] bytes = [.. signed, .. "junk after the marker\n"u8];

        var signature = Single(bytes, signed.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Fact]
    public void A_range_that_ends_inside_a_revision_is_partial()
    {
        var bytes = SignedFiles.WholeFile();
        var cut = SignedFiles.Cover(bytes, bytes.Length - 20);

        Single(cut, cut.Length).Coverage.Should().Be(PdfSignatureCoverage.Partial);
    }

    [Fact]
    public void Covered_bytes_past_a_revision_end_by_four_gibibytes_less_one_are_not_taken_for_its_line_end()
    {
        // In a file past 4 GiB, a distance of 2^32 - 1 back to the revision's end is one byte once cast to int: bounded as a
        // long first, it reads nothing, and the line feed every byte of this source holds is not taken for that end (#723).
        const long Covered = (1L << 32) + 10;
        using var source = new LineFeeds(Covered + 100);
        var bytes = new SignatureBytes(SignatureBytesStatus.Located, new PdfFileRange(50, 60), new PdfFileRange(100, 10), 8, AllZero: false);

        var coverage = SignatureCoverage.Decide(
            SignatureRangeForm.Integers, [0, 100, 110, Covered - 110], SignaturePlace.InFile, bytes, legacyUsageRights: false, source,
            new RevisionBoundaries([Covered - uint.MaxValue], isReliable: true), out var revision, out var defect);

        coverage.Should().Be(PdfSignatureCoverage.Partial);
        revision.Should().BeNull();
        defect.Should().Be(SignatureCoverageDefect.EndsInsideRevision);
    }

    [Fact]
    public void A_range_that_ends_inside_its_own_dictionary_is_partial()
    {
        var bytes = SignedFiles.WholeFile();
        var (_, end) = SignedFiles.ContentsOf(bytes);
        var cut = SignedFiles.Cover(bytes, end + 1);

        Single(cut, cut.Length).Coverage.Should().Be(PdfSignatureCoverage.Partial);
        Single(cut, end + 1, cut.Length).Coverage.Should().Be(PdfSignatureCoverage.Partial, "a revision ending where the range does leaves the dictionary's end out all the same");
    }

    [Fact]
    public void A_range_that_ends_with_its_own_dictionary_where_a_revision_ends_covers_that_revision()
    {
        var bytes = SignedFiles.WholeFile();
        var (_, end) = SignedFiles.ContentsOf(bytes);
        var dictionaryEnd = end + " >>".Length;
        var cut = SignedFiles.Cover(bytes, dictionaryEnd);

        var signature = Single(cut, dictionaryEnd, cut.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Fact]
    public void A_range_that_ends_far_before_a_revisions_end_reads_none_of_the_bytes_between()
    {
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, $"({new string('x', 1_000_000)})").BuildClassic(1);
        var (_, end) = SignedFiles.ContentsOf(bytes);
        var cut = SignedFiles.Cover(bytes, end + " >>".Length);
        using var source = new CountingSource(cut);
        using var document = PdfDocument.Open(source, options: null, ownsSource: false);

        Coverage(document, new RevisionBoundaries([cut.Length], isReliable: true)).Should().Be(PdfSignatureCoverage.Partial);
        source.BytesRead.Should().BeLessThan(500_000, "the million bytes between the range's end and the revision's are not read");
    }

    [Fact]
    public void A_range_that_leaves_out_other_bytes_beside_its_own_contents_is_partial()
    {
        var bytes = SignedFiles.Builder()
            .WithObject(5, $"<< {SignedFiles.Head} /ByteRange [0000000000 0000000000 0000000000 0000000000 0000000000 0000000000] /Contents <3082ABCD> >>")
            .BuildClassic(1);
        var (start, end) = SignedFiles.ContentsOf(bytes);
        var text = Encoding.Latin1.GetString(bytes);
        var slot = text.IndexOf("[0000000000", StringComparison.Ordinal);
        var values = $"[{0:D10} {10:D10} {20:D10} {start - 20:D10} {end:D10} {bytes.Length - end:D10}]";
        Encoding.ASCII.GetBytes(values).CopyTo(bytes, slot);

        Single(bytes, bytes.Length).Coverage.Should().Be(PdfSignatureCoverage.Partial);
    }

    [Theory]
    [InlineData("[0 /********** /********** /**********]")]
    [InlineData("[0 0 0 0]")]
    [InlineData("[0 0 0 0 0 0]")]
    [InlineData("[0000000000 0000000000 0000000000 0000000000]")]
    public void A_range_of_names_or_zeros_is_a_placeholder(string range)
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange {range} /Contents <3082ABCD> >>").BuildClassic(1);

        Single(bytes, bytes.Length).Coverage.Should().Be(PdfSignatureCoverage.Placeholder);
    }

    [Fact]
    public void Contents_of_zeros_is_a_placeholder_whatever_the_range_says()
    {
        var bytes = SignedFiles.Builder()
            .WithObject(5, $"<< {SignedFiles.Head} /ByteRange [0 1000000000 1000000000 1000000000] /Contents <0000000000> >>")
            .BuildClassic(1);

        Single(bytes, bytes.Length).Coverage.Should().Be(PdfSignatureCoverage.Placeholder);
    }

    [Theory]
    [InlineData("[0 10 20]", "an odd count")]
    [InlineData("[0 10]", "a single pair, which leaves out nothing")]
    [InlineData("[0 -10 20 30]", "a negative length")]
    [InlineData("[-5 10 20 30]", "a negative offset")]
    [InlineData("[5 10 20 30]", "a range that does not start at 0")]
    [InlineData("[0 30 20 30]", "overlapping pairs")]
    [InlineData("[0 10 40 5 20 5]", "descending pairs")]
    [InlineData("[0 10 20 99999999]", "a length past the file")]
    [InlineData("[0 10 99999999 1]", "an offset past the file")]
    [InlineData("[0 10 20 9223372036854775807]", "a length a sum would overflow")]
    [InlineData("[0 10.5 20 30]", "a real")]
    [InlineData("[0 10 4 0 R 30]", "a reference")]
    [InlineData("[0 10 (20) 30]", "a string")]
    [InlineData("7 0 R", "an indirect range")]
    [InlineData("<< >>", "no array")]
    [InlineData("[]", "an empty array")]
    [InlineData("[0 0]", "a single pair of zeros")]
    [InlineData("[0 0 0]", "three zeros, an odd count")]
    [InlineData("[0 10 20 30 40]", "an odd count past two pairs")]
    public void A_range_that_is_not_what_the_specification_requires_is_malformed(string range, string because)
    {
        var bytes = SignedFiles.Builder()
            .WithObject(5, $"<< {SignedFiles.Head} /ByteRange {range} /Contents <3082ABCD> >>")
            .WithObject(7, "[0 10 20 30]")
            .BuildClassic(1);

        Single(bytes, bytes.Length).Coverage.Should().Be(PdfSignatureCoverage.Malformed, because);
    }

    [Fact]
    public void Ten_thousand_contiguous_pairs_whose_only_gap_is_the_contents_are_placed_reading_the_dictionary_a_bounded_number_of_times()
    {
        // 20,000 values each ten digits wide, patched once the file is built: every pair but the last runs up to the
        // /Contents without a gap, the last from its end to the file's.
        var slot = $"[{string.Join(' ', Enumerable.Repeat("0000000000", 20_000))}]";
        var built = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange {slot} /Contents <3082ABCD> >>").BuildClassic(1);
        var (start, end) = SignedFiles.ContentsOf(built);
        var values = new long[20_000];

        for (var i = 0; i < 9_999; i++)
        {
            values[2 * i] = (long)i * start / 9_999;
            values[(2 * i) + 1] = ((long)(i + 1) * start / 9_999) - values[2 * i];
        }

        values[^2] = end;
        values[^1] = built.Length - end;
        var bytes = WriteRange(built, values);
        using var source = new CountingSource(bytes);
        using var document = PdfDocument.Open(source, options: null, ownsSource: false);
        var opened = source.BytesRead;

        var signature = SignatureDescriber.Describe(document, new RevisionBoundaries([bytes.Length], isReliable: true)).Should().ContainSingle().Subject;

        signature.ByteRangeCount.Should().Be(20_000);
        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeFile, "the range is weighed whole, its last pair ending at the file's end");
        signature.Revision.Should().Be(0);
        // The dictionary is most of the file: parsed once, lexed once for its /Contents, the range never read again pair by pair.
        (source.BytesRead - opened).Should().BeLessThan(3L * bytes.Length);
    }

    [Fact]
    public void Ten_thousand_pairs_that_leave_a_gap_between_each_are_kept_in_part_and_malformed()
    {
        var builder = new StringBuilder("[0 1");

        for (var i = 1; i < 10_000; i++)
        {
            builder.Append(' ').Append(2 * i).Append(" 1");
        }

        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange {builder}] /Contents <3082ABCD> >>").BuildClassic(1);

        var signature = Single(bytes, bytes.Length);

        signature.ByteRangeCount.Should().Be(20_000);
        signature.ByteRange.Should().HaveCount(64).And.StartWith([0L, 1, 2, 1]);
        signature.Coverage.Should().Be(PdfSignatureCoverage.Malformed, "none of its gaps is the signature's /Contents");
    }

    [Theory]
    [InlineData(4, 4)]
    [InlineData(64, 64)]
    [InlineData(66, 64)]
    public void A_range_keeps_its_first_sixty_four_integers_and_tells_how_many_it_writes(int written, int kept)
    {
        var range = string.Join(' ', Enumerable.Range(0, written));
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange [{range}] /Contents <3082ABCD> >>").BuildClassic(1);

        var signature = Single(bytes, bytes.Length);

        signature.ByteRangeCount.Should().Be(written);
        signature.ByteRange.Should().Equal(Enumerable.Range(0, kept).Select(i => (long)i));
    }

    [Theory]
    [InlineData("/Name", "a name")]
    [InlineData("6 0 R", "a reference")]
    [InlineData("(3082ABCD)", "a literal string")]
    [InlineData("<3082ABC>", "odd hexadecimal")]
    [InlineData("<3082 ABCD>", "white space between the digits")]
    [InlineData("<3082ABCG>", "a letter that is no digit")]
    [InlineData("<>", "an empty string")]
    [InlineData("null", "null")]
    [InlineData("[<3082ABCD>]", "an array")]
    public void A_contents_that_is_not_a_string_of_hexadecimal_digits_is_malformed(string contents, string because)
    {
        var bytes = SignedFiles.Builder()
            .WithObject(5, $"<< {SignedFiles.Head} /ByteRange {SignedFiles.RangeSlot} /Contents {contents} >>")
            .WithObject(6, "<3082ABCD>")
            .BuildClassic(1);
        var text = Encoding.Latin1.GetString(bytes);
        var slot = text.IndexOf(SignedFiles.RangeSlot, StringComparison.Ordinal) + SignedFiles.RangeSlot.Length;
        var start = slot + " /Contents ".Length;
        var end = start + contents.Length;
        var patched = SignedFiles.Patch(bytes, 0, start, end, bytes.Length - end);

        var signature = Single(patched, patched.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.Malformed, because);
    }

    [Fact]
    public void A_dictionary_without_contents_or_with_two_is_malformed()
    {
        var none = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange [0 10 20 30] >>").BuildClassic(1);
        var twice = SignedFiles.WholeFile(entries: "/Contents <3082ABCD> ");

        Single(none, none.Length).Contents.Should().BeNull();
        Single(none, none.Length).Coverage.Should().Be(PdfSignatureCoverage.Malformed);
        Single(twice, twice.Length).Contents.Should().BeNull();
        Single(twice, twice.Length).Coverage.Should().Be(PdfSignatureCoverage.Malformed);
    }

    [Fact]
    public void A_dictionary_without_a_range_is_malformed_unless_it_is_the_usage_rights_of_pdf_1_5()
    {
        var approval = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /Contents <3082ABCD> >>").BuildClassic(1);
        var legacy = SignedFiles.Builder("/Perms << /UR 6 0 R >>", "<< >>")
            .WithObject(6, "<< /Type /Sig /Filter /Adobe.PPKLite /Contents <3082ABCD> >>")
            .BuildClassic(1);

        Single(approval, approval.Length).Coverage.Should().Be(PdfSignatureCoverage.Malformed);
        var rights = Single(legacy, legacy.Length);
        rights.Kind.Should().Be(PdfSignatureKind.UsageRights);
        rights.Coverage.Should().Be(PdfSignatureCoverage.NotApplicable);
        rights.ByteRange.Should().BeEmpty();
    }

    [Fact]
    public void A_gap_that_holds_more_than_the_contents_is_malformed()
    {
        // Signature wrapping: the gap reaches past the string, over bytes no validator digests.
        var bytes = SignedFiles.WholeFile();
        var (start, end) = SignedFiles.ContentsOf(bytes);
        var wrapped = SignedFiles.Patch(bytes, 0, start, end + 3, bytes.Length - end - 3);
        var before = SignedFiles.Patch(bytes, 0, start - 3, end, bytes.Length - end);

        Single(wrapped, wrapped.Length).Coverage.Should().Be(PdfSignatureCoverage.Malformed);
        Single(before, before.Length).Coverage.Should().Be(PdfSignatureCoverage.Malformed, "a gap that starts before the string is no more its /Contents");
    }

    [Fact]
    public void A_gap_that_holds_its_contents_and_the_next_object_is_malformed()
    {
        // Signature wrapping over a whole object: the gap runs from the /Contents string to the end of object 6.
        var bytes = SignedFiles.Builder()
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /Type /Annot /Subtype /Text /Contents (left out) >>")
            .BuildClassic(1);
        var (start, _) = SignedFiles.ContentsOf(bytes);
        var text = Encoding.Latin1.GetString(bytes);
        var after = text.IndexOf("endobj", text.IndexOf("6 0 obj", StringComparison.Ordinal), StringComparison.Ordinal) + "endobj".Length;
        var wrapped = SignedFiles.Patch(bytes, 0, start, after, bytes.Length - after);

        var signature = Single(wrapped, wrapped.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
        signature.Revision.Should().BeNull();
    }

    [Theory]
    [InlineData("an empty pair at the file's end", PdfSignatureCoverage.WholeFile)]
    [InlineData("an empty pair before the contents", PdfSignatureCoverage.WholeFile)]
    [InlineData("a pair repeated", PdfSignatureCoverage.Malformed)]
    [InlineData("a negative length the next pair steps back over", PdfSignatureCoverage.Malformed)]
    [InlineData("a range that starts past 0 and leaves out only the contents", PdfSignatureCoverage.Malformed)]
    [InlineData("a last length one byte past the file", PdfSignatureCoverage.Malformed)]
    public void A_range_whose_only_gap_is_its_contents_is_still_weighed_pair_by_pair(string shape, PdfSignatureCoverage coverage)
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange {SixSlot} /Contents <3082ABCD> >>").BuildClassic(1);
        var (start, end) = SignedFiles.ContentsOf(bytes);
        long length = bytes.Length;
        long[] values = shape switch
        {
            "an empty pair at the file's end" => [0, start, end, length - end, length, 0],
            "an empty pair before the contents" => [0, start, start, 0, end, length - end],
            "a pair repeated" => [0, start, end, length - end, end, length - end],
            "a negative length the next pair steps back over" => [0, start, end, -1, end - 1, length - end + 1],
            "a range that starts past 0 and leaves out only the contents" => [1, start - 1, start, 0, end, length - end],
            _ => [0, start, start, 0, end, length - end + 1],
        };

        Single(WriteRange(bytes, values), length).Coverage.Should().Be(coverage, shape);
    }

    [Fact]
    public void A_gap_that_is_exactly_another_signatures_contents_is_malformed()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 8 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(8, "<< /FT /Sig /T (Signature2) /V 9 0 R >>")
            .WithObject(9, "<< /Type /Sig /Contents <3082EEEE> >>")
            .BuildClassic(1);
        var text = Encoding.Latin1.GetString(bytes);
        var other = text.IndexOf("<3082EEEE>", StringComparison.Ordinal);
        var patched = SignedFiles.Patch(bytes, 0, other, other + 10, bytes.Length - other - 10);

        using var document = PdfDocument.Open(patched);
        var signatures = SignatureDescriber.Describe(document, new RevisionBoundaries([patched.Length], isReliable: true));

        signatures[0].Coverage.Should().Be(PdfSignatureCoverage.Malformed);
    }

    [Fact]
    public void A_dictionary_in_an_object_stream_is_malformed()
    {
        var bytes = SignedFiles.Builder().WithObject(5, "<< /Type /Sig /ByteRange [0 10 20 30] /Contents <3082ABCD> >>")
            .BuildWithXRefStream(1, compressedObjects: [5]);

        var signature = Single(bytes, bytes.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
        signature.Contents.Should().BeNull();
    }

    [Theory]
    [InlineData("/AcroForm << /Fields [4 0 R] >>", "<< /FT /Sig /T (Signature1) /V DICT >>", PdfSignatureKind.Approval)]
    [InlineData("/Perms << /UR3 DICT >>", "<< >>", PdfSignatureKind.UsageRights)]
    [InlineData("/Perms 6 0 R", "<< >>", PdfSignatureKind.UsageRights)]
    public void A_dictionary_written_direct_is_lexed_in_the_object_that_holds_it(string catalogEntries, string field, PdfSignatureKind kind)
    {
        // A field's own /V, or an entry of /Perms in the catalog or in a /Perms of its own: LiveCycle writes a /UR3 so.
        var dictionary = SignedFiles.Dictionary();
        var bytes = SignedFiles.Builder(catalogEntries.Replace("DICT", dictionary, StringComparison.Ordinal), field.Replace("DICT", dictionary, StringComparison.Ordinal))
            .WithObject(6, $"<< /UR3 {dictionary} >>")
            .BuildClassic(1);
        var patched = SignedFiles.Cover(bytes, bytes.Length);

        var signature = Single(patched, patched.Length);

        signature.Kind.Should().Be(kind);
        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeFile);
        signature.Contents!.Value.Offset.Should().Be(SignedFiles.ContentsOf(patched).Start);
    }

    [Fact]
    public void A_dictionary_written_direct_in_a_field_written_direct_has_no_bytes_to_lex_and_is_malformed()
    {
        var bytes = SignedFiles.Builder(field: $"<< /T (Parent) /Kids [<< /FT /Sig /T (Signature1) /V {SignedFiles.Dictionary()} >>] >>").BuildClassic(1);
        var patched = SignedFiles.Cover(bytes, bytes.Length);

        var signature = Single(patched, patched.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
        signature.Contents.Should().BeNull();
    }

    [Theory]
    [InlineData("/AcroForm << /Fields [4 0 R] >>", "<< /FT /Sig /T (Signature1) /V << /Contents <3082> >> /V DICT >>")]
    [InlineData("/AcroForm << /Fields [4 0 R] >>", "<< /FT /Sig /T (Signature1) /V DICT /V << >> >>")]
    [InlineData("/Perms << /UR3 << /Contents <3082> >> /UR3 DICT >>", "<< >>")]
    [InlineData("/Perms << /UR3 DICT >> /Perms << /UR3 << >> >>", "<< >>")]
    public void A_key_written_twice_on_the_way_to_a_direct_dictionary_leaves_its_bytes_unknown_and_it_malformed(string catalogEntries, string field)
    {
        // The parser keeps one value of a key written twice, the lexer would follow the other: neither is the file's to choose.
        var dictionary = SignedFiles.Dictionary();
        var bytes = SignedFiles.Builder(catalogEntries.Replace("DICT", dictionary, StringComparison.Ordinal), field.Replace("DICT", dictionary, StringComparison.Ordinal))
            .BuildClassic(1);
        var patched = SignedFiles.Cover(bytes, bytes.Length);

        var signature = Single(patched, patched.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
        signature.Contents.Should().BeNull();
    }

    [Theory]
    [InlineData("<< /V << >> /V << /Contents <3082> >> >>", "DuplicateKey", "the key twice")]
    [InlineData("<< /V << /Contents <3082> /V << >> >> /A << /V 1 >> >>", "Located", "the key again only in nested values")]
    [InlineData("<< /V << /Contents <3082> >> /A [ endobj ] >>", "Located", "an object's end after the value")]
    [InlineData("<< /V << /Contents <3082> >> /T (a) endobj", "Located", "a holder the parser closes at its object's end")]
    [InlineData("<< /V << /Contents <3082> >> 5 /V << >> >>", "NotFound", "a key that is no name, which the parser passes over")]
    [InlineData("<< /V << /Contents <3082> >> trailer /V << >> >>", "NotFound", "a keyword the parser reads on past")]
    [InlineData("<< /V << /Contents <3082> >> /T (a)", "Located", "the file's end after the value")]
    public void The_holders_keys_after_the_value_are_read_before_it_is_located(string body, string status, string because)
    {
        var bytes = Encoding.ASCII.GetBytes($"4 0 obj\n{body}");

        SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(4, 0), ["V"], int.MaxValue)
            .Status.ToString().Should().Be(status, because);
    }

    [Fact]
    public void A_window_that_ends_in_the_holder_past_the_value_grows_to_read_its_other_keys()
    {
        // The first window ends in the white space after the value: the key written again past it is read once it grows.
        var bytes = Encoding.ASCII.GetBytes($"4 0 obj\n<< /V << /Contents <3082> >>{new string(' ', 2 * SignatureBytes.InitialWindow)}/V << >> >>\nendobj\n");

        SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(4, 0), ["V"], int.MaxValue)
            .Status.ToString().Should().Be("DuplicateKey");
    }

    [Theory]
    [InlineData("/V 7 0 R", "a value that is no dictionary")]
    [InlineData("/W << >>", "no such key")]
    [InlineData("/V [<< >>]", "an array")]
    public void A_key_path_that_leads_to_no_dictionary_is_not_found(string entries, string because)
    {
        var bytes = Encoding.ASCII.GetBytes($"4 0 obj\n<< /T (x) /Kids [<< /V << >> >>] {entries} /U 3 0 R >>\nendobj\n");

        SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(4, 0), ["V"], int.MaxValue)
            .Status.Should().Be(SignatureBytesStatus.NotFound, because);
    }

    [Fact]
    public void An_unreliable_history_or_an_unknown_end_leaves_the_coverage_undecidable()
    {
        var bytes = SignedFiles.WholeFile();
        using var document = PdfDocument.Open(bytes);

        Coverage(document, new RevisionBoundaries([bytes.Length], isReliable: false)).Should().Be(PdfSignatureCoverage.Undecidable);
        Coverage(document, new RevisionBoundaries([-1], isReliable: true)).Should().Be(PdfSignatureCoverage.Undecidable);
        Coverage(document, new RevisionBoundaries([], isReliable: true)).Should().Be(PdfSignatureCoverage.Undecidable);
        Coverage(document, RevisionBoundaries.Unknown).Should().Be(PdfSignatureCoverage.Undecidable);
        Coverage(document, new RevisionBoundaries([-1, bytes.Length], isReliable: true)).Should().Be(PdfSignatureCoverage.WholeFile, "the end it matches is known");
        Coverage(document, new RevisionBoundaries([100, 200], isReliable: true)).Should().Be(PdfSignatureCoverage.Partial, "every end is known and none matches");
    }

    [Fact]
    public void A_dictionary_longer_than_what_the_reader_reads_of_one_object_leaves_the_coverage_undecidable()
    {
        var digits = new string('A', 2 * SignatureBytes.InitialWindow);
        var bytes = SignedFiles.WholeFile($"<{digits}>");
        using var whole = PdfDocument.Open(bytes);
        using var bounded = PdfDocument.Open(bytes, new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = SignatureBytes.InitialWindow } });
        var boundaries = new RevisionBoundaries([bytes.Length], isReliable: true);

        Coverage(whole, boundaries).Should().Be(PdfSignatureCoverage.WholeFile, "the window grows to the object's end");
        SignatureBytes.Locate(bounded.Source, SignedFiles.ContentsOf(bytes).Start - 200, new Objects.PdfObjectId(5, 0), SignatureBytes.InitialWindow)
            .Status.Should().Be(SignatureBytesStatus.NotFound, "what lies there is not the object's header");
        var position = Encoding.Latin1.GetString(bytes).IndexOf("5 0 obj", StringComparison.Ordinal);
        SignatureBytes.Locate(bounded.Source, position, new Objects.PdfObjectId(5, 0), SignatureBytes.InitialWindow)
            .Status.Should().Be(SignatureBytesStatus.Cut);
    }

    [Theory]
    [InlineData("/Reference [<< /Type /SigRef /Contents <00> >>]", "a dictionary nested in a value")]
    [InlineData("/Reason (a >> b /Contents <00>)", "a literal string holding a dictionary's end and a key")]
    [InlineData("/Prop_Build << /App << /Name /Contents >> >>", "a name in a nested dictionary")]
    [InlineData("/Reason (trailer startxref %%EOF)", "keywords in a string")]
    [InlineData("/Cert 6 0 R", "a reference before the key")]
    [InlineData("% a comment /Contents <00>\n", "a comment")]
    public void Contents_is_found_among_the_dictionarys_own_keys_alone(string before, string because)
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} {before} /ByteRange {SignedFiles.RangeSlot} /Contents <3082ABCD> >>")
            .WithObject(6, "<< >>")
            .BuildClassic(1);
        var patched = SignedFiles.Cover(bytes, bytes.Length);

        var signature = Single(patched, patched.Length);

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeFile, because);
        signature.Contents!.Value.Offset.Should().Be(SignedFiles.ContentsOf(patched).Start, because);
    }

    [Fact]
    public void A_contents_key_written_with_escapes_is_the_key_the_parser_reads()
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange {SignedFiles.RangeSlot} /Con#74ents <3082ABCD> >>").BuildClassic(1);
        var text = Encoding.Latin1.GetString(bytes);
        var start = text.IndexOf("<3082ABCD>", StringComparison.Ordinal);
        var patched = SignedFiles.Patch(bytes, 0, start, start + 10, bytes.Length - start - 10);

        Single(patched, patched.Length).Coverage.Should().Be(PdfSignatureCoverage.WholeFile);
    }

    [Theory]
    [InlineData("/Con#7", "an escape cut short")]
    [InlineData("/Contents#20", "a key one byte longer")]
    [InlineData("/Cont", "a key shorter")]
    [InlineData("/Contentz", "another letter")]
    [InlineData("/Con#7Aents", "another escaped letter")]
    public void A_key_that_decodes_to_another_name_is_not_contents(string key, string because)
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange [0 10 20 30] {key} <3082ABCD> >>").BuildClassic(1);

        Single(bytes, bytes.Length).Contents.Should().BeNull(because);
    }

    [Fact]
    public void A_dictionary_the_parser_closes_at_endobj_is_not_lexed_past_its_object()
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange [0 10 20 30] /Contents <3082ABCD> /X [").BuildClassic(1);
        var position = Encoding.Latin1.GetString(bytes).IndexOf("5 0 obj", StringComparison.Ordinal);
        using var document = PdfDocument.Open(bytes);

        SignatureBytes.Locate(document.Source, position, new Objects.PdfObjectId(5, 0), int.MaxValue).Status.Should().Be(SignatureBytesStatus.NotFound);
    }

    [Theory]
    [InlineData(">>", 1)]
    [InlineData("6 0 R", 1)]
    [InlineData("6 0 R", 2)]
    [InlineData("6 0 R", 3)]
    [InlineData("6 0 R", 4)]
    public void A_token_the_first_windows_edge_splits_grows_the_window(string target, int split)
    {
        // The dictionary's closing '>>', or a reference before it, straddles the first window's edge by split bytes.
        static string Body(int padding) => $"5 0 obj\n<< /Type /Sig /Contents <3082ABCD> /Pad ({new string('x', padding)}) /Cert 6 0 R >>\nendobj\n";
        var at = target == ">>" ? Body(0).LastIndexOf(">>", StringComparison.Ordinal) : Body(0).IndexOf("6 0 R", StringComparison.Ordinal);
        var body = Body(SignatureBytes.InitialWindow - at - split);
        byte[] bytes = [.. Encoding.ASCII.GetBytes(body), .. new byte[SignatureBytes.InitialWindow]];

        var found = SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(5, 0), int.MaxValue);

        found.Status.Should().Be(SignatureBytesStatus.Located);
        found.Contents.Length.Should().Be(10);
    }

    [Theory]
    [InlineData("5 0 obj\n[1]\nendobj\n", "no dictionary after the header")]
    [InlineData("5 0 obj\n<< /Contents <3082> ]\nendobj\n", "a dictionary closed by a bracket")]
    [InlineData("5 0 obj\n<< 5 /Contents <3082> >>\nendobj\n", "a key that is no name")]
    [InlineData("5 0 obj\n<< /Contents <3082", "a string the file's end cuts")]
    [InlineData("5 0 obj\n<< /N 5 6 /Contents <3082> >>\nendobj\n", "two integers that are no reference")]
    [InlineData("6 0 obj\n<< /Contents <3082> >>\nendobj\n", "another object's header")]
    [InlineData("5 0 obj\n<< /Contents <3082> /X [\nendobj\n] >>\n", "an object's end inside the dictionary, bytes after it closing it")]
    [InlineData("5 0 obj\n<< /Contents <3082> /X [\n6 0 obj\n] >>\n", "an object's header inside the dictionary")]
    [InlineData("5 0 obj\n<< /Contents <3082> /X [\nstream\n] >>\n", "a stream's start inside the dictionary")]
    [InlineData("5 0 obj\n<< /Contents <3082> /X [\nendstream\n] >>\n", "a stream's end inside the dictionary")]
    [InlineData("5 0 obj\n<< /Contents <3082> /X [\nxref\n] >>\n", "a cross-reference table inside the dictionary")]
    [InlineData("5 0 obj\n<< /Contents <3082> /X [\ntrailer\n] >>\n", "a trailer inside the dictionary")]
    [InlineData("5 0 obj\n<< /Contents <3082> /X [\nstartxref\n] >>\n", "a startxref inside the dictionary")]
    public void What_is_not_this_objects_dictionary_gives_no_location(string text, string because)
    {
        var found = SignatureBytes.Locate(PdfFileSource.FromMemory(Encoding.ASCII.GetBytes(text)), 0, new Objects.PdfObjectId(5, 0), int.MaxValue);

        found.Status.Should().Be(SignatureBytesStatus.NotFound, because);
    }

    [Fact]
    public void An_integer_value_that_is_no_reference_is_passed_over()
    {
        var found = SignatureBytes.Locate(PdfFileSource.FromMemory("5 0 obj\n<< /N 5 /Contents <3082> >>\nendobj\n"u8.ToArray()), 0, new Objects.PdfObjectId(5, 0), int.MaxValue);

        found.Status.Should().Be(SignatureBytesStatus.Located);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("\r\n% a comment the entry points at\r\n")]
    public void A_dictionary_the_reader_reads_whole_past_the_space_before_its_header_is_located_whole(string lead)
    {
        // The reader counts what precedes an object's header toward no object's length (#428): from an entry that many bytes
        // short of its header, a dictionary exactly as long as the bound is read whole, and lexed whole (#716).
        var body = "5 0 obj\n<< /Contents <3082> >>\nendobj";
        var bytes = Encoding.ASCII.GetBytes(lead + body + "\n" + new string(' ', 64));

        var found = SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(5, 0), body.Length);

        found.Status.Should().Be(SignatureBytesStatus.Located);
        found.Contents.Offset.Should().Be(lead.Length + body.IndexOf('<', body.IndexOf("/Contents", StringComparison.Ordinal)));
    }

    [Fact]
    public void White_space_before_a_header_counts_no_further_than_the_bound_and_reads_at_most_twice_it()
    {
        // A run longer than the bound is the bound's, as the reader takes it: the window stops at twice the bound — a window
        // of the bound, then one of twice it —, short of the header the run hides.
        const int bound = 64;
        var bytes = Encoding.ASCII.GetBytes(new string(' ', 2 * bound) + "5 0 obj\n<< /Contents <3082> >>\nendobj\n" + new string(' ', 16 * bound));
        using var source = new CountingSource(bytes);

        SignatureBytes.Locate(source, 0, new Objects.PdfObjectId(5, 0), bound).Status.Should().Be(SignatureBytesStatus.Cut);
        source.BytesRead.Should().Be(3 * bound);
    }

    [Fact]
    public void A_window_that_ends_inside_the_header_is_cut()
    {
        var found = SignatureBytes.Locate(PdfFileSource.FromMemory("5 0 obj\n<< /Contents <3082> >>\nendobj\n"u8.ToArray()), 0, new Objects.PdfObjectId(5, 0), 5);

        found.Status.Should().Be(SignatureBytesStatus.Cut);
    }

    [Theory]
    [InlineData("<< /A << /V << >> >> /B 3 0 R /V << /Contents <3082> >> >>", true, "nested values and a reference passed over")]
    [InlineData("<< /A [ endobj", false, "an object's end inside a value")]
    [InlineData("<< /A 1", false, "the file's end")]
    [InlineData("<< 5 /V << >> >>", false, "a key that is no name")]
    [InlineData("<< /A [ endobj ] /V << /Contents <3082> >> >>", false, "an object's end inside a value, bytes after it going on")]
    public void A_key_path_is_followed_among_the_holders_own_keys(string body, bool located, string because)
    {
        var bytes = Encoding.ASCII.GetBytes($"4 0 obj\n{body}");

        SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(4, 0), ["V"], int.MaxValue).Status
            .Should().Be(located ? SignatureBytesStatus.Located : SignatureBytesStatus.NotFound, because);
    }

    [Theory]
    [InlineData("/V", 1)]
    [InlineData("<<", 1)]
    [InlineData("3 0 R", 2)]
    public void A_token_the_windows_edge_splits_on_the_way_to_a_direct_dictionary_grows_the_window(string target, int split)
    {
        static string Body(int padding) => $"4 0 obj\n<< /Pad ({new string('x', padding)}) /Ref 3 0 R /V << /Contents <3082ABCD> >> >>\nendobj\n";
        var at = target == "<<" ? Body(0).IndexOf("<< /Contents", StringComparison.Ordinal) : Body(0).IndexOf(target, StringComparison.Ordinal);
        byte[] bytes = [.. Encoding.ASCII.GetBytes(Body(SignatureBytes.InitialWindow - at - split)), .. new byte[SignatureBytes.InitialWindow]];

        var found = SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(4, 0), ["V"], int.MaxValue);

        found.Status.Should().Be(SignatureBytesStatus.Located);
        found.Contents.Length.Should().Be(10);
    }

    [Fact]
    public void A_keyword_the_windows_edge_ends_on_the_way_to_a_direct_dictionary_is_read_whole_before_it_is_judged()
    {
        // The first window's edge falls right after the "endobj" of "endobjX", a keyword that ends no object.
        static string Body(int padding) => $"4 0 obj\n<< /Pad ({new string('x', padding)}) /A endobjX /V << /Contents <3082ABCD> >> >>\nendobj\n";
        var at = Body(0).IndexOf("endobjX", StringComparison.Ordinal) + "endobj".Length;
        byte[] bytes = [.. Encoding.ASCII.GetBytes(Body(SignatureBytes.InitialWindow - at)), .. new byte[SignatureBytes.InitialWindow]];

        var found = SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(4, 0), ["V"], int.MaxValue);

        found.Status.Should().Be(SignatureBytesStatus.Located);
    }

    [Fact]
    public void A_dictionary_the_first_window_holds_whole_is_read_in_that_window_alone()
    {
        byte[] bytes = [.. "5 0 obj\n<< /Contents <3082> >>\nendobj\n"u8, .. new byte[8 * SignatureBytes.InitialWindow]];
        using var source = new CountingSource(bytes);

        SignatureBytes.Locate(source, 0, new Objects.PdfObjectId(5, 0), int.MaxValue).Status.Should().Be(SignatureBytesStatus.Located);
        source.BytesRead.Should().Be(SignatureBytes.InitialWindow);
    }

    [Fact]
    public void A_dictionary_the_files_end_cuts_within_the_bound_is_not_found_rather_than_cut()
    {
        var bytes = "5 0 obj\n<< /Contents <3082"u8.ToArray();

        SignatureBytes.Locate(PdfFileSource.FromMemory(bytes), 0, new Objects.PdfObjectId(5, 0), bytes.Length).Status
            .Should().Be(SignatureBytesStatus.NotFound, "the window that reaches the bound reaches the file's end too");
    }

    [Fact]
    public void A_well_formed_range_over_a_dictionary_longer_than_one_object_may_be_is_undecidable()
    {
        var bytes = SignedFiles.WholeFile($"<{new string('A', 2 * SignatureBytes.InitialWindow)}>");
        using var document = PdfDocument.Open(bytes, new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = SignatureBytes.InitialWindow } });

        Coverage(document, new RevisionBoundaries([bytes.Length], isReliable: true)).Should().Be(PdfSignatureCoverage.Undecidable);
    }

    [Theory]
    [InlineData("\n\n")]
    [InlineData("\r\r")]
    [InlineData("\n\r")]
    public void Two_bytes_before_a_revisions_end_that_are_no_line_end_leave_the_range_partial(string tail)
    {
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildClassic(1);
        byte[] bytes = [.. built.AsSpan(0, built.Length - 1), .. Encoding.ASCII.GetBytes(tail)];

        Single(SignedFiles.Cover(bytes, bytes.Length - 2), bytes.Length).Coverage.Should().Be(PdfSignatureCoverage.Partial);
    }

    [Theory]
    [InlineData(0, PdfSignatureCoverage.WholeFile)]
    [InlineData(1, PdfSignatureCoverage.WholeFile)]
    [InlineData(3, PdfSignatureCoverage.WholeFile)]
    [InlineData(-1, PdfSignatureCoverage.Partial)]
    public void A_range_that_ends_anywhere_from_the_marker_to_the_revisions_end_covers_it(int pastMarker, PdfSignatureCoverage coverage)
    {
        // The revision ends past "%%EOF" and the white space after it, " \r\n" here: three bytes the range may stop short of.
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildClassic(1);
        byte[] bytes = [.. built.AsSpan(0, built.Length - 1), .. " \r\n"u8];
        var marker = bytes.Length - 3;
        var patched = SignedFiles.Cover(bytes, marker + pastMarker);
        using var document = PdfDocument.Open(patched);

        var signature = SignatureDescriber.Describe(document, new RevisionBoundaries([patched.Length], isReliable: true, [marker])).Should().ContainSingle().Subject;

        signature.Coverage.Should().Be(coverage);
    }

    private static PdfSignatureInfo Single(byte[] bytes, params long[] ends)
    {
        using var document = PdfDocument.Open(bytes);
        var signatures = SignatureDescriber.Describe(document, new RevisionBoundaries(ends, isReliable: true));
        return signatures.Should().ContainSingle().Subject;
    }

    /// <summary>A source of <paramref name="length"/> bytes, each a line feed, that holds none of them.</summary>
    private sealed class LineFeeds(long length) : PdfFileSource
    {
        public override long Length => length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var count = (int)Math.Clamp(length - offset, 0, buffer.Length);
            buffer[..count].Fill((byte)'\n');
            return count;
        }
    }

    private static PdfSignatureCoverage Coverage(PdfDocument document, RevisionBoundaries boundaries) =>
        SignatureDescriber.Describe(document, boundaries).Should().ContainSingle().Subject.Coverage;

    /// <summary>The room a range of six values takes, each ten digits wide.</summary>
    private const string SixSlot = "[0000000000 0000000000 0000000000 0000000000 0000000000 0000000000]";

    /// <summary>Writes <paramref name="values"/> into the first range slot of <paramref name="bytes"/>, padded with spaces so that every offset stays in place.</summary>
    private static byte[] WriteRange(byte[] bytes, long[] values)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var slot = text.IndexOf("/ByteRange [", StringComparison.Ordinal) + "/ByteRange ".Length;
        var width = text.IndexOf(']', slot) + 1 - slot;
        var written = $"[{string.Join(' ', values.Select(value => value.ToString(CultureInfo.InvariantCulture)))}]".PadRight(width);
        written.Length.Should().Be(width, "a written range keeps every offset in place");
        var patched = (byte[])bytes.Clone();
        Encoding.ASCII.GetBytes(written).CopyTo(patched, slot);
        return patched;
    }
}
