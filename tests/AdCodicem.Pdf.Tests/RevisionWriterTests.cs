using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The writer of a revision appended to a file (M03, *Incremental update*): objects under the numbers and generations
/// declared, rows of the caller's own, subsections, the trailer naming the previous section, the revision held whole and
/// patchable until it is committed and not after, and what it refuses.
/// </summary>
public sealed class RevisionWriterTests
{
    [Fact]
    public void A_revision_writes_its_objects_under_their_own_numbers_and_lists_them_in_subsections()
    {
        var output = new MemoryStream();
        using var writer = PdfWriter.ForRevision(output, 32, origin: 1000, [1, 2], crossReferenceStream: false, lineFeedFirst: true, size: 10, firstNumber: 10);
        writer.Declare(new PdfObjectId(4, 2));
        writer.Declare(new PdfObjectId(5));
        writer.ListFree(0, 7, 65_535);
        writer.ListFree(7, 0, 3);
        writer.WriteObject(new PdfObjectId(4, 2), PdfInteger.Create(1));
        writer.WriteObject(new PdfObjectId(5), PdfInteger.Create(2));
        var added = writer.Reserve();
        writer.WriteObject(added, PdfInteger.Create(3));

        var trailer = new PdfDictionary();
        trailer.Set(PdfName.Root, new PdfReference(new PdfObjectId(1)));
        writer.FinishRevision(trailer, previous: 500, [9], [8]);
        output.Length.Should().Be(0, "a revision is held until it is committed");
        writer.Commit();

        added.Should().Be(new PdfObjectId(10));
        writer.Count.Should().Be(3);
        writer.BytesWritten.Should().Be(output.Length);
        Encoding.Latin1.GetString(output.ToArray()).Should().Be(
            "\n4 2 obj\n1\nendobj\n5 0 obj\n2\nendobj\n10 0 obj\n3\nendobj\n"
            + "xref\n0 1\n0000000007 65535 f\r\n4 2\n0000001001 00002 n\r\n0000001018 00000 n\r\n7 1\n0000000000 00003 f\r\n10 1\n0000001035 00000 n\r\n"
            + "trailer\n<</Root 1 0 R /Size 11 /Prev 500 /ID [<09> <08>]>>\nstartxref\n1053\n%%EOF\n");
    }

    [Fact]
    public void A_revision_in_a_stream_lists_rows_of_every_type_under_its_index()
    {
        var output = new MemoryStream();
        using var writer = PdfWriter.ForRevision(output, 32, origin: 300, [], crossReferenceStream: true, lineFeedFirst: false, size: 20, firstNumber: 20);
        writer.ListCompressed(3, 12, 4);
        writer.ListPlaced(2, 70_000, 1);
        writer.ListFree(5, 0, 1);
        writer.Declare(new PdfObjectId(6));
        writer.WriteObject(new PdfObjectId(6), PdfName.Get("Six"));
        writer.FinishRevision(new PdfDictionary(), previous: -1);
        writer.Commit();

        var text = Encoding.Latin1.GetString(output.ToArray());
        text.Should().StartWith("6 0 obj\n/Six\nendobj\n20 0 obj\n");
        text.Should().Contain("/Type /XRef /Size 21 /Index [2 2 5 2 20 1] /W [1 3 1]").And.NotContain("/Prev");
        text.Should().EndWith($"startxref\n{300 + text.IndexOf("20 0 obj", StringComparison.Ordinal)}\n%%EOF\n");
    }

    [Fact]
    public void A_revision_is_patchable_until_it_is_committed_and_not_after()
    {
        var output = new MemoryStream();
        using var writer = PdfWriter.ForRevision(output, 32, origin: 100, [], crossReferenceStream: false, lineFeedFirst: false, size: 2, firstNumber: 2);
        var id = writer.Reserve();
        var at = writer.Position + "2 0 obj\n(".Length;
        writer.WriteObject(id, new PdfString("0000"u8.ToArray()));
        writer.FinishRevision(new PdfDictionary(), previous: 0, [1], [1]);

        writer.Patch(at, "abcd"u8);
        FluentActions.Invoking(() => writer.Patch(99, "a"u8)).Should().Throw<ArgumentOutOfRangeException>("the byte before the revision is the file's");
        FluentActions.Invoking(() => writer.Patch(writer.Position - 1, "ab"u8)).Should().Throw<ArgumentOutOfRangeException>("the patch would run past the revision");
        writer.Patch(writer.Position - 1, "\n"u8);
        writer.Commit();

        Encoding.Latin1.GetString(output.ToArray()).Should().StartWith("2 0 obj\n(abcd)\nendobj\n");
        FluentActions.Invoking(() => writer.Patch(at, "wxyz"u8)).Should().Throw<InvalidOperationException>("the revision was given to the stream");
        FluentActions.Invoking(writer.Commit).Should().Throw<InvalidOperationException>("it was committed already");
    }

    [Fact]
    public async Task A_revision_is_committed_asynchronously_through_the_streams_asynchronous_write_alone()
    {
        using var output = new AsyncOnlyWriteStream();
        using var writer = PdfWriter.ForRevision(output, 32, origin: 0, [], crossReferenceStream: false, lineFeedFirst: false, size: 1, firstNumber: 1);
        FluentActions.Invoking(() => writer.CommitAsync(default)).Should().Throw<InvalidOperationException>("the revision is not finished");
        writer.FinishRevision(new PdfDictionary(), previous: 0, [1], [1]);

        await writer.CommitAsync(TestContext.Current.CancellationToken);

        output.AsyncWrites.Should().Be(1);
        Encoding.Latin1.GetString(output.Written).Should().StartWith("xref\ntrailer\n");
    }

    [Fact]
    public void A_whole_files_writer_refuses_what_only_a_revision_does()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");

        FluentActions.Invoking(() => writer.Declare(new PdfObjectId(1))).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => writer.ListFree(1, 0, 0)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => writer.ListPlaced(1, 0, 0)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => writer.ListCompressed(1, 2, 0)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => writer.FinishRevision(new PdfDictionary(), 0)).Should().Throw<InvalidOperationException>().WithMessage("*Finish ends it*");
        FluentActions.Invoking(() => writer.Patch(0, "a"u8)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(writer.Commit).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_revision_refuses_rows_it_cannot_list_and_objects_it_did_not_declare()
    {
        using var writer = PdfWriter.ForRevision(new MemoryStream(), 32, 0, [], crossReferenceStream: false, lineFeedFirst: false, size: 10, firstNumber: 10);
        writer.Declare(new PdfObjectId(4, 1));
        writer.ListPlaced(5, 10, 0);

        FluentActions.Invoking(() => writer.Declare(new PdfObjectId(4))).Should().Throw<InvalidOperationException>().WithMessage("*lists object 4 already*");
        FluentActions.Invoking(() => writer.ListFree(5, 0, 1)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => writer.Declare(new PdfObjectId(0))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.ListFree(-1, 0, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.Declare(new PdfObjectId(6, 65_536))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.Declare(new PdfObjectId(6, -1))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.ListFree(6, -1, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.ListPlaced(6, -1, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.ListCompressed(6, 0, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.ListCompressed(6, 2, -1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.ListCompressed(6, 2, 0)).Should().Throw<InvalidOperationException>().WithMessage("*classic table*");

        FluentActions.Invoking(() => writer.WriteObject(new PdfObjectId(4), PdfInteger.Create(1))).Should().Throw<InvalidOperationException>("declared under generation 1");
        FluentActions.Invoking(() => writer.WriteObject(new PdfObjectId(5), PdfInteger.Create(1))).Should().Throw<InvalidOperationException>("listed where the file holds it").WithMessage("*not declared or reserved*");
        FluentActions.Invoking(() => writer.WriteObject(new PdfObjectId(7), PdfInteger.Create(1))).Should().Throw<InvalidOperationException>("never declared");
        FluentActions.Invoking(() => writer.FinishRevision(new PdfDictionary(), 0)).Should().Throw<InvalidOperationException>().WithMessage("*Object 4*never written*");

        writer.WriteObject(new PdfObjectId(4, 1), PdfInteger.Create(1));
        FluentActions.Invoking(() => writer.WriteObject(new PdfObjectId(4, 1), PdfInteger.Create(1))).Should().Throw<InvalidOperationException>().WithMessage("*written already*");
        FluentActions.Invoking(() => writer.FinishRevision(new PdfDictionary(), -2)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => writer.Finish(new PdfDictionary())).Should().Throw<InvalidOperationException>().WithMessage("*FinishRevision*");
        writer.FinishRevision(new PdfDictionary(), 0, [1], [1]);
        FluentActions.Invoking(() => writer.Declare(new PdfObjectId(8))).Should().Throw<InvalidOperationException>("the revision is finished");
    }

    [Fact]
    public void A_revisions_size_is_the_least_given_unless_a_number_listed_or_reserved_is_past_it()
    {
        static string Trailer(Action<PdfWriter> act)
        {
            var output = new MemoryStream();
            using var writer = PdfWriter.ForRevision(output, 32, 0, [], crossReferenceStream: false, lineFeedFirst: false, size: 10, firstNumber: 20);
            act(writer);
            writer.FinishRevision(new PdfDictionary(), previous: 0, [1], [1]);
            writer.Commit();
            var text = Encoding.Latin1.GetString(output.ToArray());
            return text[text.IndexOf("trailer", StringComparison.Ordinal)..];
        }

        Trailer(writer => writer.ListFree(4, 0, 1)).Should().Contain("/Size 10", "the numbers between 10 and 20 stay undefined");
        Trailer(writer => writer.ListFree(12, 0, 1)).Should().Contain("/Size 13");
        Trailer(writer => writer.WriteObject(writer.Reserve(), PdfInteger.Create(1))).Should().Contain("/Size 21");
    }

    [Fact]
    public void A_revision_gives_numbers_up_to_the_largest_and_no_further()
    {
        using var writer = PdfWriter.ForRevision(new MemoryStream(), 32, 0, [], crossReferenceStream: false, lineFeedFirst: false, size: int.MaxValue, firstNumber: int.MaxValue);

        writer.Reserve().Should().Be(new PdfObjectId(int.MaxValue));
        FluentActions.Invoking(writer.Reserve).Should().Throw<InvalidOperationException>().WithMessage("*Every object number is taken*");
        FluentActions.Invoking(() => PdfWriter.ForRevision(new MemoryStream(), 32, 0, [], false, false, size: 0, firstNumber: 1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfWriter.ForRevision(new MemoryStream(), 32, 0, [], false, false, size: 5, firstNumber: 4)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void The_output_patches_only_what_it_holds()
    {
        using var output = new PdfOutputBuffer(new MemoryStream(), hash: false, held: true);
        output.Write("abcdef"u8);

        output.Patch(2, "XY"u8);
        FluentActions.Invoking(() => output.Patch(-1, "a"u8)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => output.Patch(5, "ab"u8)).Should().Throw<ArgumentOutOfRangeException>();
        output.Patch(4, "ef"u8);
        output.Flush();
        FluentActions.Invoking(() => output.Patch(0, "a"u8)).Should().Throw<ArgumentOutOfRangeException>("the bytes were given to the stream");
        FluentActions.Invoking(() => output.Patch(5, "f"u8)).Should().Throw<ArgumentOutOfRangeException>("the last byte given to the stream is no longer held").WithParameterName("position");
        output.Held.Should().BeTrue();
    }
}
