using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A document saved as a full rewrite (M03, slice 3): what it keeps, what it drops and reports, what it refuses, the
/// identifier it writes, and a save to a path through a temporary file.
/// </summary>
public sealed class SaveTests
{
    private static readonly PdfName Note = PdfName.Get("Note");

    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName Next = PdfName.Get("Next");

    [Fact]
    public void The_result_says_what_was_written()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.BytesWritten.Should().Be(output.Length);
        result.Version.Should().Be(PdfVersion.Pdf17);
        result.Mode.Should().Be(PdfSaveMode.FullRewrite);
        result.ObjectsWritten.Should().Be(3);
        result.Diagnostics.Should().BeEmpty();
        Text(output).Should().StartWith("%PDF-1.7\n");
    }

    [Fact]
    public void A_save_the_guard_cuts_is_refused_at_the_read_before_null_is_written_in_place_of_the_object()
    {
        // Objects 20 to 27, of 50 KB each, which the catalog names, lie in turn in object streams 10 and 11: reading 24
        // decodes stream 11 again past a guard of one pass. Refused there, the save writes nothing in its place, though the
        // objects after it would carry what it wrote past the output's buffer.
        var text = new string('x', 50_000);
        var file = Alternating([.. Enumerable.Range(20, 8).Select(number => (number, $"({text})"))], Catalog("/X [20 0 R 21 0 R 22 0 R 23 0 R 24 0 R 25 0 R 26 0 R 27 0 R]"), "/Root 1 0 R");
        using var document = new PdfReader(OnePass()).Open(file);
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output)).Should().Throw<PdfLimitExceededException>();

        Text(output).Should().NotContain("null");
    }

    [Fact]
    public void A_save_whose_trailer_identifier_the_guard_cuts_is_refused_and_one_within_it_keeps_the_identifier()
    {
        // Objects 20 to 23, which the catalog names, lie in turn in object streams 10 and 11: reading them decodes each stream
        // once again, which a guard of one pass allows. The trailer's /ID, object 28, is read after them, in stream 11 again:
        // past the guard, it would read as null, and the save write an identifier of its own in place of the file's.
        (int, string)[] members = [(20, "(a)"), (21, "(b)"), (22, "(c)"), (23, "(d)"), (28, "[<0102> <0304>]")];
        var file = Alternating(members, Catalog("/X [20 0 R 21 0 R 22 0 R 23 0 R]"), "/Root 1 0 R /ID 28 0 R");

        using (var document = new PdfReader(OnePass()).Open(file))
        {
            FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfLimitExceededException>()
                .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
        }

        using var whole = new PdfReader().Open(file);
        Text(Save(whole)).Should().Contain("/ID [<0102> <");
    }

    [Fact]
    public void A_save_the_guard_cuts_where_it_looks_for_a_linearization_dictionary_is_refused_there_reading_nothing_more()
    {
        // The catalog 20 and objects 21 to 24 lie in turn in object streams 10 and 11, which reading them decodes again as far
        // as a guard of one pass allows. Object 1, which nothing names and which lies first in the file, is read last, for
        // whether the file was linearized: its /Length, object 45, lies in stream 10 again, past the guard. Refused there, the
        // save reads nothing more — not the trailer's /ID, whose reference names object 100 under another generation.
        (int, string)[] members = [(20, "<< /Type /Catalog /Pages 2 0 R /X [21 0 R 22 0 R 23 0 R 24 0 R] >>"), (21, "(b)"), (22, "(c)"), (23, "(d)"), (24, "(e)"), (45, "3")];
        var file = Alternating(members, "<< /Length 45 0 R >>\nstream\nabc\nendstream", "/Root 20 0 R /ID [100 1 R <0304>]", regular: 1);
        using var document = new PdfReader(OnePass()).Open(file);

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);

        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch);
    }

    [Fact]
    public void A_signed_document_whose_field_walk_the_guard_cuts_is_refused_for_the_cut()
    {
        // The signature field 20 and the fields 21 to 24 lie in turn in object streams 10 and 11: the walk of the fields
        // decodes stream 11 again past a guard of one pass at 24. The signature it found does not decide: what it did not read
        // is not what the file holds.
        (int, string)[] members = [(20, "<< /FT /Sig /V << /ByteRange [0 1 2 3] >> >>"), (21, "<< /T (b) >>"), (22, "<< /T (c) >>"), (23, "<< /T (d) >>"), (24, "<< /T (e) >>")];
        var file = Alternating(members, Catalog("/AcroForm << /Fields [20 0 R 21 0 R 22 0 R 23 0 R 24 0 R] >>"), "/Root 1 0 R");
        using var document = new PdfReader(OnePass()).Open(file);

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
    }

    [Fact]
    public void A_save_whose_catalog_the_guard_cuts_is_refused_for_the_cut_not_as_a_document_without_one()
    {
        // The trailer's /Root names 20, a reference to 21, and so on to 27, the catalog, in turn in object streams 10 and 11,
        // which reading the chain decodes again past a guard of one pass. Opening read it outside any walk; the seventy
        // objects read after it let it go from a cache of sixty-four.
        var members = Enumerable.Range(20, 8).Select(number => (number, number < 27 ? $"{number + 1} 0 R" : "<< /Type /Catalog /Pages 2 0 R >>")).ToArray();
        var file = Alternating(members, "<< >>", "/Root 20 0 R", regular: 70);
        using var document = new PdfReader(OnePass() with { ObjectCacheCapacity = 64 }).Open(file);
        document.Catalog.Should().NotBeNull();

        for (var number = 100; number < 170; number++)
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
    }

    [Fact]
    public void A_signed_document_is_refused_unless_invalidating_its_signatures_is_allowed()
    {
        var bytes = Minimal("/AcroForm << /Fields [4 0 R] >>")
            .WithObject(4, "<< /FT /Sig /T (Signature1) /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output)).Should().Throw<PdfSignatureInvalidationException>()
            .WithMessage("The document holds a signature, the signature field 4 0 R, which a full rewrite invalidates by rewriting the bytes it covers: save it with PdfSaveMode.Incremental, which keeps them where the permissions they declare allow the change, or set PdfSignaturePolicy.AllowInvalidatingSignatures*");
        output.Length.Should().Be(0, "nothing is written before the refusal");

        var result = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        var loss = result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated).Subject;
        loss.Severity.Should().Be(PdfDiagnosticSeverity.ConformanceLoss);
        loss.Message.Should().Be("The full rewrite invalidated the signature field 4 0 R, as PdfSignaturePolicy.AllowInvalidatingSignatures allowed.");
    }

    [Fact]
    public void A_signature_over_three_ranges_is_refused_as_one_over_two_is()
    {
        // ISO 32000-1, Table 252, gives /ByteRange as an array of pairs: a signature over three ranges signs bytes a full
        // rewrite moves, as one over two does (ADR 60, amended for #667).
        var bytes = Minimal("/AcroForm << /Fields [4 0 R] >>")
            .WithObject(4, "<< /FT /Sig /T (Signature1) /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 10 20 30 60 5] /Contents <00> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output)).Should().Throw<PdfSignatureInvalidationException>()
            .WithMessage("The document holds a signature, the signature field 4 0 R,*");
        output.Length.Should().Be(0);
    }

    [Fact]
    public void Each_signature_a_rewrite_invalidates_is_reported_where_it_stands()
    {
        var bytes = Minimal("/AcroForm << /Fields [4 0 R << /FT /Sig /V << /ByteRange [0 1 2 3] >> >>] >> /Perms << /DocMDP 5 0 R /UR3 6 0 R >>")
            .WithObject(4, "<< /FT /Sig /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] >>")
            .WithObject(6, "<< /Type /Sig /ByteRange [0 1 2 3] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("a signature field written direct", "the signature field 4 0 R", "/Perms /UR3");
        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>()
            .WithMessage("The document holds 3 signatures, the first a signature field written direct,*: save it with PdfSaveMode.Incremental, which keeps them where the permissions they declare allow the change, or set *");
        document.Save(new MemoryStream(), new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }).Diagnostics
            .Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated).Should().HaveCount(3);
    }

    [Theory]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2 3] >>", 1)]
    [InlineData("<< /FT /Sig >>", "<< >>", 0)]
    [InlineData("<< /FT /Sig /V (text) >>", "<< >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 /********** /********** /**********] >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2] >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2 3.5] >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1] >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [] >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2 3 4] >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2 3 4 5] >>", 1)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2 3 4 5 6 7] >>", 1)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2 3 4 /Five] >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2 3 4 5 6] >>", 0)]
    [InlineData("<< /FT /Sig /V 5 0 R >>", "<< /Type /Sig /ByteRange 7 >>", 0)]
    [InlineData("<< /FT /Sig /V 9 0 R >>", "<< >>", 0)]
    [InlineData("<< /FT /Tx /V 5 0 R >>", "<< /Type /Sig /ByteRange [0 1 2 3] >>", 0)]
    [InlineData("<< /FT /Sig /Kids [5 0 R] >>", "<< /Parent 4 0 R /V << /Type /Sig /ByteRange [0 1 2 3] >> >>", 1)]
    [InlineData("<< /FT /Sig /Kids [5 0 R] >>", "<< /Parent 4 0 R /FT /Tx /V << /Type /Sig /ByteRange [0 1 2 3] >> >>", 0)]
    [InlineData("<< /Kids [5 0 R] >>", "<< /Kids [4 0 R] /FT /Sig /V << /Type /Sig /ByteRange [0 1 2 3] >> >>", 1)]
    [InlineData("<< /Kids [5 0 R 5 0 R] >>", "<< /FT /Sig /V << /Type /Sig /ByteRange [0 1 2 3] >> >>", 1)]
    [InlineData("<< /FT /Sig /V << /Type /Sig /ByteRange [0 1 2 3] >> /Kids [4 0 R] >>", "<< >>", 1)]
    public void A_signature_is_a_signed_field_of_type_sig_its_own_or_inherited_counted_once(string field, string other, int signatures)
    {
        var bytes = Minimal("/AcroForm << /Fields [4 0 R] >>").WithObject(4, field).WithObject(5, other).BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Count.Should().Be(signatures);
    }

    [Theory]
    [InlineData("/Perms << /DocMDP 5 0 R >>", 1)]
    [InlineData("/Perms << /DocMDP 5 0 R /UR3 6 0 R >>", 2)]
    [InlineData("/Perms << /UR3 << /Type /Sig /ByteRange [0 1 2 3] >> >>", 2)]
    [InlineData("/Perms << /UR3 (text) >>", 1)]
    [InlineData("/Perms 9 0 R", 1)]
    [InlineData("/Perms << /DocMDP 6 0 R /UR3 6 0 R >>", 2)]
    public void A_signature_the_catalogs_perms_names_counts_unless_a_field_holds_it(string perms, int signatures)
    {
        var bytes = Minimal($"/AcroForm << /Fields [4 0 R] >> {perms}")
            .WithObject(4, "<< /FT /Sig /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] >>")
            .WithObject(6, "<< /Type /Sig /ByteRange [0 1 2 3] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Count.Should().Be(signatures);
    }

    [Fact]
    public void A_signature_field_whose_value_its_parent_writes_is_signed_and_its_rewrite_refused()
    {
        // #625: /V is inheritable as /FT is; the kid writes the type, its parent the value.
        var bytes = Minimal("/AcroForm << /Fields [4 0 R] >>")
            .WithObject(4, "<< /V 6 0 R /Kids [5 0 R] >>")
            .WithObject(5, "<< /Parent 4 0 R /FT /Sig >>")
            .WithObject(6, "<< /Type /Sig /ByteRange [0 1 2 3] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 5 0 R");
        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>()
            .WithMessage("The document holds a signature, the signature field 5 0 R,*");
    }

    [Fact]
    public void A_signature_field_inheriting_its_type_is_found_whichever_parent_the_walk_reaches_it_through_first()
    {
        var bytes = Minimal("/AcroForm << /Fields [5 0 R 4 0 R] >>")
            .WithObject(4, "<< /FT /Sig /Kids [5 0 R] >>")
            .WithObject(5, "<< /Parent 4 0 R /Kids [6 0 R] >>")
            .WithObject(6, "<< /Parent 5 0 R /V 7 0 R >>")
            .WithObject(7, "<< /Type /Sig /ByteRange [0 1 2 3] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 6 0 R");
    }

    [Fact]
    public void A_kids_array_entered_first_not_inheriting_sig_is_entered_again_when_reached_inheriting_it()
    {
        // The walk enters 7 through 4 first, not inheriting /Sig, then reaches it through 5, a signature field: 8, which has
        // no type of its own, is a signature field through 5 alone.
        var bytes = Minimal("/AcroForm << /Fields [4 0 R 5 0 R] >>")
            .WithObject(4, "<< /Kids 7 0 R >>")
            .WithObject(5, "<< /FT /Sig /Kids 7 0 R >>")
            .WithObject(7, "[8 0 R]")
            .WithObject(8, "<< /V << /ByteRange [0 1 2 3] >> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 8 0 R");
    }

    [Fact]
    public void A_field_two_signature_fields_name_as_a_kid_is_one_signature_its_value_written_direct()
    {
        var bytes = Minimal("/AcroForm << /Fields [4 0 R 5 0 R] >>")
            .WithObject(4, "<< /FT /Sig /Kids [8 0 R] >>")
            .WithObject(5, "<< /FT /Sig /Kids [8 0 R] >>")
            .WithObject(8, "<< /V << /ByteRange [0 1 2 3] >> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 8 0 R");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_field_or_an_array_of_kids_that_is_neither_named_again_and_again_is_read_once_whatever_the_cache_holds(bool kids)
    {
        // Sixty-five objects of 7 KB, 10 to 74, through a cache of sixty-four objects, each named a hundred times as a field —
        // an array, which is no field — or as a field's kids — a dictionary, which is no array: every read past the first
        // would parse it again.
        // A thousand elements, the last a name: no range of pairs of integers, though each element is looked at.
        var junk = "[" + string.Join(' ', Enumerable.Repeat("1234567", 999)) + " /N]";
        TestPdfBuilder builder;

        if (kids)
        {
            builder = Minimal("/AcroForm << /Fields 4 0 R >>").WithObject(4, $"[{string.Join(' ', Enumerable.Range(100, 6500).Select(number => $"{number} 0 R"))}]");

            for (var k = 0; k < 6500; k++)
            {
                builder.WithObject(100 + k, $"<< /T (f) /Kids {10 + (k % 65)} 0 R >>");
            }
        }
        else
        {
            var references = string.Join(' ', Enumerable.Repeat(string.Join(' ', Enumerable.Range(10, 65).Select(number => $"{number} 0 R")), 100));
            builder = Minimal("/AcroForm << /Fields 4 0 R >>").WithObject(4, $"[{references}]");
        }

        for (var number = 10; number < 75; number++)
        {
            builder.WithObject(number, kids ? $"<< /Junk {junk} >>" : junk);
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(1));
        var before = GC.GetAllocatedBytesForCurrentThread();

        SignatureFinder.Find(document.Catalog).Should().BeEmpty();

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000, "a number found neither a field nor an array is entered for good");
    }

    [Fact]
    public void A_field_with_a_type_of_its_own_reached_again_inheriting_sig_is_not_read_again()
    {
        // Sixty-five fields of 75 KB with a type of their own, through a cache of sixty-four objects, each named by a field
        // that is no signature field — whose kids the walk enters first — and by one that is: reaching them again through
        // the second reads nothing, since a field's own type is what it inherits nothing past.
        var junk = "[" + string.Join(' ', Enumerable.Range(1000, 10_000)) + "]";
        var kids = string.Join(' ', Enumerable.Range(10, 65).Select(number => $"{number} 0 R"));

        var once = Allocated($"<< /Kids [{kids}] >>");
        var twice = Allocated($"<< /FT /Sig /Kids [{kids}] >> << /Kids [{kids}] >>");

        twice.Should().BeLessThan(once + (once / 4), "the fields entered for good through the first are not read through the second");

        long Allocated(string fields)
        {
            var builder = Minimal($"/AcroForm << /Fields [{fields}] >>");

            for (var number = 10; number < 75; number++)
            {
                builder.WithObject(number, $"<< /FT /Tx /Junk {junk} >>");
            }

            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(1));
            var catalog = document.Catalog;
            var before = GC.GetAllocatedBytesForCurrentThread();

            SignatureFinder.Find(catalog).Should().BeEmpty();

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Fact]
    public void A_field_tree_that_holds_itself_through_an_array_of_kids_is_walked_to_its_end()
    {
        using var unsigned = new PdfReader().Open(Minimal("/AcroForm << /Fields 5 0 R >>").WithObject(5, "[<< /T (a) /Kids 5 0 R >>]").BuildClassic(1));
        SignatureFinder.Find(unsigned.Catalog).Should().BeEmpty();
        unsigned.Save(new MemoryStream()).ObjectsWritten.Should().Be(4);

        var signedBytes = Minimal("/AcroForm << /Fields 5 0 R >>").WithObject(5, "[<< /FT /Sig /V << /ByteRange [0 1 2 3] >> /Kids 5 0 R >>]").BuildClassic(1);
        using var signed = new PdfReader().Open(signedBytes);
        SignatureFinder.Find(signed.Catalog).Should().Equal("a signature field written direct");
    }

    [Fact]
    public void Fields_reached_along_every_path_of_a_shared_tree_are_entered_twice_at_most()
    {
        // Thirty levels, each an array of two direct fields whose kids are the next level's array: 2^30 paths to the bottom.
        var builder = Minimal("/AcroForm << /Fields 10 0 R >>");

        for (var level = 0; level < 30; level++)
        {
            builder.WithObject(10 + level, $"[<< /T (a) /Kids {11 + level} 0 R >> << /T (b) /FT /Tx /Kids {11 + level} 0 R >>]");
        }

        builder.WithObject(40, "[<< /FT /Sig /V << /ByteRange [0 1 2 3] >> >>]");
        using var document = new PdfReader().Open(builder.BuildClassic(1));

        SignatureFinder.Find(document.Catalog).Should().Equal("a signature field written direct");
    }

    [Fact]
    public void A_kids_array_every_field_shares_is_entered_twice_at_most()
    {
        const int Fields = 2000;
        var builder = Minimal("/AcroForm << /Fields 4 0 R >>")
            .WithObject(4, $"[{string.Join(' ', Enumerable.Range(10, Fields).Select(number => $"{number} 0 R"))}]");

        for (var number = 10; number < 10 + Fields; number++)
        {
            builder.WithObject(number, "<< /T (f) /FT /Sig /Kids 4 0 R >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        _ = SignatureFinder.Find(document.Catalog);
        var before = GC.GetAllocatedBytesForCurrentThread();

        SignatureFinder.Find(document.Catalog).Should().BeEmpty();

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(2_000_000, "each field's kids are the array entered already, not 2,000 fields pushed again each time");
    }

    [Fact]
    public void A_direct_signed_field_below_a_field_a_cycle_enters_again_is_found()
    {
        // 10 is entered first not inheriting /Sig, then again through 11, which names it as a kid and is a signature field.
        var bytes = Minimal("/AcroForm << /Fields [10 0 R] >>")
            .WithObject(10, "<< /Kids [11 0 R << /Kids [<< /FT /Sig /V << /ByteRange [0 1 2 3] >> >>] >>] >>")
            .WithObject(11, "<< /FT /Sig /Kids [10 0 R] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("a signature field written direct");
    }

    [Fact]
    public void A_field_named_again_and_again_is_read_twice_at_most_whatever_the_cache_holds()
    {
        // Sixty-five fields of 7 KB, each named a hundred times, through a cache of sixty-four objects: every read past the
        // first two of a field would parse it again.
        // A thousand elements, the last a name: no range of pairs of integers, though each element is looked at.
        var junk = "[" + string.Join(' ', Enumerable.Repeat("1234567", 999)) + " /N]";
        var references = string.Join(' ', Enumerable.Repeat(string.Join(' ', Enumerable.Range(10, 65).Select(number => $"{number} 0 R")), 100));
        var builder = Minimal("/AcroForm << /Fields 4 0 R >>").WithObject(4, $"[{references}]");

        for (var number = 10; number < 75; number++)
        {
            builder.WithObject(number, $"<< /T (f) /Junk {junk} >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(1));
        var before = GC.GetAllocatedBytesForCurrentThread();

        SignatureFinder.Find(document.Catalog).Should().BeEmpty();

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000, "a number entered for good is refused before it is read");
    }

    [Fact]
    public void A_reference_to_nothing_named_again_and_again_is_read_once()
    {
        // 10 1 R to 74 1 R name a generation the objects do not carry, each a hundred times, through a cache of sixty-four.
        // A thousand elements, the last a name: no range of pairs of integers, though each element is looked at.
        var junk = "[" + string.Join(' ', Enumerable.Repeat("1234567", 999)) + " /N]";
        var references = string.Join(' ', Enumerable.Repeat(string.Join(' ', Enumerable.Range(10, 65).Select(number => $"{number} 1 R")), 100));
        var builder = Minimal("/X 4 0 R").WithObject(4, $"[{references}]");

        for (var number = 10; number < 75; number++)
        {
            builder.WithObject(number, $"<< /T (f) /Junk {junk} >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(1));
        var before = GC.GetAllocatedBytesForCurrentThread();

        var result = document.Save(Stream.Null);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000, "an identifier found to name nothing is not read again");
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteDanglingReference)
            .Which.Message.Should().StartWith("6500 references name an object");
    }

    [Theory]
    [InlineData("/FT {0}")]
    [InlineData("/FT /Sig /V {0}")]
    [InlineData("/FT /Sig /V << /ByteRange {0} >>")]
    [InlineData("/FT /Sig /V << /ByteRange [{0} 1 2 3] >>")]
    public void A_leaf_fields_name_again_and_again_is_read_once_whatever_the_cache_holds(string entries)
    {
        // Sixty-five leaves of 7 KB, objects 10 to 74, each named by a hundred fields, through a cache of sixty-four objects:
        // every read of a leaf past its first would parse it again. None is what the field needs, so no field is signed.
        // A thousand elements, the last a name: no range of pairs of integers, though each element is looked at.
        var junk = "[" + string.Join(' ', Enumerable.Repeat("1234567", 999)) + " /N]";
        var fields = string.Join(' ', Enumerable.Range(100, 6500).Select(number => $"{number} 0 R"));
        var builder = Minimal("/AcroForm << /Fields 4 0 R >>").WithObject(4, $"[{fields}]");

        for (var number = 10; number < 75; number++)
        {
            builder.WithObject(number, junk);
        }

        for (var k = 0; k < 6500; k++)
        {
            builder.WithObject(100 + k, $"<< /T (f) {string.Format(CultureInfo.InvariantCulture, entries, $"{10 + (k % 65)} 0 R")} >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(1));
        var before = GC.GetAllocatedBytesForCurrentThread();

        SignatureFinder.Find(document.Catalog).Should().BeEmpty();

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000, "what a leaf gave is kept by its number");
    }

    [Fact]
    public void A_signature_value_two_fields_share_is_one_signature()
    {
        var bytes = Minimal("/AcroForm << /Fields [4 0 R 6 0 R] >>")
            .WithObject(4, "<< /FT /Sig /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] >>")
            .WithObject(6, "<< /FT /Sig /V 5 0 R >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 4 0 R");
    }

    [Fact]
    public void A_signature_whose_entries_are_references_is_found_however_many_fields_share_them()
    {
        // Fields 4 and 9 share their /FT, object 6, and the integer 8 their ranges hold; field 11 shares field 4's value.
        var bytes = Minimal("/AcroForm << /Fields [4 0 R 9 0 R 11 0 R] >>")
            .WithObject(4, "<< /FT 6 0 R /V 5 0 R >>")
            .WithObject(5, "<< /ByteRange 7 0 R >>")
            .WithObject(6, "/Sig")
            .WithObject(7, "[8 0 R 1 2 3]")
            .WithObject(8, "0")
            .WithObject(9, "<< /FT 6 0 R /V 10 0 R >>")
            .WithObject(10, "<< /ByteRange [8 0 R 8 0 R 8 0 R 8 0 R] >>")
            .WithObject(11, "<< /FT 6 0 R /V 5 0 R >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 4 0 R", "the signature field 9 0 R");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_save_that_would_decode_object_streams_again_past_the_guard_is_refused_and_one_within_it_is_written(bool throwOnLimit)
    {
        // Eight pages, objects 20 to 27, lie in turn in object streams 10 and 11, of 17 MB each, which the reader cannot keep
        // together: each page the save reads decodes a stream again. Decoding them again once at most, it would read pages 24
        // and 26 as null, which the file written cannot hold: the save is refused — under ThrowOnLimit, by the reader's own
        // exception —, and the pages read whole after it. Within the default guard, the save writes all eight.
        var file = HostileInputTests.AlternatingPages(8, 17 * 1024 * 1024, "<< /Type /Page /Parent 2 0 R >>");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 }, ThrowOnLimit = throwOnLimit };

        using (var document = new PdfReader(options).Open(file))
        {
            var output = new MemoryStream();
            var refusal = FluentActions.Invoking(() => document.Save(output)).Should().Throw<PdfLimitExceededException>().Which;

            refusal.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
            refusal.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectStreamDecodePasses));
            refusal.Message.Should().StartWith("The save decoded again the object streams the reader let go as much as what its first decodings of them weighed")
                .And.EndWith("Raise PdfReaderLimits.MaxObjectStreamDecodePasses to read past it.");

            for (var number = 20; number < 28; number++)
            {
                document.Reader.IsCutAtLimit(number).Should().BeFalse();
                document.GetObject(new PdfObjectId(number)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
            }
        }

        using (var document = new PdfReader().Open(file))
        {
            var output = new MemoryStream();
            document.Save(output).ObjectsWritten.Should().Be(12, "ten objects, the object stream Auto gathers them in after a cross-reference stream, and that stream");

            using var saved = new PdfReader().Open(output.ToArray());
            PageTreeWalk.Run(saved).PageCount.Should().Be(8);
        }
    }

    [Fact]
    public void A_stream_the_file_holds_direct_is_written_once_for_each_place_it_stands()
    {
        // Object 4 holds a stream as a direct value, which only an invalid file writes, and the caller places it twice. A
        // direct value has no identity: the rewrite writes it as an object of its own in each place, keeping nothing of it.
        var bytes = Minimal("/S 4 0 R").WithObject(4, "<< /Direct <</Length 3>>stream\nabc\nendstream >>").BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var direct = document.GetObject(new PdfObjectId(4, 0)).AsDictionary()!.GetRaw(PdfName.Get("Direct"))!;
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Twice"), new PdfArray([direct, direct]));
        document.SetObject(new PdfObjectId(1, 0), catalog);
        var output = new MemoryStream();

        var result = document.Save(output);

        direct.Should().BeOfType<PdfStream>();
        result.ObjectsWritten.Should().Be(7, "the catalog, the tree, the page, object 4 and its stream, and the stream twice again");
        Text(output).Should().MatchRegex(@"/Twice \[(\d+) 0 R (?!\1 )\d+ 0 R\]");
    }

    [Theory]
    [InlineData("/Root", "<</Type /Catalog /Pages 2 0 R /Length 0>>stream\n\nendstream")]
    [InlineData("/Info", "<</Title (T) /Length 0>>stream\n\nendstream")]
    public void A_stream_the_trailer_holds_direct_is_written_as_an_object_of_its_own(string key, string stream)
    {
        // Only an invalid file writes a stream in its trailer; the rewrite writes it as it writes a direct dictionary there.
        var text = Encoding.Latin1.GetString(Minimal().BuildClassic(1));
        text = key == "/Root" ? text.Replace("/Root 1 0 R", $"/Root {stream}", StringComparison.Ordinal) : text.Replace("/Root 1 0 R", $"/Root 1 0 R /Info {stream}", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        document.Trailer.GetRaw(PdfName.Get(key[1..])).Should().BeOfType<PdfStream>();
        var output = new MemoryStream();

        _ = document.Save(output);

        using var saved = new PdfReader().Open(output.ToArray());
        saved.Trailer.GetRaw(PdfName.Get(key[1..])).Should().BeOfType<PdfReference>()
            .Which.Resolve().Should().BeOfType<PdfStream>();
        saved.Catalog!.GetName(PdfName.Type).Should().Be(PdfName.Get("Catalog"));
    }

    [Fact]
    public void A_document_with_no_catalog_is_refused_before_the_first_byte()
    {
        // The trailer's /Root names a string, which the reader opens all the same, as a file cut before its catalog; and a
        // sound document whose catalog the caller removed.
        using var stringRoot = new PdfReader().Open(new TestPdfBuilder().WithObject(1, "(no catalog)").BuildClassic(1));
        using var removed = new PdfReader().Open(Minimal().BuildClassic(1));
        removed.RemoveObject(new PdfObjectId(1, 0));

        foreach (var document in (PdfDocument[])[stringRoot, removed])
        {
            var output = new MemoryStream();
            FluentActions.Invoking(() => document.Save(output)).Should().Throw<PdfWriteException>()
                .WithMessage("The document has no catalog*a file written without one is no PDF a reader opens.");
            output.Length.Should().Be(0, "nothing is written before the refusal");
        }
    }

    [Fact]
    public void The_signatures_refused_are_the_files_whatever_the_change_set_holds()
    {
        var bytes = Minimal("/AcroForm << /Fields [4 0 R] >>")
            .WithObject(4, "<< /FT /Sig /T (Signature1) /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >>")
            .BuildClassic(1);
        using var signed = new PdfReader().Open(bytes);
        var catalog = signed.Catalog!.Clone();
        _ = catalog.Remove(PdfName.Get("AcroForm"));
        signed.SetObject(new PdfObjectId(1, 0), catalog);

        FluentActions.Invoking(() => signed.Save(new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>(
            "the file is signed, whatever an edit took out of its form");

        using var unsigned = new PdfReader().Open(Minimal().BuildClassic(1));
        var form = new PdfDictionary();
        var field = new PdfDictionary();
        var value = new PdfDictionary();
        value.Set(PdfName.Get("ByteRange"), new PdfArray([PdfInteger.Create(0), PdfInteger.Create(1), PdfInteger.Create(2), PdfInteger.Create(3)]));
        field.Set(PdfName.Get("FT"), PdfName.Get("Sig"));
        field.Set(PdfName.Get("V"), value);
        form.Set(PdfName.Get("Fields"), new PdfArray([unsigned.AddObject(field)]));
        var edited = unsigned.Catalog!.Clone();
        edited.Set(PdfName.Get("AcroForm"), form);
        unsigned.SetObject(new PdfObjectId(1, 0), edited);

        unsigned.Save(new MemoryStream()).Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated,
            "a value of the caller's signs none of the file's bytes");
    }

    [Fact]
    public void A_reference_from_another_document_is_refused_and_one_with_no_source_names_nothing()
    {
        using var document = new PdfReader().Open(Minimal("/Mine 5 0 R").WithObject(5, "(from A)").BuildClassic(1));
        using var other = new PdfReader().Open(Minimal("/Mine 5 0 R").WithObject(5, "(from B)").BuildClassic(1));
        var copied = new PdfDictionary();
        copied.Set(PdfName.Get("Text"), other.Catalog!.GetRaw(PdfName.Get("Mine"))!);
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Copied"), document.AddObject(copied));
        document.SetObject(new PdfObjectId(1, 0), catalog);

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfWriteException>()
            .WithMessage("The reference 5 0 R resolves through another source than the document saved*");

        copied.Set(PdfName.Get("Text"), new PdfReference(new PdfObjectId(5, 0)));
        var output = new MemoryStream();
        var result = document.Save(output);

        using var saved = new PdfReader().Open(output.ToArray());
        saved.Catalog!.GetDictionary(PdfName.Get("Copied"))!.ContainsKey(PdfName.Get("Text")).Should().BeFalse("a reference with no source reads as null");
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteDanglingReference)
            .Which.Message.Should().Contain("the first 5 0 R");
    }

    [Fact]
    public void A_stream_of_the_callers_that_holds_itself_is_written_once_and_refers_to_itself()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1));
        var dictionary = new PdfDictionary();
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(new byte[] { 1, 2, 3 }));
        dictionary.Set(Next, stream);
        var shared = new PdfArray([stream, stream]);
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Streams"), shared);
        document.SetObject(new PdfObjectId(1, 0), catalog);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.ObjectsWritten.Should().Be(4, "the stream met three times is one object");
        Text(output).Should().MatchRegex(@"/Streams \[(\d+) 0 R \1 0 R\]").And.MatchRegex(@"(\d+) 0 obj\n<</Next \1 0 R /Length 3>>");
    }

    [Fact]
    public void An_object_of_the_callers_that_held_a_streams_length_is_not_counted_dropped()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1));
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Length, document.AddObject(PdfInteger.Create(3)));
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("S"), document.AddObject(new PdfStream(dictionary, PdfStreamData.FromMemory(new byte[] { 1, 2, 3 }))));
        document.SetObject(new PdfObjectId(1, 0), catalog);

        document.Save(new MemoryStream()).Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped);
    }

    [Theory]
    [InlineData("6 0 R 7 0 R")]
    [InlineData("7 0 R 6 0 R")]
    public void A_field_a_text_field_and_a_signature_field_both_name_is_a_signature_whichever_is_met_first(string parents)
    {
        var bytes = Minimal($"/AcroForm << /Fields [{parents}] >>")
            .WithObject(6, "<< /FT /Tx /Kids [8 0 R] >>")
            .WithObject(7, "<< /FT /Sig /Kids [8 0 R] >>")
            .WithObject(8, "<< /V << /ByteRange [0 1 2 3] >> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 8 0 R");
    }

    [Fact]
    public void A_signing_tools_placeholder_signs_nothing_and_its_document_saves()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("vendor/node-signpdf/pdfkit-node-signpdf-unsigned-placeholder.pdf"));

        SignatureFinder.Find(document.Catalog).Count.Should().Be(0);
        document.Save(new MemoryStream()).Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
    }

    [Fact]
    public void An_unsigned_document_and_no_catalog_hold_no_signature()
    {
        using var document = new PdfReader().Open(Minimal("/AcroForm << /Fields 7 >>").BuildClassic(1));

        SignatureFinder.Find(document.Catalog).Count.Should().Be(0);
        SignatureFinder.Find(null).Count.Should().Be(0);
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));
        document.IsEncrypted.Should().BeTrue();

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void References_to_nothing_are_left_out_of_dictionaries_name_one_null_object_elsewhere_and_are_reported()
    {
        var bytes = Minimal("/Missing 9 0 R /Listed [9 0 R 3 0 R] /Value 4 0 R")
            .WithObject(4, "9 0 R")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        var result = document.Save(output);

        var text = Text(output);
        // In an array and as an object's value, a reference to an object whose value is null, one for each object named.
        text.Should().NotContain("/Missing");
        var nothing = Regex.Match(text, @"/Listed \[(\d+) 0 R \d+ 0 R\]");
        nothing.Success.Should().BeTrue(text);
        text.Should().Contain($"\n{nothing.Groups[1].Value} 0 obj\nnull\nendobj");
        Regex.Count(text, "obj\nnull\nendobj").Should().Be(1, "one object stands for every reference to the one missing object, 9 0 R");
        text.Should().NotContain("[null");
        var dangling = result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteDanglingReference).Subject;
        dangling.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        dangling.Message.Should().StartWith("3 references name an object the document does not hold").And.Contain("the first 9 0 R");

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Diagnostics.Should().BeEmpty();
        PdfGraphComparer.Compare(document, rewritten).Should().BeNull();
    }

    [Fact]
    public void One_reference_to_nothing_is_reported_in_the_singular()
    {
        using var document = new PdfReader().Open(Minimal("/Missing 9 0 R").BuildClassic(1));

        document.Save(new MemoryStream()).Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteDanglingReference)
            .Which.Message.Should().StartWith("1 reference names an object");
    }

    [Fact]
    public void What_was_read_before_a_save_changes_nothing_it_writes()
    {
        // 4 1 R names a generation object 4, read, does not carry: only reading it tells the reader so.
        var bytes = Minimal("/A 4 1 R /B 4 0 R /C [4 1 R]").WithObject(4, "(four)").BuildClassic(1);
        using var first = new PdfReader().Open(bytes);
        using var read = new PdfReader().Open(bytes);

        foreach (var number in read.ObjectNumbers)
        {
            _ = read.GetObject(number);
        }

        var once = Save(first).ToArray();
        var twice = Save(first).ToArray();
        var afterReading = Save(read).ToArray();

        twice.Should().Equal(once, "a second save of one document writes the bytes the first wrote");
        afterReading.Should().Equal(once, "a save after every object was read writes the bytes a save of a fresh document writes");
        var text = Encoding.Latin1.GetString(once);
        text.Should().NotContain("/A ").And.MatchRegex(@"/C \[\d+ 0 R\]").And.MatchRegex(@"/B \d+ 0 R");
    }

    [Theory]
    [InlineData("<< /Type /Catalog >>", PdfSaveMode.FullRewrite)]
    [InlineData("<< /Type /Catalog /Pages 9 0 R >>", PdfSaveMode.FullRewrite)]
    [InlineData("<< /Type /Catalog /Pages [2 0 R] >>", PdfSaveMode.FullRewrite)]
    [InlineData("<< /Type /Catalog /Pages 9 0 R >>", PdfSaveMode.Incremental)]
    public void A_save_of_a_document_whose_catalog_names_no_page_tree_says_the_file_written_has_no_page(string catalog, PdfSaveMode mode)
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, catalog)
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Mode = mode });

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WritePagesLost)
            .Which.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_save_of_a_document_with_a_page_tree_says_nothing_of_its_pages(PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1));

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Mode = mode });

        result.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WritePagesLost);
    }

    [Fact]
    public void Objects_nothing_refers_to_are_left_out_and_reported()
    {
        var bytes = Minimal().WithObject(4, "<< /Orphan true >>").WithObject(5, "(orphan)").BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var result = document.Save(new MemoryStream());

        result.ObjectsWritten.Should().Be(3);
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped)
            .Which.Message.Should().StartWith("2 objects, which nothing written refers to, were left out.");

        using var single = new PdfReader().Open(Minimal().WithObject(4, "1").BuildClassic(1));
        single.Save(new MemoryStream()).Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped)
            .Which.Message.Should().StartWith("1 object, which nothing written refers to, was left out.");
    }

    [Fact]
    public void Objects_in_a_cross_reference_stream_and_object_streams_are_counted_dropped_without_those_streams()
    {
        var bytes = Minimal().WithObject(4, "(orphan)").BuildWithXRefStream(1, compressedObjects: [2, 3, 4]);
        using var document = new PdfReader().Open(bytes);

        document.Save(new MemoryStream()).Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped)
            .Which.Message.Should().StartWith("1 object,", "the object stream and the cross-reference stream are rebuilt, not dropped");

        var broken = Encoding.Latin1.GetBytes(Regex.Replace(Encoding.Latin1.GetString(bytes), @"startxref\s+\d+", "startxref\n1"));
        using var rebuilt = new PdfReader().Open(broken);
        rebuilt.WasRepaired.Should().BeTrue("the index is rebuilt from a scan, which finds the cross-reference stream");
        rebuilt.Save(new MemoryStream()).Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped)
            .Which.Message.Should().StartWith("1 object,");
    }

    [Fact]
    public void Objects_are_numbered_from_the_catalog_then_the_information_dictionary_in_the_order_met()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(5, "<< /Title (T) /Author 10 0 R >>")
            .WithObject(6, "<< /Type /Page /Parent 7 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(7, "<< /Type /Pages /Kids [6 0 R] /Count 1 >>")
            .WithObject(8, "(extra)")
            .WithObject(9, "<< /Type /Catalog /Pages 7 0 R /Extra 8 0 R >>")
            .WithObject(10, "(author)")
            .BuildClassic(9, trailerEntries: "/Info 5 0 R");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        document.Save(output);

        var text = Text(output);
        text.Should().Contain("/Root 1 0 R").And.Contain("/Info 2 0 R");
        text.Should().MatchRegex(@"1 0 obj\s*<< ?/Type /Catalog /Pages 3 0 R /Extra 4 0 R ?>>", "the catalog first, its references reserved in the order met");
        text.Should().MatchRegex(@"2 0 obj\s*<< ?/Title \(T\) /Author 5 0 R ?>>", "then the information dictionary");
        text.Should().MatchRegex(@"3 0 obj\s*<< ?/Type /Pages /Kids \[6 0 R\] /Count 1 ?>>");
        text.Should().MatchRegex(@"4 0 obj\s*\(extra\)").And.MatchRegex(@"5 0 obj\s*\(author\)").And.MatchRegex(@"6 0 obj\s*<< ?/Type /Page /Parent 3 0 R");
        using var rewritten = new PdfReader().Open(output.ToArray());
        PdfGraphComparer.Compare(document, rewritten).Should().BeNull();
    }

    [Fact]
    public void An_object_that_held_a_streams_length_is_written_direct_and_not_counted_dropped()
    {
        var bytes = Minimal("/Extra 4 0 R").WithObject(4, "<< /Length 5 0 R >>\nstream\nabc\nendstream").WithObject(5, "3").BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        document.Save(output).Diagnostics.Contains(PdfDiagnosticCode.WriteUnreferencedDropped).Should().BeFalse("the length is written, direct");

        Text(output).Should().Contain("/Length 3");
        using var orphan = new PdfReader().Open(Minimal("/Extra 4 0 R").WithObject(4, "<< /Length 5 0 R >>\nstream\nabc\nendstream").WithObject(5, "3").WithObject(6, "(orphan)").BuildClassic(1));
        orphan.Save(new MemoryStream()).Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped)
            .Which.Message.Should().StartWith("1 object,");
    }

    [Fact]
    public void A_nesting_bound_of_one_still_writes_the_trailers_identifier()
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxNestingDepth = 1 } }).Open(Minimal().BuildClassic(1));
        var output = new MemoryStream();

        document.Save(output);

        Text(output).Should().Contain("/ID [<");
    }

    [Fact]
    public void A_save_writes_containers_as_deep_as_the_readers_bound_and_refuses_one_deeper()
    {
        var limits = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxNestingDepth = 3 } };
        using var document = new PdfReader(limits).Open(Minimal("/Deep 4 0 R").WithObject(4, "1").BuildClassic(1));

        document.SetObject(new PdfObjectId(4, 0), Nested(3));
        Text(Save(document)).Should().Contain("[[[]]]", "an array inside two others is within a bound of three");

        document.SetObject(new PdfObjectId(4, 0), Nested(4));
        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfWriteException>(
            "an array inside three others is past the bound of three the reader read under");

        static PdfArray Nested(int levels)
        {
            var array = new PdfArray();
            for (var i = 1; i < levels; i++)
            {
                array = new PdfArray([array]);
            }

            return array;
        }
    }

    [Fact]
    public void A_save_decides_every_reference_on_the_index_a_later_load_would_rebuild()
    {
        // Object 5 is in the file but not in its table, and object 4's entry places it where it is not, far from where it
        // is: a load of 4 rebuilds the index, and the rebuild finds 5. The catalog names 5 before 4, so a save that met
        // them on the table as read would leave /A out as a reference to nothing; one that settles the index first writes it.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /A 5 0 R /N 4 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Padding ({new string('x', 1024)}) >>")
            .WithObject(4, "(four)")
            .WithObject(5, "(five)")
            .BuildClassic(1);
        var text = Encoding.Latin1.GetString(bytes);
        var table = text.IndexOf("xref\n", StringComparison.Ordinal);
        var rows = text[table..].Split('\n');
        // Rows 3 to 7 are the entries of objects 1 to 5: 4's takes 1's offset, and 5's is cut from a table one shorter.
        rows[1] = "0 5";
        rows[6] = rows[3];
        rows[7] = null!;
        text = text[..table] + string.Join('\n', rows.Where(row => row is not null)).Replace("/Size 6", "/Size 5", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        document.WasRepaired.Should().BeFalse("nothing read yet has asked the index for object 4");

        var output = Save(document);

        using var saved = new PdfReader().Open(output.ToArray());
        TextOf(saved.Catalog!.Get(PdfName.Get("A"))).Should().Be("five");
        TextOf(saved.Catalog.Get(PdfName.Get("N"))).Should().Be("four");
    }

    [Fact]
    public void A_linearized_document_is_written_unlinearized_and_reported()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(4, "<< /Linearized 1 /L 1000 /O 3 /E 500 /N 1 /T 900 /H [100 50] >>")
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteLinearizationDropped)
            .Which.Message.Should().Contain("object 4");
        Text(output).Should().NotContain("/Linearized");
        document.Save(new MemoryStream()).Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped);

        var plainBytes = new TestPdfBuilder()
            .WithObject(4, "<< /NotLinearized 1 /L 1000 >>")
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildClassic(1);
        using var plain = new PdfReader().Open(plainBytes);
        plain.Save(new MemoryStream()).Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteLinearizationDropped);
    }

    [Theory]
    [InlineData("1.4", "1.7", true)]
    [InlineData("1.7", "1.7", false)]
    [InlineData("2.0", "2.0", false)]
    [InlineData("1.x", "1.7", false)]
    [InlineData("-.4", "1.7", false)]
    [InlineData("1.+", "1.7", false)]
    [InlineData("1.45", "1.7", false)]
    [InlineData("1_4", "1.7", false)]
    public void A_catalog_version_lower_than_the_header_written_is_removed_and_reported(string catalogVersion, string header, bool dropped)
    {
        using var document = new PdfReader().Open(Minimal($"/Version /{catalogVersion}").BuildClassic(1));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Version.Should().Be(PdfVersion.Create(header));
        Text(output).Should().StartWith($"%PDF-{header}\n");
        Text(output).Contains($"/Version /{catalogVersion}", StringComparison.Ordinal).Should().Be(!dropped);
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteCatalogVersionDropped).Should().Be(dropped);

        using var rewritten = new PdfReader().Open(output.ToArray());
        (rewritten.Version?.Value).Should().Be(header);
    }

    [Fact]
    public void The_catalog_version_is_removed_from_the_catalog_and_not_from_the_information_dictionary()
    {
        var bytes = Minimal("/Version /1.4").WithObject(4, "<< /Title (T) /Version /1.4 >>").BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        document.Save(output).Diagnostics.Contains(PdfDiagnosticCode.WriteCatalogVersionDropped).Should().BeTrue();

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Catalog!.ContainsKey(PdfName.Get("Version")).Should().BeFalse();
        rewritten.Trailer.GetDictionary(PdfName.Info)!.ContainsKey(PdfName.Get("Version")).Should().BeTrue("only the catalog's /Version names a version");
        PdfGraphComparer.Compare(document, rewritten, catalogVersionDropped: true).Should().BeNull();
    }

    [Fact]
    public void A_stream_whose_length_lies_is_written_with_the_data_the_reader_recovered_and_its_true_length()
    {
        var bytes = Minimal("/Extra 4 0 R").WithObject(4, "<< /Length 3 >>\nstream\nabcdefgh\nendstream").BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        document.Save(output);

        document.Diagnostics.Contains(PdfDiagnosticCode.StreamLengthInvalid).Should().BeTrue();
        using var rewritten = new PdfReader().Open(output.ToArray());
        var stream = rewritten.Catalog.Get(PdfName.Get("Extra")).Should().BeOfType<PdfStream>().Subject;
        stream.GetRawBytes().ToArray().Should().Equal("abcdefgh"u8.ToArray());
        rewritten.Diagnostics.Contains(PdfDiagnosticCode.StreamLengthInvalid).Should().BeFalse("the length written is the data's");
        stream.Dictionary.GetInteger(PdfName.Length).Should().Be(8);
    }

    [Fact]
    public void A_stream_longer_than_the_readers_bound_is_copied_whole()
    {
        var data = new string('x', 5000);
        var bytes = Minimal("/Extra 4 0 R").Stream(4, "", data).BuildClassic(1);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxStreamLength = 100 } }).Open(bytes);
        var output = new MemoryStream();

        document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Catalog.Get(PdfName.Get("Extra")).Should().BeOfType<PdfStream>().Which.GetRawBytes().Length.Should().Be(5000, "the bound holds what a read keeps in memory, and a copy keeps one buffer");

        // Data of the caller's gives its bytes a piece at a time too, and nothing past its end.
        var own = PdfStreamData.FromMemory("abc"u8.ToArray());
        var whole = ReadOnlyMemory<byte>.Empty;
        own.ReadPiece(0, new byte[1], ref whole).ToArray().Should().Equal("a"u8.ToArray());
        own.ReadPiece(1, new byte[8], ref whole).ToArray().Should().Equal("bc"u8.ToArray());
        own.ReadPiece(3, new byte[8], ref whole).IsEmpty.Should().BeTrue();
        own.ReadFromSource.Should().BeFalse();
    }

    [Fact]
    public void A_document_whose_header_names_no_version_is_written_as_1_7()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, version: "x"));
        document.Version.Should().BeNull();

        document.Save(new MemoryStream()).Version.Should().Be(PdfVersion.Pdf17);
    }

    [Fact]
    public void A_stream_held_direct_in_a_container_is_written_as_an_object_of_its_own()
    {
        var bytes = Minimal("/Extra 4 0 R")
            .WithObject(4, "[1 << /Length 3 >>\nstream\nabc\nendstream 2]")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        var extra = rewritten.Catalog!.GetArray(PdfName.Get("Extra"))!;
        extra.Count.Should().Be(3);
        extra[1].Should().BeOfType<PdfReference>("the stream is an object of its own, referred to where it stood");
        extra.Resolved(1).Should().BeOfType<PdfStream>().Which.GetRawBytes().ToArray().Should().Equal("abc"u8.ToArray());
        PdfGraphComparer.Compare(document, rewritten).Should().BeNull();
    }

    [Fact]
    public void A_direct_dictionary_in_the_trailer_is_written_as_an_object_of_its_own()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1, trailerEntries: "/Info << /Title (Direct) >>"));
        var output = new MemoryStream();

        document.Save(output);

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Trailer.GetRaw(PdfName.Info).Should().BeOfType<PdfReference>();
        rewritten.Trailer.GetDictionary(PdfName.Info)!.Get(Title).Should().BeOfType<PdfString>().Which.Bytes.ToArray().Should().Equal("Direct"u8.ToArray());
    }

    [Fact]
    public void A_direct_catalog_in_the_trailer_is_written_as_an_object_of_its_own_and_its_lower_version_removed()
    {
        var built = new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildClassic(2, trailerEntries: "/Info << /Title (Direct) >>");

        // The trailer follows the table, so writing the catalog in it in place of its reference moves no object.
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(built).Replace("/Root 2 0 R", "/Root << /Type /Catalog /Pages 2 0 R /Version /1.4 >>", StringComparison.Ordinal));
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();

        document.Save(output).Diagnostics.Contains(PdfDiagnosticCode.WriteCatalogVersionDropped).Should().BeTrue();

        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>();
        rewritten.Catalog!.ContainsKey(PdfName.Version).Should().BeFalse();
        PdfGraphComparer.Compare(document, rewritten, catalogVersionDropped: true).Should().BeNull();
    }

    [Fact]
    public void A_chain_of_a_hundred_thousand_objects_is_written_without_recursion()
    {
        const int Length = 100_000;
        var builder = Minimal("/Chain 4 0 R");

        for (var i = 0; i < Length; i++)
        {
            var number = 4 + i;
            builder.WithObject(number, i == Length - 1 ? "<< /End true >>" : string.Create(CultureInfo.InvariantCulture, $"<< /Next {number + 1} 0 R >>"));
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        var output = new MemoryStream();

        var result = document.Save(output);

        result.ObjectsWritten.Should().Be(Length + 3);
        using var rewritten = new PdfReader().Open(output.ToArray());
        var links = 0;
        var link = rewritten.Catalog!.GetDictionary(PdfName.Get("Chain"));

        while (link?.GetDictionary(Next) is { } next)
        {
            links++;
            link = next;
        }

        links.Should().Be(Length - 1);
        rewritten.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite, false)]
    [InlineData(PdfSaveMode.FullRewrite, true)]
    [InlineData(PdfSaveMode.Incremental, false)]
    [InlineData(PdfSaveMode.Incremental, true)]
    public void A_dictionary_of_a_million_entries_is_written_whole(PdfSaveMode mode, bool built)
    {
        // A million distinct keys, some 11 MB: read from the file, under the 16 MB an object may weigh, or built by the
        // caller. Either is written whole, in either mode, and reads back whole.
        const int Entries = 1_000_000;
        using var keyNames = new ForgottenNames("K", Entries);
        var big = PdfName.Get("Big");
        var keys = new StringBuilder(Entries * 12).Append("<< ");

        for (var i = 0; i < Entries; i++)
        {
            keys.Append(CultureInfo.InvariantCulture, $"/K{i} {i % 10} ");
        }

        using var document = new PdfReader().Open(Minimal(built ? string.Empty : "/Big 4 0 R").WithObject(4, keys.Append(">>").ToString()).BuildClassic(1));

        if (built)
        {
            var dictionary = new PdfDictionary();

            for (var i = 0; i < Entries; i++)
            {
                dictionary.Set(PdfName.Get(keyNames.Name(i)), PdfInteger.Create(i % 10));
            }

            var catalog = document.Catalog!.Clone();
            catalog.Set(big, document.AddObject(dictionary));
            document.SetObject(new PdfObjectId(1), catalog);
        }
        else if (mode == PdfSaveMode.Incremental)
        {
            var edited = ((PdfDictionary)document.GetObject(4)!).Clone();
            edited.Set(PdfName.Get("Edited"), PdfBoolean.True);
            document.SetObject(new PdfObjectId(4), edited);
        }

        var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode });

        result.Mode.Should().Be(mode);
        using var reopened = new PdfReader().Open(output.ToArray());
        reopened.WasRepaired.Should().BeFalse();
        var read = reopened.Catalog!.GetDictionary(big)!;
        read.Count.Should().Be(Entries + (mode == PdfSaveMode.Incremental && !built ? 1 : 0));
        read.GetInteger(PdfName.Get("K999999")).Should().Be(9);
    }

    [Fact]
    public void The_identifier_keeps_the_permanent_element_and_takes_a_new_changing_one()
    {
        using var identified = new PdfReader().Open(Minimal().BuildClassic(1, trailerEntries: "/ID [<0102> <0304>]"));
        Text(Save(identified)).Should().MatchRegex(@"/ID \[<0102> <[0-9A-F]{32}>\]");

        using var bare = new PdfReader().Open(Minimal().BuildClassic(1));
        var match = System.Text.RegularExpressions.Regex.Match(Text(Save(bare)), @"/ID \[<([0-9A-F]{32})> <([0-9A-F]{32})>\]");
        match.Success.Should().BeTrue();
        match.Groups[1].Value.Should().Be(match.Groups[2].Value, "a file with no identifier is given the hash for both");

        using var single = new PdfReader().Open(Minimal().BuildClassic(1, trailerEntries: "/ID [<0102>]"));
        Text(Save(single)).Should().MatchRegex(@"/ID \[<0102> <[0-9A-F]{32}>\]", "an identifier of one element still names the permanent one");

        using var empty = new PdfReader().Open(Minimal().BuildClassic(1, trailerEntries: "/ID [<> <0304>]"));
        Text(Save(empty)).Should().MatchRegex(@"/ID \[<([0-9A-F]{32})> <\1>\]", "an empty first element is no permanent identifier");

        var longFirst = new string('A', 2 * (PdfDocumentId.MaxLength + 1));
        using var longer = new PdfReader().Open(Minimal().BuildClassic(1, trailerEntries: $"/ID [<{longFirst}> <0304>]"));
        Text(Save(longer)).Should().Contain($"/ID [<{longFirst}> <", "a first element past the 255 bytes a caller may give is kept as the file wrote it");

        using var given = new PdfReader().Open(Minimal().BuildClassic(1, trailerEntries: "/ID [<0102> <0304>]"));
        var output = new MemoryStream();
        given.Save(output, new PdfSaveOptions { DocumentId = new PdfDocumentId([0xAA], [0xBB, 0xCC]) });
        Text(output).Should().Contain("/ID [<AA> <BBCC>]");
    }

    [Fact]
    public void A_document_identifier_is_one_to_255_bytes_a_side_copied_and_equal_by_value()
    {
        FluentActions.Invoking(() => new PdfDocumentId([], [1])).Should().Throw<ArgumentException>()
            .WithMessage("An identifier's element is 1 to 255 bytes; this one is 0.*").And.ParamName.Should().Be("permanent");
        FluentActions.Invoking(() => new PdfDocumentId([1], new byte[256])).Should().Throw<ArgumentException>().And.ParamName.Should().Be("changing");
        FluentActions.Invoking(() => new PdfDocumentId(new byte[255], new byte[255])).Should().NotThrow();

        var source = new byte[] { 1, 2 };
        var id = new PdfDocumentId(source, [3]);
        source[0] = 9;
        id.Permanent.ToArray().Should().Equal(1, 2);
        id.Changing.ToArray().Should().Equal(3);
        id.ToString().Should().Be("[<0102> <03>]");

        var same = new PdfDocumentId([1, 2], [3]);
        (id == same).Should().BeTrue();
        (id != same).Should().BeFalse();
        id.Equals((object)same).Should().BeTrue();
        id.GetHashCode().Should().Be(same.GetHashCode());
        (id == new PdfDocumentId([1, 2], [4])).Should().BeFalse();
        (id == new PdfDocumentId([1], [2, 3])).Should().BeFalse();
        id.Equals("[<0102> <03>]").Should().BeFalse();
        id.Equals(null).Should().BeFalse();
        (id == null).Should().BeFalse();
        ((PdfDocumentId?)null == null).Should().BeTrue();
    }

    [Fact]
    public void Save_options_take_only_a_defined_mode()
    {
        PdfSaveOptions.Default.Mode.Should().Be(PdfSaveMode.FullRewrite);
        PdfSaveOptions.Default.Signatures.Should().Be(PdfSignaturePolicy.ProtectSignatures);
        PdfSaveOptions.Default.DocumentId.Should().BeNull();
        new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite }.Mode.Should().Be(PdfSaveMode.FullRewrite);
        FluentActions.Invoking(() => new PdfSaveOptions { Mode = (PdfSaveMode)7 }).Should().Throw<ArgumentOutOfRangeException>().And.ParamName.Should().Be("Mode");
        FluentActions.Invoking(() => new PdfSaveOptions { Signatures = (PdfSignaturePolicy)3 }).Should().Throw<ArgumentOutOfRangeException>().And.ParamName.Should().Be("Signatures");
    }

    [Fact]
    public void Saving_to_a_path_writes_through_a_temporary_file_and_replaces_the_target()
    {
        var directory = Directory.CreateTempSubdirectory("adcodicem-save-");

        try
        {
            var target = Path.Combine(directory.FullName, "out.pdf");
            File.WriteAllText(target, "an older file");
            using var document = new PdfReader().Open(Minimal().BuildClassic(1));

            var result = document.Save(target);

            var expected = Save(document).ToArray();
            File.ReadAllBytes(target).Should().Equal(expected);
            result.BytesWritten.Should().Be(expected.Length);
            directory.GetFiles().Select(file => file.Name).Should().Equal("out.pdf");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_failed_save_to_a_path_leaves_the_target_as_it_was_and_no_temporary_file()
    {
        var directory = Directory.CreateTempSubdirectory("adcodicem-save-");

        try
        {
            var target = Path.Combine(directory.FullName, "out.pdf");
            File.WriteAllText(target, "an older file");
            var bytes = Minimal("/AcroForm << /Fields [4 0 R] >>").WithObject(4, "<< /FT /Sig /V << /Type /Sig /ByteRange [0 1 2 3] >> >>").BuildClassic(1);
            using var document = new PdfReader().Open(bytes);

            FluentActions.Invoking(() => document.Save(target)).Should().Throw<PdfSignatureInvalidationException>();

            File.ReadAllText(target).Should().Be("an older file");
            directory.GetFiles().Select(file => file.Name).Should().Equal("out.pdf");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Saving_over_the_file_the_document_reads_is_refused()
    {
        var directory = Directory.CreateTempSubdirectory("adcodicem-save-");

        try
        {
            var source = Path.Combine(directory.FullName, "in.pdf");
            File.WriteAllBytes(source, Minimal().BuildClassic(1));
            using var document = new PdfReader().Open(source);

            FluentActions.Invoking(() => document.Save(source)).Should().Throw<ArgumentException>()
                .WithMessage("The path names the file the document reads*").And.ParamName.Should().Be("path");
            FluentActions.Invoking(() => document.Save(Path.Combine(directory.FullName, ".", "in.pdf"))).Should().Throw<ArgumentException>();
            File.ReadAllBytes(source).Should().Equal(Minimal().BuildClassic(1));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(199_999)]
    public void A_source_cut_short_before_a_streams_data_is_copied_fails_the_save(int kept)
    {
        var data = new string('x', 200_000);
        var bytes = Minimal("/Extra 4 0 R").Stream(4, "", data).BuildClassic(1);
        var source = new CuttableSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: true);
        var stream = document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfStream>().Subject;
        source.Cut = stream.Data.Position + kept;

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<IOException>()
            .WithMessage("The source ended * bytes before the end of a stream's data*: the file changed since the document was read.");
    }

    [Fact]
    public void An_object_the_file_no_longer_holds_when_its_turn_comes_is_written_null_and_reported()
    {
        // Object 4 is read when the catalog names it, then let go by the reader's cache of 64 as the 70 objects named after
        // it are read, and read again when its turn comes; in between, the caller's stream the catalog holds, written right
        // after it, changes the file under the document.
        var builder = Minimal($"/N 4 0 R /Many [{string.Join(' ', Enumerable.Range(5, 70).Select(number => $"{number} 0 R"))}]")
            .WithObject(4, "(four)");
        for (var number = 5; number < 75; number++)
        {
            builder = builder.WithObject(number, "(many)");
        }

        var bytes = builder.BuildClassic(1);
        var source = new CuttableSource(bytes);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("S"), new PdfStream(new PdfDictionary(), new ChangingData(() =>
        {
            var at = Encoding.Latin1.GetString(bytes).IndexOf("4 0 obj", StringComparison.Ordinal);
            "9 9"u8.CopyTo(bytes.AsSpan(at));
        })));
        document.SetObject(new PdfObjectId(1, 0), catalog);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteDanglingReference)
            .Which.Message.Should().Contain("4 0 R");
        using var saved = new PdfReader().Open(output.ToArray());
        saved.Catalog!.Get(PdfName.Get("N")).Should().BeOfType<PdfNull>("its number was written in the catalog before the file changed");
    }

    [Fact]
    public void A_stream_read_from_a_document_disposed_since_fails_the_save_of_another()
    {
        var other = new PdfReader().Open(Minimal("/S 4 0 R").Stream(4, "", "abc").BuildClassic(1));
        var stream = other.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfStream>().Subject;
        other.Dispose();
        using var document = new PdfReader().Open(Minimal("/S 4 0 R").WithObject(4, "1").BuildClassic(1));
        document.SetObject(new PdfObjectId(4, 0), stream);

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_save_writes_the_change_set_and_reopens_as_the_edited_document()
    {
        var bytes = Minimal("/Gone 4 0 R /Kept 5 0 R /Listed [4 0 R]")
            .WithObject(4, "(gone)")
            .WithObject(5, "(kept)")
            .WithObject(6, "<< /Title (Before) >>")
            .BuildClassic(1, trailerEntries: "/Info 6 0 R");
        using var document = new PdfReader().Open(bytes);
        var added = document.AddObject(PdfString.FromText("added"));
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Added"), added);
        document.SetObject(new PdfObjectId(1, 0), catalog);
        document.SetObject(new PdfObjectId(5, 0), PdfString.FromText("changed"));
        document.RemoveObject(new PdfObjectId(4, 0));
        var info = new PdfDictionary();
        // A custom key: an entry with an XMP equivalent would bring a packet in step (Pdf20MetadataTests).
        info.Set(Note, PdfString.FromText("After"));
        document.SetInfo(info);
        var output = new MemoryStream();

        var result = document.Save(output);

        using var saved = new PdfReader().Open(output.ToArray());
        saved.Diagnostics.Should().BeEmpty();
        PdfGraphComparer.Compare(document, saved).Should().BeNull();
        var savedCatalog = saved.Catalog!;
        TextOf(savedCatalog.Get(PdfName.Get("Added"))).Should().Be("added");
        TextOf(savedCatalog.Get(PdfName.Get("Kept"))).Should().Be("changed");
        savedCatalog.ContainsKey(PdfName.Get("Gone")).Should().BeFalse("a reference to an object removed is a reference to nothing");
        TextOf(saved.Info!.Get(Note)).Should().Be("After");
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteDanglingReference)
            .Which.Message.Should().StartWith("2 references name an object the document does not hold").And.Contain("the first 4 0 R");
        result.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped, "the object removed is the caller's doing, not a rewrite's");
    }

    [Fact]
    public void An_object_set_under_another_generation_is_what_references_to_that_generation_lead_to()
    {
        var bytes = Minimal("/Old 4 0 R /New 4 1 R").WithObject(4, "(old)").BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        document.SetObject(new PdfObjectId(4, 1), PdfString.FromText("new"));
        var output = new MemoryStream();

        var result = document.Save(output);

        using var saved = new PdfReader().Open(output.ToArray());
        var savedCatalog = saved.Catalog!;
        savedCatalog.ContainsKey(PdfName.Get("Old")).Should().BeFalse();
        TextOf(savedCatalog.Get(PdfName.Get("New"))).Should().Be("new");
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteDanglingReference)
            .Which.Message.Should().Contain("the first 4 0 R");
    }

    [Fact]
    public void An_object_added_null_is_written_and_one_added_that_nothing_refers_to_is_counted_dropped()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1));
        var nothing = document.AddObject(PdfNull.Instance);
        _ = document.AddObject(PdfString.FromText("orphan"));
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Nothing"), new PdfArray([nothing]));
        document.SetObject(new PdfObjectId(1, 0), catalog);
        var output = new MemoryStream();

        var result = document.Save(output);

        result.ObjectsWritten.Should().Be(4);
        Text(output).Should().MatchRegex(@"/Nothing \[\d+ 0 R\]").And.Contain("obj\nnull\nendobj");
        result.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteDanglingReference, "an object whose value is null is an object all the same");
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteUnreferencedDropped)
            .Which.Message.Should().StartWith("1 object,");
    }

    [Fact]
    public void Data_of_the_callers_own_whose_bytes_and_length_disagree_fails_the_save()
    {
        using var document = new PdfReader().Open(Minimal().BuildClassic(1));
        var stream = document.AddObject(new PdfStream(new PdfDictionary(), new LyingData()));
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Data"), stream);
        document.SetObject(new PdfObjectId(1, 0), catalog);

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfWriteException>()
            .WithMessage("The data of the stream written as object 3 gave 3 bytes where its Length says 5*");
    }

    [Fact]
    public void Arguments_and_a_disposed_document_are_refused()
    {
        var document = new PdfReader().Open(Minimal().BuildClassic(1));
        FluentActions.Invoking(() => document.Save((Stream)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.Save((string)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.Save(string.Empty)).Should().Throw<ArgumentException>();
        document.Dispose();
        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.Save("out.pdf")).Should().Throw<ObjectDisposedException>();
    }

    /// <summary>A catalog with <paramref name="catalogEntries"/>, and a page tree of one page.</summary>
    private static TestPdfBuilder Minimal(string catalogEntries = "") => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalogEntries} >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");

    /// <summary>A catalog over the empty page tree, object 2, with <paramref name="entries"/>.</summary>
    internal static string Catalog(string entries) => $"<< /Type /Catalog /Pages 2 0 R {entries} >>";

    /// <summary>Reader options under which a walk decodes again no more than what its first decodings weighed.</summary>
    private static PdfReaderOptions OnePass() => new() { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };

    /// <summary>
    /// A file whose <paramref name="members"/>, numbered 12 to 99, lie in turn in object streams 10 and 11 — an odd number in
    /// 10, an even one in 11 —, of 17 MB each, which the reader cannot keep together: object 1 is <paramref name="one"/>,
    /// object 2 an empty page tree, objects 100 and on <paramref name="regular"/> integers, and the trailer holds
    /// <paramref name="trailer"/>.
    /// </summary>
    internal static byte[] Alternating((int Number, string Body)[] members, string one, string trailer, int regular = 0)
    {
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var first = file.Object(1, one);
        var tree = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var odd = members.Where(member => member.Number % 2 == 1).ToArray();
        var even = members.Where(member => member.Number % 2 == 0).ToArray();
        var oddAt = file.PaddedObjectStream(10, odd, Decoded);
        var evenAt = file.PaddedObjectStream(11, even, Decoded);
        var offsets = new long[regular];

        for (var k = 0; k < regular; k++)
        {
            offsets[k] = file.Object(100 + k, "1");
        }

        file.CompressedCrossReferenceStream(
            100 + regular,
            101 + regular,
            number => number switch
            {
                1 => (1, first, 0),
                2 => (1, tree, 0),
                10 => (1, oddAt, 0),
                11 => (1, evenAt, 0),
                >= 100 => (1, offsets[number - 100], 0),
                _ when Array.FindIndex(odd, member => member.Number == number) is >= 0 and var at => (2, 10, at),
                _ when Array.FindIndex(even, member => member.Number == number) is >= 0 and var at => (2, 11, at),
                _ => (0, 0, 0),
            },
            trailer);
        return file.Bytes;
    }

    private static MemoryStream Save(PdfDocument document)
    {
        var output = new MemoryStream();
        _ = document.Save(output);
        return output;
    }

    private static string Text(MemoryStream output) => Encoding.Latin1.GetString(output.ToArray());

    private static string? TextOf(PdfObject? value) => (value as PdfString)?.ToText();

    /// <summary>Stream data of a caller's own, which says it is five bytes long and gives three.</summary>
    private sealed class LyingData : PdfStreamData
    {
        public override int Length => 5;

        public override ReadOnlyMemory<byte> GetBytes() => new byte[] { 1, 2, 3 };
    }

    /// <summary>Stream data of a caller's own that runs <paramref name="onRead"/> when the writer reads it.</summary>
    private sealed class ChangingData(Action onRead) : PdfStreamData
    {
        public override int Length => 3;

        public override ReadOnlyMemory<byte> GetBytes()
        {
            onRead();
            return new byte[] { 1, 2, 3 };
        }
    }

    /// <summary>A source over bytes whose data ends at <see cref="Cut"/> once it is set: a file truncated after it was opened.</summary>
    private sealed class CuttableSource(byte[] bytes) : PdfFileSource
    {
        public long Cut { get; set; } = bytes.Length;

        public override long Length => bytes.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var available = (int)Math.Max(0, Math.Min(buffer.Length, Cut - offset));
            bytes.AsSpan((int)offset, available).CopyTo(buffer);
            return available;
        }
    }
}
