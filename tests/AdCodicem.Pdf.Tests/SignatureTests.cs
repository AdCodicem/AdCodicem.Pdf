using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The signatures a document lists (M04, slice 5): the walk that finds them — <c>/FT</c> and <c>/V</c> inherited, cycles,
/// deep trees, a dictionary two fields hold —, their kinds, the names and text each describes, and the listing as an
/// operation: cached once complete, canceled at any check, refused from inside another.
/// </summary>
public sealed class SignatureTests
{
    [Fact]
    public void A_signature_field_is_described_by_its_qualified_name_its_kind_and_what_its_dictionary_writes()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R] >>", "<< /Parent 7 0 R /T (Signature1) /V 5 0 R /Kids [8 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary(entries: "/M (D:20240115103000+01'00') "))
            .WithObject(6, "<< /T (Form) /FT /Sig /Kids [7 0 R] >>")
            .WithObject(7, "<< /Parent 6 0 R /T (Signatures) /Kids [4 0 R] >>")
            .WithObject(8, "<< /Parent 4 0 R /Type /Annot /Subtype /Widget /Rect [0 0 0 0] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.FieldName.Should().Be("Form.Signatures.Signature1", "/FT is inherited from three levels up, and the widget adds no name");
        signature.Kind.Should().Be(PdfSignatureKind.Approval);
        signature.Filter.Should().Be("Adobe.PPKLite");
        signature.SubFilter.Should().Be("adbe.pkcs7.detached");
        signature.SigningTime.Should().Be("D:20240115103000+01'00'");
        signature.ByteRange.Should().HaveCount(4);
        signature.Contents.Should().NotBeNull();
        signature.Id.Should().Be(new PdfObjectId(5, 0));
    }

    [Fact]
    public void The_catalogs_perms_names_the_certification_and_the_usage_rights_each_listed_once()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] >> /Perms << /DocMDP 5 0 R /UR3 6 0 R /UR 9 0 R /Other 10 0 R >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.sha1 /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(9, "<< /Type /Sig /Filter /Adobe.PPKLite /Contents <3082> >>")
            .WithObject(10, "<< /Type /Sig >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var signatures = document.GetSignatures();

        signatures.Select(signature => signature.Kind).Should().Equal(PdfSignatureKind.Certification, PdfSignatureKind.UsageRights, PdfSignatureKind.UsageRights);
        signatures.Select(signature => signature.FieldName).Should().Equal("Signature1", null, null);
        signatures[2].Coverage.Should().Be(PdfSignatureCoverage.NotApplicable);
    }

    [Theory]
    [InlineData("/DocMDP 7 0 R", "5 0 R")]
    [InlineData("/DocMDP 5 0 R", "7 0 R")]
    public void A_dictionary_named_through_an_object_whose_value_is_a_reference_is_the_one_it_ends_at(string perms, string value)
    {
        // /Perms and the field name one dictionary, one of the two through an object that holds only a reference to it.
        var bytes = SignedFiles.Builder($"/AcroForm << /Fields [4 0 R] >> /Perms << {perms} >>", $"<< /FT /Sig /T (Signature1) /V {value} >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(7, "5 0 R")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var signature = document.GetSignatures().Should().ContainSingle().Which;

        signature.Kind.Should().Be(PdfSignatureKind.Certification);
        signature.FieldName.Should().Be("Signature1");
        signature.Id.Should().Be(new PdfObjectId(5, 0), "the dictionary's bytes are object 5's");
        signature.Contents.Should().NotBeNull();
    }

    [Theory]
    [InlineData("/Type /DocTimeStamp", PdfSignatureKind.DocumentTimestamp)]
    [InlineData("/Type /Sig /SubFilter /ETSI.RFC3161", PdfSignatureKind.DocumentTimestamp)]
    [InlineData("/Type /Sig /SubFilter /ETSI.CAdES.detached", PdfSignatureKind.Approval)]
    [InlineData("", PdfSignatureKind.Approval)]
    public void A_document_time_stamp_is_told_by_its_type_or_its_subfilter(string entries, PdfSignatureKind kind)
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {entries} /ByteRange [0 1 2 3] /Contents <3082> >>").BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.Kind.Should().Be(kind);
    }

    [Fact]
    public void A_value_inherited_from_a_parent_is_the_value_of_a_signature_field_that_writes_none()
    {
        // #625: the parent writes /V, its kid writes /FT /Sig and no value of its own.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R] >>", "<< /Parent 6 0 R /FT /Sig /T (Kid) >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /T (Parent) /V 5 0 R /Kids [4 0 R] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Parent.Kid");
    }

    [Fact]
    public void A_value_written_direct_is_taken_at_its_own_field_and_handed_down_to_no_kid()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R] >>", "<< /Parent 6 0 R /FT /Sig /T (Kid) >>")
            .WithObject(6, "<< /T (Parent) /V << /Type /Sig /ByteRange [0 1 2 3] >> /Kids [4 0 R] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().BeEmpty();
    }

    [Fact]
    public void A_value_reached_through_two_parents_is_inherited_whichever_the_walk_reaches_first()
    {
        // The kid reached first from a parent that hands it no value, then from one that does: entered again.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R 7 0 R] >>", "<< /FT /Sig /T (Kid) >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /T (Plain) /Kids [4 0 R] >>")
            .WithObject(7, "<< /T (Valued) /V 5 0 R /Kids [4 0 R] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Valued.Kid");
    }

    [Fact]
    public void A_type_and_a_value_brought_by_two_parents_are_taken_together()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R 7 0 R] >>", "<< /T (Kid) >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /FT /Sig /Kids [4 0 R] >>")
            .WithObject(7, "<< /V 5 0 R /Kids [4 0 R] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle();
    }

    [Fact]
    public void A_dictionary_two_fields_hold_is_listed_once_under_the_first()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /FT /Sig /T (Signature2) /V 5 0 R >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Signature1");
    }

    [Fact]
    public void A_direct_dictionary_two_direct_fields_share_is_listed_once()
    {
        var shared = new PdfDictionary();
        shared.Set(PdfName.Type, PdfName.Get("Sig"));
        var catalog = Field(shared, "One");
        var second = new PdfDictionary();
        second.Set(PdfName.Get("FT"), PdfName.Get("Sig"));
        second.Set(PdfName.Get("V"), shared);
        catalog.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))!.Add(second);
        var sink = new CollectingSink();

        SignatureFinder.Search(catalog, sink, monitor: null).Should().Be(3);

        sink.Found.Should().ContainSingle().Which.Dictionary.Should().BeSameAs(shared);
        sink.Found[0].Signature.Describe().Should().Be("a signature field written direct");
        sink.Found[0].Signature.Reference.Should().BeNull();
    }

    [Theory]
    [InlineData("/AcroForm << /Fields [FIELDS] >>", "null")]
    [InlineData("/AcroForm << /Fields [4 0 R] >>", "<< /T (Parent) /Kids [FIELDS] >>")]
    public void Direct_values_of_two_direct_fields_written_in_one_object_are_each_listed(string catalogEntries, string field)
    {
        // Both values are written in the same object, the catalog or the parent: the index of each field tells them apart.
        var fields = $"<< /FT /Sig /T (One) /V {SignedFiles.Dictionary()} >> << /FT /Sig /T (Two) /V {SignedFiles.Dictionary()} >>";
        var bytes = SignedFiles.Builder(catalogEntries.Replace("FIELDS", fields, StringComparison.Ordinal), field.Replace("FIELDS", fields, StringComparison.Ordinal))
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Select(signature => signature.FieldName).Should().HaveCount(2).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void A_direct_value_of_a_field_also_reached_through_an_object_whose_value_is_a_reference_is_listed_once()
    {
        // 6 holds only a reference to 4: the field is entered from both, and its direct value is known by 4 either way.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >>", $"<< /FT /Sig /T (Signature1) /V {SignedFiles.Dictionary()} >>")
            .WithObject(6, "4 0 R")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Signature1");
    }

    [Fact]
    public void A_direct_value_under_a_node_entered_again_is_listed_once_whichever_instance_the_reader_gives()
    {
        // 10 is entered untyped from /Fields, then again from 11, which brings it /FT /Sig; its direct kid writes a direct
        // value. The source parses each object anew at every resolution, as a reader whose cache let the object go does.
        var objects = new Dictionary<int, Func<IPdfObjectSource, PdfObject>>
        {
            [10] = source => Node(null, new PdfArray([Kid()])),
            [11] = source => Node(PdfName.Get("Sig"), new PdfArray([new PdfReference(new PdfObjectId(10, 0), source)])),
        };
        var fresh = new FreshSource(objects);
        var form = new PdfDictionary();
        form.Set(PdfName.Get("Fields"), new PdfArray([new PdfReference(new PdfObjectId(10, 0), fresh), new PdfReference(new PdfObjectId(11, 0), fresh)]));
        var catalog = new PdfDictionary();
        catalog.Set(PdfName.Get("AcroForm"), form);
        var sink = new CollectingSink();

        SignatureFinder.Search(catalog, sink, monitor: null).Should().BeGreaterThan(4, "10 and its kid are entered twice");

        sink.Found.Should().ContainSingle();
        fresh.Resolutions.Should().BeGreaterThan(2);

        static PdfDictionary Node(PdfName? type, PdfArray kids)
        {
            var node = new PdfDictionary();
            if (type is not null)
            {
                node.Set(PdfName.Get("FT"), type);
            }

            node.Set(PdfName.Kids, kids);
            return node;
        }

        static PdfDictionary Kid()
        {
            var value = new PdfDictionary();
            value.Set(PdfName.Type, PdfName.Get("Sig"));
            var kid = new PdfDictionary();
            kid.Set(PdfName.Get("FT"), PdfName.Get("Sig"));
            kid.Set(PdfName.Get("V"), value);
            return kid;
        }
    }

    [Theory]
    [InlineData("<< /Parent 6 0 R /FT /Sig /T (Kid) /V null >>")]
    [InlineData("<< /Parent 6 0 R /FT /Sig /T (Kid) /V 12 0 R >>")]
    public void A_null_value_or_one_naming_nothing_is_no_value_and_leaves_the_parents_in_force(string kid)
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R] >>", kid)
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /T (Parent) /V 5 0 R /Kids [4 0 R] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Parent.Kid");
        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 4 0 R");
    }

    [Fact]
    public void A_cycle_of_two_fields_is_walked_and_each_node_entered_three_times_at_most()
    {
        // Each field lists the other as its kid, and both are reached from /Fields: a cycle through indirect arrays of kids.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R 7 0 R 6 0 R] >>", "<< >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /T (A) /Kids 8 0 R >>")
            .WithObject(7, "<< /T (B) /FT /Sig /Kids 9 0 R >>")
            .WithObject(8, "[7 0 R]")
            .WithObject(9, "[6 0 R << /T (C) /V 5 0 R >>]")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        var sink = new CollectingSink();

        var entered = SignatureFinder.Search(document.Catalog, sink, monitor: null);

        sink.Found.Should().ContainSingle();
        entered.Should().BeLessThanOrEqualTo(3 * 6, "six nodes — /Fields, two fields, two arrays, a direct kid —, each entered three times at most");
    }

    [Fact]
    public void A_field_that_is_its_own_parent_and_kid_is_walked_once()
    {
        var bytes = SignedFiles.Builder(field: "<< /Parent 4 0 R /FT /Sig /T (Loop) /V 5 0 R /Kids [4 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Loop");
    }

    [Fact]
    public void A_chain_of_a_hundred_thousand_kids_is_walked_without_recursion()
    {
        const int Depth = 100_000;
        var builder = SignedFiles.Builder("/AcroForm << /Fields [10 0 R] >>", "<< >>").WithObject(5, SignedFiles.Dictionary());

        for (var level = 0; level < Depth; level++)
        {
            var number = 10 + level;
            builder.WithObject(number, level == 0
                ? "<< /FT /Sig /T (Top) /Kids [11 0 R] >>"
                : level == Depth - 1 ? "<< /T (Bottom) /V 5 0 R >>" : $"<< /Kids [{number + 1} 0 R] >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Top.Bottom");
    }

    [Fact]
    public void A_field_with_many_direct_kids_is_walked_and_the_next_entry_walked_after_it()
    {
        var kids = string.Join(' ', Enumerable.Range(0, 300).Select(index => $"<< /T (k{index}) >>"));
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R 4 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, $"<< /T (Many) /Kids [{kids}] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Signature1");
    }

    [Fact]
    public void A_perms_entry_naming_no_dictionary_lists_nothing_however_often_named()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] >> /Perms << /UR3 9 0 R /UR 9 0 R >>", "<< /FT /Sig /V 9 0 R >>")
            .WithObject(9, "(text)")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().BeEmpty();
        SignatureFinder.Find(document.Catalog).Should().BeEmpty();
    }

    [Fact]
    public void A_perms_entry_no_field_names_and_that_names_no_dictionary_lists_nothing()
    {
        var bytes = SignedFiles.Builder("/Perms << /UR3 9 0 R >>").WithObject(9, "(text)").BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().BeEmpty();
    }

    [Theory]
    [InlineData("<< /FT /Sig /T (Unsigned) >>")]
    [InlineData("<< /FT /Sig /V (text) >>")]
    [InlineData("<< /FT /Sig /V 9 0 R >>")]
    [InlineData("<< /FT /Tx /V 5 0 R >>")]
    public void A_field_whose_value_is_no_signature_dictionary_lists_nothing(string field)
    {
        var bytes = SignedFiles.Builder(field: field).WithObject(5, SignedFiles.Dictionary()).BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().BeEmpty();
    }

    [Fact]
    public void A_document_without_a_form_lists_nothing()
    {
        using var document = new PdfReader().Open(SignedFiles.Builder(catalogEntries: string.Empty).BuildClassic(1));

        document.GetSignatures().Should().BeEmpty();
        SignatureFinder.Search(null, new CollectingSink(), monitor: null).Should().Be(0);
    }

    [Fact]
    public void An_encrypted_documents_text_is_withheld_and_its_coverage_computed()
    {
        var bytes = SignedFiles.Builder()
            .WithObject(5, SignedFiles.Dictionary(entries: "/M (D:2024) "))
            .WithObject(6, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>")
            .BuildClassic(1, trailerEntries: "/Encrypt 6 0 R /ID [<00> <00>]");
        bytes = SignedFiles.Cover(bytes, bytes.Length);
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(bytes);
        document.IsEncrypted.Should().BeTrue();

        var signature = SignatureDescriber.Describe(document, new RevisionBoundaries([bytes.Length], isReliable: true)).Should().ContainSingle().Subject;

        signature.FieldName.Should().BeNull();
        signature.SigningTime.Should().BeNull();
        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeFile);
    }

    [Fact]
    public void The_listing_reads_the_file_not_the_change_set()
    {
        using var document = new PdfReader().Open(SignedFiles.WholeFile());
        document.SetObject(new PdfObjectId(4, 0), new PdfDictionary());

        document.GetSignatures().Should().ContainSingle();
    }

    [Fact]
    public void A_listing_that_completes_is_kept_for_the_next_call()
    {
        using var document = new PdfReader().Open(SignedFiles.WholeFile());

        var first = document.GetSignatures();

        document.GetSignatures().Should().BeSameAs(first);
        first.Should().NotBeAssignableTo<List<PdfSignatureInfo>>("the list kept is no caller's to change");
        first[0].ByteRange.Should().NotBeAssignableTo<long[]>();
    }

    [Fact]
    public void Listing_reports_its_progress_and_checks_its_token()
    {
        using var document = new PdfReader().Open(SignedFiles.WholeFile());
        var reports = new List<PdfProgress>();

        document.GetSignatures(new SynchronousProgress(reports.Add));

        reports.Should().HaveCountGreaterThanOrEqualTo(2);
        reports[0].Should().Be(new PdfProgress(PdfProgressStage.Enumerating, 0, -1));
        reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Enumerating, 2, 2), "the stage ends with the nodes entered: /Fields and its field");

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using var other = new PdfReader().Open(SignedFiles.WholeFile());
        FluentActions.Invoking(() => other.GetSignatures(cancellationToken: canceled.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_listing_canceled_at_each_of_its_checks_keeps_nothing_and_the_next_gives_what_an_uninterrupted_one_would()
    {
        // Field 9 names the first field's signature again, with a lock it adds to it.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R 9 0 R] >> /Perms << /UR3 7 0 R >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /FT /Sig /T (Second) /Kids [8 0 R] >>")
            .WithObject(7, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(8, "<< /Parent 6 0 R /V 7 0 R >>")
            .WithObject(9, "<< /FT /Sig /T (Third) /V 5 0 R /Lock << /Action /Include /Fields [(a)] >> >>")
            .BuildClassic(1);
        long checks;
        string expected;

        using (var document = new PdfReader().Open(bytes))
        {
            expected = Describe(document.GetSignaturesUnder(default));
            checks = document.Reader.LastOperationChecks;
        }

        checks.Should().BeGreaterThan(3);

        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var document = new PdfReader().Open(bytes);
            FluentActions.Invoking(() => document.GetSignaturesUnder(new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>($"the listing was canceled at its check {cancelAt}");
            Describe(document.GetSignatures()).Should().Be(expected, $"a listing canceled at check {cancelAt} keeps nothing");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void A_listing_checks_once_more_for_each_lock_another_field_adds_to_a_signature(int locks)
    {
        long Checks(bool withLocks)
        {
            var fields = string.Join(' ', Enumerable.Range(20, locks + 1).Select(number => $"{number} 0 R"));
            var builder = SignedFiles.Builder($"/AcroForm << /Fields [{fields}] >>")
                .WithObject(5, SignedFiles.Dictionary())
                .WithObject(20, "<< /FT /Sig /T (f20) /V 5 0 R >>");

            foreach (var number in Enumerable.Range(21, locks))
            {
                var fieldLock = withLocks ? $"/Lock << /Action /Include /Fields [(n{number})] >>" : string.Empty;
                builder.WithObject(number, $"<< /FT /Sig /T (f{number}) /V 5 0 R {fieldLock} >>");
            }

            using var document = new PdfReader().Open(builder.BuildClassic(1));
            _ = document.GetSignatures();
            return document.Reader.LastOperationChecks;
        }

        Checks(withLocks: true).Should().Be(Checks(withLocks: false) + locks);
    }

    [Fact]
    public void A_listing_is_refused_from_inside_another_and_once_the_document_is_disposed()
    {
        var document = new PdfReader().Open(SignedFiles.WholeFile());
        Exception? inner = null;

        document.GetSignatures(new SynchronousProgress(_ => inner ??= Record.Exception(() => document.GetSignatures())));

        inner.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("a listing of the signatures is under way");
        document.Dispose();
        FluentActions.Invoking(() => document.GetSignatures()).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_qualified_name_joins_every_partial_name_an_empty_one_included()
    {
        static PdfString Text(string value) => new(Encoding.ASCII.GetBytes(value));

        new FieldNameLink(null, new FieldNameLink(null, null)).ToQualifiedName().Should().BeNull();
        new FieldNameLink(Text("b"), new FieldNameLink(null, new FieldNameLink(Text("a"), null))).ToQualifiedName().Should().Be("a.b");
        new FieldNameLink(Text("sig"), new FieldNameLink(Text(string.Empty), null)).ToQualifiedName().Should().Be(".sig");
        new FieldNameLink(Text("x"), new FieldNameLink(Text(string.Empty), new FieldNameLink(Text(string.Empty), null))).ToQualifiedName().Should().Be("..x");
    }

    [Fact]
    public void A_qualified_name_made_for_a_message_keeps_its_end_within_the_levels_and_bytes_it_quotes()
    {
        static PdfString Text(string value) => new(Encoding.ASCII.GetBytes(value));
        static FieldNameLink Name(params string?[] partials)
        {
            FieldNameLink? link = null;

            foreach (var partial in partials)
            {
                link = new FieldNameLink(partial is null ? null : Text(partial), link);
            }

            return link!;
        }

        Name("a", "b").ToQualifiedName(32, 3).Should().Be("a.b");
        Name("a", "b").ToQualifiedName(32, 2).Should().Be("….b");
        Name("abcde", "c").ToQualifiedName(32, 3).Should().Be("…e.c", "the cut keeps the end of the string it falls in");
        Name("a", "cdef").ToQualifiedName(32, 5).Should().Be("….cdef");
        Name("abcdef").ToQualifiedName(32, 3).Should().Be("…def");
        Name("x", "abc", "d").ToQualifiedName(32, 5).Should().Be("….abc.d", "a string that takes what is left is kept whole");
        Name("a", "b", "c").ToQualifiedName(2, 100).Should().Be("….b.c", "past the levels quoted, the name starts with an ellipsis");
        Name("a", null, null).ToQualifiedName(2, 100).Should().Be("….");
        Name("a", "b").ToQualifiedName(2, 3).Should().Be("a.b");
        Name(null, null).ToQualifiedName(0, 0).Should().BeNull();
        new FieldNameLink(new PdfString(new byte[] { 0xFE, 0xFF, 0, 0x41, 0, 0x42 }), null).ToQualifiedName(32, 4).Should().Be("…B", "the byte order mark counts, kept in front");
        new FieldNameLink(new PdfString(new byte[] { 0xFE, 0xFF, 0, 0x41, 0, 0x42 }), null).ToQualifiedName(32, 5).Should().Be("…B", "a UTF-16 string is cut at whole code units");
        new FieldNameLink(new PdfString(new byte[] { 0xEF, 0xBB, 0xBF, 0x41, 0x42 }), null).ToQualifiedName(32, 4).Should().Be("…B");
        new FieldNameLink(new PdfString(new byte[] { 0xFE, 0xFF, 0, 0x41, 0, 0x42, 0 }), null).ToQualifiedName(32, 4).Should().Be("…B", "an odd byte after the last code unit is no part of one");
        new FieldNameLink(Text("ab"), new FieldNameLink(new PdfString(new byte[] { 0xFE, 0xFF, 0, 0x41, 0, 0x42 }), null)).ToQualifiedName(32, 2).Should().Be(
            "….ab", "no room is left for the string the cut falls in but its byte order mark");
        FieldNameLink.Kept(Text("abc"), 3).ToText().Should().Be("abc");
        new FieldNameLink(FieldNameLink.Kept(Text("abcdefgh"), 3), null).ToQualifiedName(32, 3).Should().Be("…fgh", "a name kept cut is cut where the string would be");
        FieldNameLink.Kept(new PdfString(new byte[] { 0xFE, 0xFF, 0, 0x41, 0, 0x42, 0, 0x43 }), 2).Bytes.ToArray().Should().Equal(0xFE, 0xFF, 0, 0x43);

        byte[][] sources =
        [
            [0xFE, 0xFF, 0, 0x41, 0],
            [0xFE, 0xFF, 0, 0x41, 0, 0x42, 0],
            [0xEF, 0xBB, 0xBF, 0x41, 0x42],
            [0x61, 0x62, 0x63, 0x64, 0x65],
            [0x61, 0x62, 0xFE, 0xFF, 0x63, 0x64],
        ];

        foreach (var bytes in sources)
        {
            var source = new PdfString(bytes);
            new FieldNameLink(FieldNameLink.Kept(source, 4), null).ToQualifiedName(32, 4).Should().Be(
                new FieldNameLink(source, null).ToQualifiedName(32, 4), "a name kept is quoted as its string would be: {0}", Convert.ToHexString(bytes));
        }
    }

    [Fact]
    public void A_name_whose_strings_take_more_than_one_object_may_is_reported_and_left_out()
    {
        // Three fields share one long /T: their qualified name takes three times what the file holds of it.
        var text = new string('n', 4000);
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R] >>", "<< /Parent 8 0 R /FT /Sig /T 7 0 R /V 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /T 7 0 R /Kids [8 0 R] >>")
            .WithObject(7, $"({text})")
            .WithObject(8, "<< /Parent 6 0 R /T 7 0 R /Kids [4 0 R] >>")
            .BuildClassic(1);
        using var whole = new PdfReader().Open(bytes);
        using var bounded = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 10_000 } }).Open(bytes);

        whole.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be($"{text}.{text}.{text}");
        bounded.GetSignatures().Should().ContainSingle().Which.FieldName.Should().BeNull();
        bounded.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCode.LimitObject
            && diagnostic.Message.Contains("takes 12002 bytes", StringComparison.Ordinal));
        new FieldNameLink(new PdfString(Encoding.ASCII.GetBytes("ab")), new FieldNameLink(new PdfString(Encoding.ASCII.GetBytes("c")), null))
            .Weight.Should().Be(4, "two strings and the period between them");
        new FieldNameLink(null, null).Weight.Should().Be(0);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_name_whose_strings_take_exactly_what_one_object_may_is_kept(int under, bool kept)
    {
        var text = new string('n', 4000);
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R] >>", "<< /Parent 8 0 R /FT /Sig /T 7 0 R /V 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /T 7 0 R /Kids [8 0 R] >>")
            .WithObject(7, $"({text})")
            .WithObject(8, "<< /Parent 6 0 R /T 7 0 R /Kids [4 0 R] >>")
            .BuildClassic(1);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 12_002 - under } }).Open(bytes);

        var name = document.GetSignatures().Should().ContainSingle().Which.FieldName;

        if (kept)
        {
            name.Should().Be($"{text}.{text}.{text}", "three strings of 4,000 bytes and two periods take 12,002 bytes, what one object may");
        }
        else
        {
            name.Should().BeNull("the name takes one byte more than one object may");
        }
    }

    [Fact]
    public void A_listing_a_walks_guard_cut_is_returned_but_not_kept()
    {
        // Fields 20 to 27 lie in turn in object streams 10 and 11, which a walk decodes again past a guard of one pass: the
        // first listing reads some of them as null, and lacks their signatures. It is not kept: the next one reads them all.
        (int, string)[] members = [.. Enumerable.Range(20, 8).Select(number => (number, $"<< /FT /Sig /T (f{number}) /V << /Type /Sig >> >>"))];
        var fields = string.Join(' ', Enumerable.Range(20, 8).Select(number => $"{number} 0 R"));
        var file = SaveTests.Alternating(members, SaveTests.Catalog($"/AcroForm << /Fields [{fields}] >>"), "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } }).Open(file);

        var first = document.GetSignatures();
        var second = document.GetSignatures();

        first.Count.Should().BeLessThan(8);
        second.Should().NotBeSameAs(first);
        second.Select(signature => signature.FieldName).Should().Equal(Enumerable.Range(20, 8).Select(number => $"f{number}"));
    }

    [Fact]
    public void A_partial_name_that_is_no_string_names_nothing()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [6 0 R] >>", "<< /Parent 6 0 R /FT /Sig /T 7 0 R /V 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /T /Name /Kids [4 0 R] >>")
            .WithObject(7, "(Kid)")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.FieldName.Should().Be("Kid");
    }

    private static PdfDictionary Field(PdfDictionary value, string name)
    {
        var field = new PdfDictionary();
        field.Set(PdfName.Get("FT"), PdfName.Get("Sig"));
        field.Set(PdfName.Get("T"), new PdfString(Encoding.ASCII.GetBytes(name)));
        field.Set(PdfName.Get("V"), value);
        var form = new PdfDictionary();
        form.Set(PdfName.Get("Fields"), new PdfArray([field]));
        var catalog = new PdfDictionary();
        catalog.Set(PdfName.Get("AcroForm"), form);
        return catalog;
    }

    [Fact]
    public void The_rewrite_refusal_counts_a_signature_two_locked_fields_name_once()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /FT /Sig /T (Second) /V 5 0 R /Lock << /Action /All >> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        SignatureFinder.Find(document.Catalog).Should().Equal("the signature field 4 0 R");
    }

    [Fact]
    public void A_second_field_whose_lock_reads_as_null_adds_no_lock()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /FT /Sig /T (Second) /V 5 0 R /Lock 7 0 R >>")
            .WithObject(7, "null")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.Permissions.Lock.Should().BeNull();
    }

    private static string Describe(IReadOnlyList<PdfSignatureInfo> signatures) =>
        string.Join("; ", signatures.Select(signature => $"{signature.FieldName} {signature.Kind} {signature.Coverage} {string.Join(',', signature.ByteRange)} {signature.Contents}"));

    /// <summary>A sink that keeps what it is handed.</summary>
    private sealed class CollectingSink : SignatureSink
    {
        public List<(FoundSignature Signature, PdfDictionary Dictionary)> Found { get; } = [];

        public override void Take(FoundSignature signature, PdfDictionary dictionary) => Found.Add((signature, dictionary));
    }

    /// <summary>A source that builds each object anew at every resolution, counting them.</summary>
    private sealed class FreshSource(Dictionary<int, Func<IPdfObjectSource, PdfObject>> objects) : IPdfObjectSource
    {
        public int Resolutions { get; private set; }

        public PdfObject GetObject(PdfObjectId id)
        {
            Resolutions++;
            return objects.TryGetValue(id.Number, out var build) ? build(this) : PdfNull.Instance;
        }
    }

    /// <summary>A reporter that reports on the caller's thread, as <see cref="Progress{T}"/> does not.</summary>
    private sealed class SynchronousProgress(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }
}
