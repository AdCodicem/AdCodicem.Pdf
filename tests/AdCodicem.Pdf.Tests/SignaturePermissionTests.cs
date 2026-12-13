using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a signature says may change after it (M04, slice 6): a certification's access permission, the fields it locks from
/// its field's <c>/Lock</c> and from its <c>/Reference</c>, and their union, the usage rights it grants, the legacy digests
/// it records — on the corpus's certifications and on hostile values.
/// </summary>
public sealed class SignaturePermissionTests
{
    [Fact]
    public void The_gpo_certification_allows_no_change_and_locks_its_own_field()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("vendor/us-federal/itext-govinfo-us-code-certified.pdf"));

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.DocMdp.Should().Be(1);
        permissions.ReferenceLock!.Action.Should().Be(PdfFieldLockAction.Include);
        permissions.ReferenceLock.Fields.Should().Equal("USGPOSignature");
        permissions.Lock.Should().NotBeNull();
        permissions.FieldLock.Should().NotBeNull();
        permissions.UsageRights.Should().BeNull();
        permissions.LockDisagrees.Should().BeFalse("its field's lock and its transform lock the same field");
    }

    [Fact]
    public void Docusigns_seal_locks_every_field_and_records_its_legacy_digest_unverified()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf"));

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.DocMdp.Should().BeNull("an approval signature grants no access permission");
        permissions.ReferenceLock!.Action.Should().Be(PdfFieldLockAction.All);
        permissions.FieldLock!.Action.Should().Be(PdfFieldLockAction.All);
        permissions.LegacyDigestMethod.Should().Be("MD5");
    }

    [Fact]
    public void Usage_rights_keep_their_transform_parameters()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf"));

        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.Kind.Should().Be(PdfSignatureKind.UsageRights);
        signature.Permissions.UsageRights.Should().NotBeNull();
        signature.Permissions.DocMdp.Should().BeNull();
    }

    [Theory]
    [InlineData("", 2)]
    [InlineData("/P 1", 1)]
    [InlineData("/P 2", 2)]
    [InlineData("/P 3", 3)]
    [InlineData("/P 0", 1)]
    [InlineData("/P 4", 1)]
    [InlineData("/P /Two", 1)]
    [InlineData("/P 2.0", 1)]
    [InlineData("/P 9 0 R", 3)]
    [InlineData("/P null", 2)]
    [InlineData("/P 12 0 R", 2)]
    public void A_certifications_access_permission_is_2_when_absent_and_1_when_unreadable(string parameters, int expected)
    {
        var permissions = Read($"/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams {parameters} /V /1.2 >> >>]", "/Perms << /DocMDP 5 0 R >>");

        permissions.DocMdp.Should().Be(expected);
    }

    [Theory]
    [InlineData("", 2)]
    [InlineData("/TransformParams null", 2)]
    [InlineData("/TransformParams 9 0 R", 1)]
    [InlineData("/TransformParams (x)", 1)]
    [InlineData("/TransformParams 13 0 R", 2)]
    public void A_docmdp_transform_whose_parameters_are_no_dictionary_grants_the_least(string parameters, int expected)
    {
        Read($"/Reference [<< /TransformMethod /DocMDP {parameters} >>]", "/Perms << /DocMDP 5 0 R >>").DocMdp.Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/TransformParams (x)")]
    public void A_fieldmdp_transform_whose_parameters_cannot_be_read_locks_all(string parameters)
    {
        Read($"/Reference [<< /TransformMethod /FieldMDP {parameters} >>]").ReferenceLock!.Action.Should().Be(PdfFieldLockAction.All);
    }

    [Fact]
    public void A_certification_whose_docmdp_transform_is_missing_grants_the_least()
    {
        Read(string.Empty, "/Perms << /DocMDP 5 0 R >>").DocMdp.Should().Be(1);
    }

    [Fact]
    public void A_docmdp_transform_in_a_signature_perms_does_not_name_grants_nothing()
    {
        Read("/Reference [<< /TransformMethod /DocMDP /TransformParams << /P 1 >> >>]").DocMdp.Should().BeNull();
    }

    [Fact]
    public void An_approval_with_neither_lock_nor_rights_restricts_nothing()
    {
        var permissions = Read(string.Empty);

        permissions.Should().BeSameAs(PdfSignaturePermissions.None);
        permissions.DocMdp.Should().BeNull();
        permissions.FieldLock.Should().BeNull();
        permissions.LockDisagrees.Should().BeFalse();
    }

    [Theory]
    [InlineData("/Action /All", PdfFieldLockAction.All, "")]
    [InlineData("/Action /Include /Fields [(a) (b) (a)]", PdfFieldLockAction.Include, "a,b")]
    [InlineData("/Action /Exclude /Fields [(a) 7 /b (c)]", PdfFieldLockAction.Exclude, "a,c")]
    [InlineData("/Action /Include /Fields [(a) 7]", PdfFieldLockAction.All, "")]
    [InlineData("/Action /Lock /Fields [(a)]", PdfFieldLockAction.All, "")]
    [InlineData("/Fields [(a)]", PdfFieldLockAction.All, "")]
    [InlineData("/Action /Include", PdfFieldLockAction.All, "")]
    [InlineData("/Action /Exclude /Fields 7", PdfFieldLockAction.All, "")]
    [InlineData("/Action /Include /Fields []", PdfFieldLockAction.Include, "")]
    [InlineData("/Action /Exclude /Fields [8 0 R 10 0 R 10 0 R 9 0 R]", PdfFieldLockAction.Exclude, "y")]
    [InlineData("/Action /Include /Fields [10 0 R (y) 10 0 R]", PdfFieldLockAction.Include, "y")]
    [InlineData("/Action /Include /Fields 8 0 R", PdfFieldLockAction.Include, "x")]
    public void A_lock_is_read_with_an_unreadable_action_taken_as_all(string entries, PdfFieldLockAction action, string fields)
    {
        var fromField = Read(string.Empty, field: $"/Lock << /Type /SigFieldLock {entries} >>").Lock!;
        var fromReference = Read($"/Reference [<< /TransformMethod /FieldMDP /TransformParams << {entries} >> >>]").ReferenceLock!;

        foreach (var read in new[] { fromField, fromReference })
        {
            read.Action.Should().Be(action);
            string.Join(',', read.Fields).Should().Be(fields);
        }
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("/P 3", 3)]
    [InlineData("/P 7", 1)]
    [InlineData("/P null", null)]
    public void A_pdf_2_lock_carries_its_access_permission(string entries, int? expected)
    {
        Read(string.Empty, field: $"/Lock << /Action /All {entries} >>").Lock!.Permission.Should().Be(expected);
    }

    [Fact]
    public void A_fieldmdp_transform_carries_no_access_permission()
    {
        Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /All /P 1 >> >>]").ReferenceLock!.Permission.Should().BeNull();
    }

    [Theory]
    [InlineData("/Action /All", "/Action /Include /Fields [(a)]", PdfFieldLockAction.All, "", true)]
    [InlineData("/Action /Include /Fields [(a)]", "/Action /Include /Fields [(b) (a)]", PdfFieldLockAction.Include, "b,a", true)]
    [InlineData("/Action /Include /Fields [(a) (c)]", "/Action /Include /Fields [(b) (a)]", PdfFieldLockAction.Include, "a,c,b", true)]
    [InlineData("/Action /Exclude /Fields [(a) (b)]", "/Action /Exclude /Fields [(b) (c)]", PdfFieldLockAction.Exclude, "b", true)]
    [InlineData("/Action /Include /Fields [(a)]", "/Action /Exclude /Fields [(a) (b)]", PdfFieldLockAction.Exclude, "b", true)]
    [InlineData("/Action /Exclude /Fields [(a) (b)]", "/Action /Include /Fields [(a)]", PdfFieldLockAction.Exclude, "b", true)]
    [InlineData("/Action /Include /Fields [(a) (b)]", "/Action /Include /Fields [(b) (a)]", PdfFieldLockAction.Include, "a,b", false)]
    [InlineData("/Action /All", "/Action /All", PdfFieldLockAction.All, "", false)]
    [InlineData("/Action /Include /Fields [(a)]", "/Action /All", PdfFieldLockAction.All, "", true)]
    [InlineData("/Action /Exclude /Fields [(a)]", "/Action /All", PdfFieldLockAction.All, "", true)]
    [InlineData("/Action /Include /Fields [(c)]", "/Action /Exclude /Fields [(a)]", PdfFieldLockAction.Exclude, "a", true)]
    [InlineData("/Action /Include /Fields [(a) (x)]", "/Action /Exclude /Fields [(a) (b) (c)]", PdfFieldLockAction.Exclude, "b,c", true)]
    public void Where_lock_and_reference_disagree_the_union_of_what_they_lock_applies(
        string fieldLock, string referenceLock, PdfFieldLockAction action, string fields, bool disagree)
    {
        var permissions = Read($"/Reference [<< /TransformMethod /FieldMDP /TransformParams << {referenceLock} >> >>]", field: $"/Lock << {fieldLock} >>");

        permissions.FieldLock!.Action.Should().Be(action);
        string.Join(',', permissions.FieldLock.Fields).Should().Be(fields);
        permissions.LockDisagrees.Should().Be(disagree);
    }

    [Fact]
    public void The_union_keeps_the_stricter_access_permission()
    {
        Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /All >> >>]", field: "/Lock << /Action /All /P 2 >>")
            .FieldLock!.Permission.Should().Be(2);
        Read(string.Empty, field: "/Lock << /Action /All /P 3 >>").FieldLock!.Permission.Should().Be(3);
        Read(string.Empty, field: "/Lock << /Action /All /P 3 >>").LockDisagrees.Should().BeFalse("a lock declared once disagrees with none");
    }

    [Fact]
    public void A_reference_array_with_entries_of_other_shapes_is_read_past_them()
    {
        var permissions = Read("/Reference [(text) 9 0 R << /TransformMethod /UR3 /TransformParams << /Form [/Add] >> >> << /DigestMethod /MD5 >>]", "/Perms << /UR3 5 0 R >>");

        permissions.UsageRights.Should().NotBeNull();
        permissions.LegacyDigestMethod.Should().Be("MD5");
    }

    [Theory]
    [InlineData("/UR3", "/UR3", true)]
    [InlineData("/UR", "/UR", true)]
    [InlineData("/UR3", "", false)]
    [InlineData("/UR", "/UR3", true)]
    [InlineData("/UR3", "/UR", true)]
    [InlineData("/Other", "/UR3", false)]
    public void Usage_rights_are_those_of_the_signature_perms_names_for_them(string method, string permsKey, bool granted)
    {
        var perms = permsKey.Length == 0 ? string.Empty : $"/Perms << {permsKey} 5 0 R >>";

        var rights = Read($"/Reference [<< /TransformMethod {method} >>]", perms).UsageRights;

        if (granted)
        {
            rights.Should().NotBeNull("a usage-rights transform that writes no parameters still grants them").And.BeEmpty();
        }
        else
        {
            rights.Should().BeNull("an approval signature grants no usage rights, nor one whose reference names neither transform");
        }
    }

    [Fact]
    public void A_lock_many_fields_share_is_read_once()
    {
        // Every signature field names the same lock, and the lock the same long list: it is decoded once, not once a field.
        var fields = string.Join(' ', Enumerable.Range(20, 4).Select(number => $"{number} 0 R"));
        var builder = SignedFiles.Builder($"/AcroForm << /Fields [{fields}] >>")
            .WithObject(10, "(y)")
            .WithObject(11, "<< /Action /Include /Fields 12 0 R >>")
            .WithObject(12, $"[{string.Join(' ', Enumerable.Repeat("10 0 R", 1000))}]");

        foreach (var number in Enumerable.Range(20, 4))
        {
            builder.WithObject(number, $"<< /FT /Sig /T (f{number}) /V {number + 10} 0 R /Lock 11 0 R >>")
                .WithObject(number + 10, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        var locks = document.GetSignatures().Select(signature => signature.Permissions.Lock).ToList();

        locks.Should().HaveCount(4).And.AllSatisfy(read => read.Should().BeSameAs(locks[0]));
        locks[0]!.Fields.Should().Equal("y");
    }

    [Fact]
    public void Locks_that_share_a_fields_array_share_its_names_and_keep_their_own_action_and_permission()
    {
        var builder = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R 22 0 R] >>")
            .WithObject(12, "[(a) (b)]")
            .WithObject(13, "<< /Action /Include /Fields 12 0 R /P 3 >>");
        string[] locks = ["<< /Action /Exclude /Fields 12 0 R /P 1 >>", "13 0 R", "<< /Action /Include /Fields 12 0 R >>"];

        for (var i = 0; i < locks.Length; i++)
        {
            builder.WithObject(20 + i, $"<< /FT /Sig /T (f{i}) /V {30 + i} 0 R /Lock {locks[i]} >>")
                .WithObject(30 + i, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        var read = document.GetSignatures().Select(signature => signature.Permissions.Lock!).ToList();

        read.Select(item => (item.Action, item.Permission)).Should().Equal(
            (PdfFieldLockAction.Exclude, 1), (PdfFieldLockAction.Include, 3), (PdfFieldLockAction.Include, (int?)null));
        read[1].Fields.Should().BeSameAs(read[0].Fields).And.Equal("a", "b");
        read[2].Fields.Should().BeSameAs(read[0].Fields);
    }

    [Fact]
    public void A_reference_array_many_signatures_share_is_read_once_and_each_gets_its_own_union()
    {
        var builder = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] >>")
            .WithObject(12, "[<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(a)] >> >>]");

        for (var i = 0; i < 2; i++)
        {
            builder.WithObject(20 + i, $"<< /FT /Sig /T (f{i}) /V {30 + i} 0 R /Lock << /Action /Include /Fields [(f{i})] >> >>")
                .WithObject(30 + i, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference 12 0 R >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        var permissions = document.GetSignatures().Select(signature => signature.Permissions).ToList();

        permissions[1].ReferenceLock.Should().BeSameAs(permissions[0].ReferenceLock);
        permissions[0].FieldLock!.Fields.Should().Equal("f0", "a");
        permissions[1].FieldLock!.Fields.Should().Equal("f1", "a");
        permissions[0].LockDisagrees.Should().BeTrue();
    }

    [Fact]
    public void An_encrypted_documents_locked_field_names_are_withheld()
    {
        var bytes = SignedFiles.Builder(field: "<< /FT /Sig /T (S) /V 5 0 R /Lock << /Action /Include /Fields [(a)] >> >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(6, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>")
            .BuildClassic(1, trailerEntries: "/Encrypt 6 0 R /ID [<00> <00>]");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(bytes);

        var fieldLock = document.GetSignatures().Should().ContainSingle().Subject.Permissions.Lock!;

        fieldLock.Action.Should().Be(PdfFieldLockAction.All, "the fields an encrypted lock includes are unknown until they are decrypted");
        fieldLock.Fields.Should().BeEmpty();
    }

    [Fact]
    public void An_encrypted_documents_exclusion_names_no_field_and_so_locks_all()
    {
        var bytes = SignedFiles.Builder(field: "<< /FT /Sig /T (S) /V 5 0 R /Lock << /Action /Exclude /Fields [(a)] >> >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(6, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>")
            .BuildClassic(1, trailerEntries: "/Encrypt 6 0 R /ID [<00> <00>]");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(bytes);

        var fieldLock = document.GetSignatures().Should().ContainSingle().Subject.Permissions.Lock!;

        fieldLock.Action.Should().Be(PdfFieldLockAction.Exclude);
        fieldLock.Fields.Should().BeEmpty("excluding no field known, it locks every one");
    }

    [Theory]
    [InlineData("/Lock (x)", true)]
    [InlineData("/Lock 9 0 R", true)]
    [InlineData("/Lock null", false)]
    [InlineData("/Lock 12 0 R", false)]
    [InlineData("/Lock 13 0 R", false)]
    public void A_lock_that_is_no_dictionary_locks_all_and_a_null_one_none(string entry, bool locks)
    {
        var read = Read(string.Empty, field: entry).Lock;

        if (locks)
        {
            read!.Action.Should().Be(PdfFieldLockAction.All);
        }
        else
        {
            read.Should().BeNull();
        }
    }

    [Fact]
    public void One_dictionary_read_as_a_lock_and_as_a_transforms_parameters_keeps_its_permission_only_as_a_lock()
    {
        var permissions = Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams 11 0 R >>]", field: "/Lock 11 0 R", objects: (11, "<< /Action /All /P 2 >>"));

        permissions.Lock!.Permission.Should().Be(2);
        permissions.ReferenceLock!.Permission.Should().BeNull();
    }

    [Fact]
    public void A_reference_entry_many_signatures_share_is_read_once_and_so_is_their_union()
    {
        var builder = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] >>")
            .WithObject(11, "<< /Action /Include /Fields [(a)] >>")
            .WithObject(12, "<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(b)] >> >>");

        for (var i = 0; i < 2; i++)
        {
            builder.WithObject(20 + i, $"<< /FT /Sig /T (f{i}) /V {30 + i} 0 R /Lock 11 0 R >>")
                .WithObject(30 + i, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [12 0 R] >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        var permissions = document.GetSignatures().Select(signature => signature.Permissions).ToList();

        permissions[1].ReferenceLock.Should().BeSameAs(permissions[0].ReferenceLock);
        permissions[1].FieldLock.Should().BeSameAs(permissions[0].FieldLock);
        permissions[0].FieldLock!.Fields.Should().Equal("a", "b");
        permissions.Should().AllSatisfy(item => item.LockDisagrees.Should().BeTrue());
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public void What_the_unions_of_a_listing_read_is_bounded_by_what_one_object_may_hold(int signatures, bool reached)
    {
        // Five unions of 400 names, 8 bytes a name, reach a bound of 16,000 bytes that every object of the file keeps within.
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16_000 } }).Open(Unions(signatures));
        var last = document.GetSignatures()[^1].Permissions;

        if (reached)
        {
            last.FieldLock!.Action.Should().Be(PdfFieldLockAction.All, "past the bound what the locks lock is unknown");
            last.FieldLock.Permission.Should().Be(3);
            last.LockDisagrees.Should().BeTrue();
            document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
        }
        else
        {
            last.FieldLock!.Fields.Should().HaveCount(400);
            document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
        }
    }

    [Fact]
    public void A_union_equal_to_one_lock_keeps_that_locks_names()
    {
        var permissions = Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(a)] >> >>]", field: "/Lock << /Action /Include /Fields [(a) (b)] >>");

        permissions.FieldLock!.Fields.Should().BeSameAs(permissions.Lock!.Fields);
        permissions.LockDisagrees.Should().BeTrue();

        var other = Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(a) (b)] >> >>]", field: "/Lock << /Action /Include /Fields [(b)] >>");
        other.FieldLock!.Fields.Should().BeSameAs(other.ReferenceLock!.Fields);

        var common = Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Exclude /Fields [(a)] >> >>]", field: "/Lock << /Action /Exclude /Fields [(a) (b)] >>");
        common.FieldLock!.Fields.Should().BeSameAs(common.ReferenceLock!.Fields);

        var shared = Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Exclude /Fields [(a) (b)] >> >>]", field: "/Lock << /Action /Exclude /Fields [(a)] >>");
        shared.FieldLock!.Fields.Should().BeSameAs(shared.Lock!.Fields);
    }

    [Fact]
    public void Every_fieldmdp_transform_locks_and_their_union_is_the_references_lock()
    {
        Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(a)] >> >> << /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(b)] >> >>]")
            .ReferenceLock!.Fields.Should().Equal("a", "b");
        Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(a)] >> >> << /TransformMethod /FieldMDP /TransformParams << /Action /All >> >>]")
            .ReferenceLock!.Action.Should().Be(PdfFieldLockAction.All);
    }

    [Fact]
    public void A_lock_written_on_a_kid_that_inherits_the_signature_still_locks()
    {
        // The parent writes /FT /Sig and /V; its terminal kid writes the lock (#725).
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] >>", "<< /FT /Sig /T (P) /V 5 0 R /Kids [6 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(6, "<< /Parent 4 0 R /T (K) /Lock << /Action /Include /Fields [(a)] >> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.Lock!.Fields.Should().Equal("a");
        permissions.FieldLock!.Fields.Should().Equal("a");
    }

    [Fact]
    public void A_lock_of_a_field_naming_the_signature_through_a_reference_to_a_reference_still_locks()
    {
        // The second field names object 7, whose value is a reference to the dictionary the first field handed (#717, #725).
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(6, "<< /FT /Sig /T (Two) /V 7 0 R /Lock << /Action /Include /Fields [(a)] >> >>")
            .WithObject(7, "5 0 R")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Subject.Permissions.Lock!.Fields.Should().Equal("a");
    }

    [Fact]
    public void Fields_that_name_one_signature_lock_what_all_their_locks_lock()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R 22 0 R 23 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(a)] >> >>] >>")
            .WithObject(20, "<< /FT /Sig /T (f0) /V 5 0 R >>")
            .WithObject(21, "<< /FT /Sig /T (f1) /V 5 0 R /Lock << /Action /Include /Fields [(b)] >> >>")
            .WithObject(22, "<< /FT /Sig /T (f2) /V 5 0 R /Lock 30 0 R >>")
            .WithObject(23, "<< /FT /Sig /T (f3) /V 5 0 R /Lock null >>")
            .WithObject(30, "<< /Action /Include /Fields [(c) (b)] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.Lock!.Fields.Should().BeEquivalentTo(["b", "c"]);
        permissions.FieldLock!.Fields.Should().BeEquivalentTo(["a", "b", "c"]);
        permissions.LockDisagrees.Should().BeTrue();
    }

    [Theory]
    [InlineData("kids")]
    [InlineData("transforms")]
    public void A_lock_reached_many_times_is_weighed_against_the_unions_bound_once(string shape)
    {
        // One lock of ten names, 80 bytes against the bound, reached twenty times: weighed each time, it would pass the
        // bound of 1,000 bytes that every object of the file keeps within.
        var names = string.Join(' ', Enumerable.Range(0, 10).Select(index => $"(n{index})"));
        var kids = string.Join(' ', Enumerable.Range(40, 20).Select(number => $"{number} 0 R"));
        var builder = SignedFiles.Builder(
                "/AcroForm << /Fields [4 0 R] >>",
                shape == "kids" ? $"<< /FT /Sig /T (P) /V 5 0 R /Kids [{kids}] >>" : "<< /FT /Sig /T (P) /V 5 0 R >>")
            .WithObject(30, $"<< /Action /Include /Fields [{names}] >>")
            .WithObject(31, "<< /TransformMethod /FieldMDP /TransformParams 30 0 R >>")
            .WithObject(5, shape == "kids"
                ? "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>"
                : $"<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [{string.Join(' ', Enumerable.Repeat("31 0 R", 20))}] >>");

        foreach (var number in Enumerable.Range(40, 20))
        {
            builder.WithObject(number, $"<< /Parent 4 0 R /T (k{number}) /Lock 30 0 R >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 1_000 } }).Open(builder.BuildClassic(1));
        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        (shape == "kids" ? permissions.Lock : permissions.ReferenceLock)!.Fields.Should().HaveCount(10);
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
    }

    [Fact]
    public void Locks_written_apart_over_one_list_of_names_unite_weighing_nothing()
    {
        // Twenty locks, each its own object, share one /Fields of ten names: their unions read nothing new.
        var names = string.Join(' ', Enumerable.Range(0, 10).Select(index => $"(n{index})"));
        var fields = string.Join(' ', Enumerable.Range(40, 20).Select(number => $"{number} 0 R"));
        var builder = SignedFiles.Builder($"/AcroForm << /Fields [{fields}] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(29, $"[{names}]");

        foreach (var number in Enumerable.Range(40, 20))
        {
            var permission = number == 45 ? " /P 1" : string.Empty;
            builder.WithObject(number, $"<< /FT /Sig /T (f{number}) /V 5 0 R /Lock {number + 20} 0 R >>")
                .WithObject(number + 20, $"<< /Action /Include /Fields 29 0 R{permission} >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 1_000 } }).Open(builder.BuildClassic(1));
        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.Lock!.Fields.Should().HaveCount(10);
        permissions.Lock.Permission.Should().Be(1, "the stricter permission of the locks united is kept");
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
    }

    [Fact]
    public void A_lock_another_field_adds_can_settle_a_disagreement()
    {
        // The first field locks a; the transform locks a and b; the second field's lock of b makes the two agree.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(a) (b)] >> >>] >>")
            .WithObject(20, "<< /FT /Sig /T (f0) /V 5 0 R /Lock << /Action /Include /Fields [(a)] >> >>")
            .WithObject(21, "<< /FT /Sig /T (f1) /V 5 0 R /Lock << /Action /Include /Fields [(b)] >> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.Permissions.LockDisagrees.Should().BeFalse();
    }

    [Fact]
    public void The_unions_bound_reached_through_a_lock_another_field_adds_is_reported()
    {
        var names = string.Join(' ', Enumerable.Range(0, 60).Select(index => $"(n{index})"));
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(20, $"<< /FT /Sig /T (f0) /V 5 0 R /Lock << /Action /Include /Fields [(a) {names}] >> >>")
            .WithObject(21, $"<< /FT /Sig /T (f1) /V 5 0 R /Lock << /Action /Include /Fields [(b) {names}] >> >>")
            .BuildClassic(1);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 900 } }).Open(bytes);

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.Lock!.Action.Should().Be(PdfFieldLockAction.All, "past the bound what the locks lock is unknown");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
    }

    [Fact]
    public void A_kid_listed_twice_under_the_field_that_writes_the_signature_locks_once()
    {
        // Kid 6 is listed twice under the parent, which writes the value; the walk enters it once.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] >>", "<< /FT /Sig /T (P) /V 5 0 R /Kids [6 0 R 6 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(6, "<< /Parent 4 0 R /T (K) /Lock 30 0 R >>")
            .WithObject(30, "<< /Action /Include /Fields [(a)] >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        document.GetSignatures().Should().ContainSingle().Which.Permissions.Lock!.Fields.Should().Equal("a");
    }

    [Fact]
    public void A_lock_another_field_writes_as_a_reference_to_null_declares_none()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(20, "<< /FT /Sig /T (f0) /V 5 0 R /Lock << /Action /Include /Fields [(a)] >> >>")
            .WithObject(21, "<< /FT /Sig /T (f1) /V 5 0 R /Lock 30 0 R >>")
            .WithObject(30, "null")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.Lock!.Action.Should().Be(PdfFieldLockAction.Include);
        permissions.Lock.Fields.Should().Equal("a");
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[(a)]")]
    public void An_inclusion_and_an_exclusion_over_one_list_of_names_unite_to_locking_every_field(string names)
    {
        // The field's lock includes, the transform excludes, the same /Fields object: every field is locked.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] >>", "<< /FT /Sig /T (S) /V 5 0 R /Lock << /Action /Include /Fields 29 0 R >> >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Exclude /Fields 29 0 R >> >>] >>")
            .WithObject(29, names)
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.FieldLock!.Action.Should().Be(PdfFieldLockAction.Exclude);
        permissions.FieldLock.Fields.Should().BeEmpty();
        permissions.LockDisagrees.Should().BeTrue();
    }

    [Fact]
    public void An_inclusion_united_with_an_exclusion_over_one_empty_list_excludes_whatever_the_stricter_permission()
    {
        // The first field excludes, /P 3; the second includes the same empty /Fields, /P 1: every field is locked, under /P 1.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(20, "<< /FT /Sig /T (f0) /V 5 0 R /Lock << /Action /Exclude /Fields 29 0 R /P 3 >> >>")
            .WithObject(21, "<< /FT /Sig /T (f1) /V 5 0 R /Lock << /Action /Include /Fields 29 0 R /P 1 >> >>")
            .WithObject(29, "[]")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.Lock!.Action.Should().Be(PdfFieldLockAction.Exclude);
        permissions.Lock.Permission.Should().Be(1);
    }

    [Fact]
    public void A_lock_another_field_adds_that_holds_the_first_keeps_the_stricter_permission()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> >>")
            .WithObject(20, "<< /FT /Sig /T (f0) /V 5 0 R /Lock << /Action /Include /Fields [(a)] /P 1 >> >>")
            .WithObject(21, "<< /FT /Sig /T (f1) /V 5 0 R /Lock << /Action /Include /Fields [(a) (b)] /P 3 >> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);

        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        permissions.Lock!.Fields.Should().BeEquivalentTo(["a", "b"]);
        permissions.Lock.Permission.Should().Be(1, "the stricter permission of the locks united is kept");
    }

    [Theory]
    [InlineData("/Action /All")]
    [InlineData("/Action /Include /Fields [(n0) (n1) (n2) (n3) (n4) (n5) (n6) (n7) (n8) (n9)]")]
    [InlineData("/Action /Exclude /Fields [(n0) (n1) (n2) (n3) (n4)]")]
    [InlineData("/Action /Exclude /Fields [(n0) (n1) (n2) (n3) (n4) (n5) (n6) (n7) (n8) (n9)]")]
    [InlineData(null)]
    public void A_lock_many_fields_add_that_the_first_lock_already_holds_is_weighed_once(string? first)
    {
        // The first field's lock — lock 61 itself when none is given — already holds what lock 61 adds from twenty fields
        // more, the signature's transform locking one name besides: weighed at each, the unions would pass 1,000 bytes.
        var added = first switch
        {
            "/Action /Exclude /Fields [(n0) (n1) (n2) (n3) (n4)]" => "/Action /Exclude /Fields [(n0) (n1) (n2) (n3) (n4) (n5) (n6) (n7) (n8) (n9)]",
            "/Action /Exclude /Fields [(n0) (n1) (n2) (n3) (n4) (n5) (n6) (n7) (n8) (n9)]" => "/Action /Include /Fields [(x0) (x1) (x2) (x3) (x4) (x5) (x6) (x7) (x8) (x9)]",
            "/Action /All" => "/Action /Include /Fields [(n0) (n1) (n2) (n3) (n4) (n5) (n6) (n7) (n8) (n9)]",
            null => "/Action /Include /Fields [(n0) (n1) (n2) (n3) (n4) (n5) (n6) (n7) (n8) (n9)]",
            _ => "/Action /Include /Fields [(n0) (n1) (n2) (n3) (n4)]",
        };
        var fields = string.Join(' ', Enumerable.Range(20, 21).Select(number => $"{number} 0 R"));
        var builder = SignedFiles.Builder($"/AcroForm << /Fields [{fields}] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(r)] >> >>] >>")
            .WithObject(20, $"<< /FT /Sig /T (f20) /V 5 0 R /Lock {(first is null ? "61 0 R" : $"<< {first} >>")} >>")
            .WithObject(61, $"<< {added} >>");

        foreach (var number in Enumerable.Range(21, 20))
        {
            builder.WithObject(number, $"<< /FT /Sig /T (f{number}) /V 5 0 R /Lock 61 0 R >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 1_000 } }).Open(builder.BuildClassic(1));
        var permissions = document.GetSignatures().Should().ContainSingle().Subject.Permissions;

        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
        permissions.Lock!.Action.Should().Be(first is null || first.Contains("/Include", StringComparison.Ordinal) ? PdfFieldLockAction.Include
            : first.Contains("/All", StringComparison.Ordinal) ? PdfFieldLockAction.All
            : PdfFieldLockAction.Exclude);
    }

    [Fact]
    public void A_union_another_signature_made_is_not_weighed_again_when_a_lock_another_field_adds_gives_it_back()
    {
        // Signature 6 unites lock 33, sixty names, with transform 31; signature 5 unites lock 32, thirty of them, with the
        // same transform, then with lock 33, which holds lock 32: the union of lock 33 and the transform is known already.
        // 488 + 248 + 720 bytes keep within 1,500; weighing that union again, 488 bytes more, would not.
        static string Names(int count) => string.Join(' ', Enumerable.Range(0, count).Select(index => $"(n{index})"));
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R 22 0 R] >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [31 0 R] >>")
            .WithObject(6, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [31 0 R] >>")
            .WithObject(20, "<< /FT /Sig /T (f20) /V 6 0 R /Lock 33 0 R >>")
            .WithObject(21, "<< /FT /Sig /T (f21) /V 5 0 R /Lock 32 0 R >>")
            .WithObject(22, "<< /FT /Sig /T (f22) /V 5 0 R /Lock 33 0 R >>")
            .WithObject(31, "<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(r)] >> >>")
            .WithObject(32, $"<< /Action /Include /Fields [{Names(30)}] >>")
            .WithObject(33, $"<< /Action /Include /Fields [{Names(60)}] >>")
            .BuildClassic(1);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 1_500 } }).Open(bytes);

        var signatures = document.GetSignatures();

        signatures.Should().HaveCount(2);
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
        signatures.Should().OnlyContain(signature => signature.Permissions.FieldLock!.Fields.Count == 61);
    }

    [Fact]
    public void Reference_entries_many_signatures_name_in_turn_are_each_read_once()
    {
        var builder = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] /SigFlags 3 >> /Perms << /DocMDP 30 0 R >>")
            .WithObject(12, "<< /TransformMethod /DocMDP /TransformParams << /P 3 >> /DigestMethod /MD5 >>")
            .WithObject(13, "<< /TransformMethod /Other >>");

        for (var i = 0; i < 2; i++)
        {
            builder.WithObject(20 + i, $"<< /FT /Sig /T (f{i}) /V {30 + i} 0 R >>")
                .WithObject(30 + i, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [13 0 R 12 0 R 13 0 R (x)] >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        var permissions = document.GetSignatures().Select(signature => signature.Permissions).ToList();

        permissions[0].DocMdp.Should().Be(3);
        permissions[1].DocMdp.Should().BeNull("only the signature /Perms names is a certification");
        permissions.Should().AllSatisfy(item => item.LegacyDigestMethod.Should().Be("MD5"));
    }

    [Fact]
    public void The_bound_on_what_unions_read_throws_when_the_caller_asked_for_it()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxObjectLength = 16_000 } }).Open(
            Unions(6));

        var listing = () => document.GetSignatures();

        listing.Should().Throw<Diagnostics.PdfLimitExceededException>();
    }

    /// <summary>
    /// A file of <paramref name="signatures"/> signatures, each uniting a lock of its own, 200 names, with a transform all
    /// share, 200 others: 400 names a union; then one signature for each of <paramref name="after"/>, uniting its field's
    /// lock with its own transform's.
    /// </summary>
    private static byte[] Unions(int signatures, params (string Lock, string Transform)[] after)
    {
        static string Names(string prefix) => string.Join(' ', Enumerable.Range(0, 200).Select(index => $"({prefix}{index})"));
        var fields = string.Join(' ', Enumerable.Range(20, signatures + after.Length).Select(number => $"{number} 0 R"));
        var builder = SignedFiles.Builder($"/AcroForm << /Fields [{fields}] >>")
            .WithObject(12, $"<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [{Names("b")}] >> >>");

        for (var i = 0; i < signatures; i++)
        {
            builder.WithObject(20 + i, $"<< /FT /Sig /T (f{i}) /V {40 + i} 0 R /Lock << /P 3 /Action /Include /Fields [{Names($"{i}_")}] >> >>")
                .WithObject(40 + i, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [12 0 R] >>");
        }

        for (var i = signatures; i < signatures + after.Length; i++)
        {
            var (fieldLock, transform) = after[i - signatures];
            builder.WithObject(20 + i, $"<< /FT /Sig /T (f{i}) /V {40 + i} 0 R /Lock << {fieldLock} >> >>")
                .WithObject(40 + i, $"<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [<< /TransformMethod /FieldMDP /TransformParams << {transform} >> >>] >>");
        }

        return builder.BuildClassic(1);
    }

    [Fact]
    public void Usage_rights_are_read_from_the_transform_of_their_own_kind()
    {
        Read("/Reference [<< /TransformMethod /UR /TransformParams << /Legacy true >> >> << /TransformMethod /UR3 /TransformParams << /Form [/Add] >> >>]", "/Perms << /UR3 5 0 R >>")
            .UsageRights!.ContainsKey(PdfName.Get("Form")).Should().BeTrue();
    }

    [Fact]
    public void A_certification_read_through_an_indirect_reference_array_finds_its_entry_again()
    {
        Read("/Reference 11 0 R", "/Perms << /DocMDP 5 0 R >>", objects: (11, "[<< /TransformMethod /Other >> << /TransformMethod /DocMDP /TransformParams << /P 3 >> >>]"))
            .DocMdp.Should().Be(3);
    }

    [Fact]
    public void A_certification_whose_reference_holds_no_docmdp_transform_grants_the_least()
    {
        Read("/Reference [<< /TransformMethod /Other >>]", "/Perms << /DocMDP 5 0 R >>").DocMdp.Should().Be(1);
    }

    [Theory]
    [InlineData("/DocMDP", "/DocMDP")]
    [InlineData("/UR3", "/UR3")]
    [InlineData("/UR", "/UR")]
    public void Only_the_first_entry_of_a_transform_is_read(string method, string permsKey)
    {
        var permissions = Read(
            $"/Reference [<< /TransformMethod {method} /TransformParams << /P 3 /First true >> >> << /TransformMethod {method} /TransformParams << /P 1 /Second true >> >>]",
            $"/Perms << {permsKey} 5 0 R >>");

        if (method == "/DocMDP")
        {
            permissions.DocMdp.Should().Be(3);
        }
        else
        {
            permissions.UsageRights!.ContainsKey(PdfName.Get("First")).Should().BeTrue();
        }
    }

    [Fact]
    public void A_reference_that_only_records_a_legacy_digest_is_kept()
    {
        Read("/Reference [<< /TransformMethod /Other /DigestMethod /MD5 >>]").LegacyDigestMethod.Should().Be("MD5");
    }

    [Fact]
    public void An_indirect_fieldmdp_entry_carries_no_access_permission()
    {
        Read("/Reference [11 0 R]", objects: (11, "<< /TransformMethod /FieldMDP /TransformParams << /Action /All /P 1 >> >>"))
            .ReferenceLock!.Permission.Should().BeNull();
    }

    [Fact]
    public void A_null_object_read_as_a_transforms_parameters_still_declares_no_lock()
    {
        var permissions = Read("/Reference [<< /TransformMethod /FieldMDP /TransformParams 13 0 R >>]", field: "/Lock 13 0 R");

        permissions.ReferenceLock!.Action.Should().Be(PdfFieldLockAction.All);
        permissions.Lock.Should().BeNull();
    }

    [Fact]
    public void Signatures_that_read_one_dictionary_as_a_lock_and_as_parameters_each_keep_the_permission_only_as_a_lock()
    {
        var builder = SignedFiles.Builder("/AcroForm << /Fields [20 0 R 21 0 R] >>")
            .WithObject(11, "<< /Action /All /P 2 >>");

        for (var i = 0; i < 2; i++)
        {
            builder.WithObject(20 + i, $"<< /FT /Sig /T (f{i}) /V {30 + i} 0 R /Lock 11 0 R >>")
                .WithObject(30 + i, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> /Reference [<< /TransformMethod /FieldMDP /TransformParams 11 0 R >>] >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        var permissions = document.GetSignatures().Select(signature => signature.Permissions).ToList();

        permissions.Should().HaveCount(2).And.AllSatisfy(item =>
        {
            item.Lock!.Permission.Should().Be(2);
            item.ReferenceLock!.Permission.Should().BeNull();
        });
    }

    [Fact]
    public void The_unions_bound_is_reached_by_the_first_name_past_it()
    {
        // Five unions of 400 names weigh 16,000 bytes, one past a bound of 15,999.
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 15_999 } }).Open(Unions(5));

        document.GetSignatures()[^1].Permissions.FieldLock!.Action.Should().Be(PdfFieldLockAction.All);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
    }

    [Fact]
    public void Past_the_unions_bound_every_union_of_names_locks_all_and_is_reported_once()
    {
        // Six unions of 400 names pass a bound of 16,800 bytes, 2,100 names, with 100 names left; then a union of no name, and
        // one of a single name.
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16_800 } }).Open(
            Unions(6, ("/Action /All", "/Action /All"), ("/Action /Include /Fields [(z)]", "/Action /Include /Fields []")));
        var permissions = document.GetSignatures().Select(signature => signature.Permissions).ToList();

        permissions[6].FieldLock!.Action.Should().Be(PdfFieldLockAction.All);
        permissions[6].LockDisagrees.Should().BeFalse("two locks of all fields read no name, and are united past the bound");
        permissions[7].FieldLock!.Action.Should().Be(PdfFieldLockAction.All, "past the bound a union of names locks every field");
        permissions[7].LockDisagrees.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObject);
    }

    [Theory]
    [InlineData("entries")]
    [InlineData("names")]
    [InlineData("null locks")]
    [InlineData("reference arrays")]
    public void What_signatures_share_is_read_once_a_listing_whatever_the_reader_let_go(string shared)
    {
        // Object 14 lies in one object stream, the 195 fillers between its uses in the other: read again once the reader's
        // cache let go of it, it would decode its stream again, past a guard of one pass, three times over.
        static string Fillers(int from) => string.Join(' ', Enumerable.Range(0, 65).Select(index => $"{from + (2 * index)} 0 R"));
        var members = new List<(int Number, string Body)>();
        string catalog;

        for (var index = 0; index < 195; index++)
        {
            members.Add((101 + (2 * index), shared is "names" or "reference arrays" ? $"(f{index})" : "1"));
        }

        switch (shared)
        {
            case "entries":
                members.Add((14, "<< /TransformMethod /Other /DigestMethod /MD5 >>"));
                members.Add((12, $"<< /FT /Sig /T (S) /V << /Type /Sig /Reference [14 0 R {Fillers(101)} 14 0 R {Fillers(231)} 14 0 R {Fillers(361)} 14 0 R] >> >>"));
                catalog = "/AcroForm << /Fields [12 0 R] >>";
                break;
            case "names":
                members.Add((14, "(a)"));
                members.Add((12, $"<< /FT /Sig /T (S) /V << /Type /Sig >> /Lock << /Action /Exclude /Fields [14 0 R {Fillers(101)} 14 0 R {Fillers(231)} 14 0 R {Fillers(361)} 14 0 R] >> >>"));
                catalog = "/AcroForm << /Fields [12 0 R] >>";
                break;
            case "reference arrays":
                // A certification's entry is read again from its array; an approval's is not read at all.
                members.Add((14, "[<< /TransformMethod /DocMDP /TransformParams << /P 2 >> >>]"));

                for (var field = 0; field < 3; field++)
                {
                    members.Add((13 + (2 * field), $"<< /FT /Sig /T (f{field}) /V << /Type /Sig /Reference 14 0 R >> /Lock << /Action /Exclude /Fields [{Fillers(101 + (130 * field))}] >> >>"));
                }

                catalog = "/AcroForm << /Fields [13 0 R 15 0 R 17 0 R] >>";
                break;
            default:
                members.Add((14, "null"));

                for (var field = 0; field < 3; field++)
                {
                    members.Add((13 + (2 * field), $"<< /FT /Sig /T (f{field}) /V << /Type /Sig /Reference [{Fillers(101 + (130 * field))}] >> /Lock 14 0 R >>"));
                }

                catalog = "/AcroForm << /Fields [13 0 R 15 0 R 17 0 R] >>";
                break;
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } }).Open(
            Interleaved(catalog, [.. members]));

        var permissions = document.GetSignatures().Select(signature => signature.Permissions).ToList();

        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCodes.LimitObjectStreamDecodes);
        permissions.Should().NotBeEmpty();
    }

    /// <summary>
    /// A file whose catalog, object 1, holds <paramref name="catalogEntries"/>, and whose <paramref name="members"/>, numbered
    /// 3 to 999, lie in turn in two object streams of 17 MB each, which the reader cannot keep together — an odd number in
    /// one, an even number in the other: a walk that read an object again once the reader let go of its stream would
    /// decode that stream again.
    /// </summary>
    private static byte[] Interleaved(string catalogEntries, (int Number, string Body)[] members)
    {
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, $"<< /Type /Catalog /Pages 2 0 R {catalogEntries} >>");
        var tree = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var odd = members.Where(member => member.Number % 2 == 1).ToArray();
        var even = members.Where(member => member.Number % 2 == 0).ToArray();
        var oddAt = file.PaddedObjectStream(1001, odd, Decoded);
        var evenAt = file.PaddedObjectStream(1002, even, Decoded);
        file.CompressedCrossReferenceStream(
            1003,
            1004,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                1001 => (1, oddAt, 0),
                1002 => (1, evenAt, 0),
                _ when Array.FindIndex(odd, member => member.Number == number) is >= 0 and var at => (2, 1001, at),
                _ when Array.FindIndex(even, member => member.Number == number) is >= 0 and var at => (2, 1002, at),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>The permissions of a signature, object 5, whose dictionary holds <paramref name="entries"/>.</summary>
    private static PdfSignaturePermissions Read(string entries, string catalogEntries = "", string field = "", (int Number, string Body)? objects = null)
    {
        var bytes = SignedFiles.Builder($"/AcroForm << /Fields [4 0 R] >> {catalogEntries}", $"<< /FT /Sig /T (S) /V 5 0 R {field} >>")
            .WithObject(5, $"<< /Type /Sig /ByteRange [0 1 2 3] /Contents <3082> {entries} >>")
            .WithObject(8, "[(x)]")
            .WithObject(9, "3")
            .WithObject(10, "(y)")
            .WithObject(objects?.Number ?? 13, objects?.Body ?? "null")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        return document.GetSignatures().Should().ContainSingle().Subject.Permissions;
    }
}
