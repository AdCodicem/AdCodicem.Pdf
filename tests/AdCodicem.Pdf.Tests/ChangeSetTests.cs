using System.Diagnostics;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The change set and the read-only objects (ADR 59): what a document reads from its file refuses a change, an edit is
/// recorded on the document instead, the document and every reference read from it read the edit whatever the cache lets
/// go, and the reader's structure reads and a validation read the file (#603, #310, #615).
/// </summary>
public class ChangeSetTests
{
    private const string Invoice = "documents/invoice/reportlab-invoice.pdf";
    private const string Journal = "documents/stress/reportlab-journal-1000-pages.pdf";

    private static readonly PdfName Loop = PdfName.Get("Loop");
    private static readonly PdfName Edited = PdfName.Get("Edited");

    [Fact]
    public void Restating_no_object_leaves_the_highest_number_where_it_was()
    {
        var changes = new PdfChangeSet();

        changes.Restate([]);

        changes.HighestNumber.Should().Be(0);
        changes.IsEmpty.Should().BeTrue();
        changes.Restate([3, 9]);
        changes.HighestNumber.Should().Be(9);
        changes.IsEmpty.Should().BeFalse("the objects restated are written");
        changes.Holds(9).Should().BeTrue();
        changes.Holds(4).Should().BeFalse();
    }

    [Fact]
    public void Every_container_a_document_reads_from_its_file_is_read_only()
    {
        using var document = new PdfReader().Open(Corpus.PathOf(Invoice));
        var containers = 0;

        document.Trailer.IsReadOnly.Should().BeTrue();
        document.Catalog!.IsReadOnly.Should().BeTrue();

        foreach (var number in document.ObjectNumbers)
        {
            var pending = new Stack<PdfObject>();
            pending.Push(document.GetObject(number));

            while (pending.TryPop(out var value))
            {
                switch (value)
                {
                    case PdfStream stream:
                        pending.Push(stream.Dictionary);
                        break;
                    case PdfDictionary dictionary:
                        dictionary.IsReadOnly.Should().BeTrue();
                        containers++;

                        foreach (var (_, entry) in dictionary)
                        {
                            pending.Push(entry);
                        }

                        break;
                    case PdfArray array:
                        array.IsReadOnly.Should().BeTrue();
                        containers++;

                        foreach (var item in array)
                        {
                            pending.Push(item);
                        }

                        break;
                }
            }
        }

        containers.Should().BeGreaterThan(10);
        new PdfDictionary().IsReadOnly.Should().BeFalse();
        new PdfArray().IsReadOnly.Should().BeFalse();
    }

    [Fact]
    public void Changing_a_container_read_from_a_file_fails_with_a_message_that_names_SetObject()
    {
        using var document = new PdfReader().Open(Corpus.PathOf(Invoice));
        var catalog = document.Catalog!;
        var array = FirstReadArray(document);
        var stream = FirstReadStream(document);
        var value = PdfInteger.Create(1);

        Action[] changes =
        [
            () => catalog.Set(Edited, value),
            () => catalog.Remove(PdfName.Type),
            () => stream.Dictionary.Set(PdfName.Length, value),
            () => array.Add(value),
            () => array.Insert(0, value),
            () => array.Set(0, value),
            () => array.RemoveAt(0),
            () => array.Clear(),
        ];

        foreach (var change in changes)
        {
            FluentActions.Invoking(change).Should().Throw<InvalidOperationException>()
                .WithMessage("*Clone()*PdfDocument.SetObject*");
        }

        catalog.ContainsKey(PdfName.Type).Should().BeTrue();
        catalog.ContainsKey(Edited).Should().BeFalse();
        document.Catalog!.ContainsKey(Edited).Should().BeFalse();
    }

    [Theory]
    [InlineData("read")]
    [InlineData("edited")]
    [InlineData("rebuilt")]
    public void A_change_to_the_trailer_is_refused_naming_SetInfo_not_SetObject(string shape)
    {
        // No object holds the trailer, so SetObject cannot record it: SetInfo changes its /Info, and the save the rest (#667).
        using var document = new PdfReader().Open(shape == "rebuilt"
            ? new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
                .BuildClassic(rootNumber: 1, offsetError: 100_000)
            : SmallDocument());

        if (shape == "edited")
        {
            document.SetInfo(new PdfDictionary());
        }
        else if (shape == "rebuilt")
        {
            document.RemoveObject(new PdfObjectId(2));
            document.WasRepaired.Should().BeTrue();
        }

        var trailer = document.Trailer;
        var value = PdfInteger.Create(1);

        foreach (var change in new Action[] { () => trailer.Set(Edited, value), () => trailer.Remove(PdfName.Root) })
        {
            var refusal = FluentActions.Invoking(change).Should().Throw<InvalidOperationException>().Which;
            refusal.Message.Should().Be(
                "This trailer was read from a document and is read-only, and no object holds it: change its /Info with PdfDocument.SetInfo or RemoveInfo; a save writes its other entries.");
        }

        trailer.ContainsKey(Edited).Should().BeFalse();
        trailer.ContainsKey(PdfName.Root).Should().BeTrue();
    }

    [Fact]
    public void A_clone_of_the_trailer_is_writable_and_refuses_nothing()
    {
        using var document = new PdfReader().Open(SmallDocument());

        var clone = document.Trailer.Clone();
        clone.Set(Edited, PdfBoolean.True);

        clone.IsReadOnly.Should().BeFalse();
        document.Trailer.ContainsKey(Edited).Should().BeFalse();
    }

    [Fact]
    public void A_clone_copies_the_direct_containers_and_keeps_references_streams_and_scalars()
    {
        var reference = new PdfReference(new PdfObjectId(7));
        var stream = new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(new byte[] { 1, 2 }));
        var name = PdfName.Get("Value");
        var inner = new PdfDictionary();
        inner.Set(name, new PdfArray([reference, PdfInteger.Create(3)]));
        var original = new PdfDictionary();
        original.Set(PdfName.Get("Inner"), inner);
        original.Set(PdfName.Get("Ref"), reference);
        original.Set(PdfName.Get("Stream"), stream);
        original.Set(name, name);

        var clone = original.Clone();

        clone.Should().NotBeSameAs(original);
        clone.IsReadOnly.Should().BeFalse();
        clone.Keys.Should().Equal(original.Keys);
        var innerClone = (PdfDictionary)clone[PdfName.Get("Inner")]!;
        innerClone.Should().NotBeSameAs(inner);
        var arrayClone = (PdfArray)innerClone[name]!;
        ReferenceEquals(arrayClone, inner[name]).Should().BeFalse();
        arrayClone.Should().Equal(reference, PdfInteger.Create(3));
        arrayClone[0].Should().BeSameAs(reference);
        clone[PdfName.Get("Ref")].Should().BeSameAs(reference);
        clone[PdfName.Get("Stream")].Should().BeSameAs(stream);
        clone[name].Should().BeSameAs(name);

        arrayClone.Add(PdfBoolean.True);
        ((PdfArray)inner[name]!).Count.Should().Be(2, "a change to the copy leaves the original as it was");
    }

    [Fact]
    public void A_clone_of_a_read_container_is_writable_down_to_its_deepest_direct_container()
    {
        using var document = new PdfReader().Open(Corpus.PathOf(Invoice));
        var page = PageOf(document);

        var clone = page.Clone();

        clone.IsReadOnly.Should().BeFalse();
        page.IsReadOnly.Should().BeTrue();
        var mediaBox = (PdfArray)clone[PdfName.Get("MediaBox")]!;
        mediaBox.IsReadOnly.Should().BeFalse();
        ReferenceEquals(mediaBox, page[PdfName.Get("MediaBox")]).Should().BeFalse();
        clone[PdfName.Get("Parent")].Should().BeSameAs(page[PdfName.Get("Parent")]);
        mediaBox.Set(0, PdfInteger.Create(10));
        ((PdfArray)page[PdfName.Get("MediaBox")]!)[0].Should().NotBe(PdfInteger.Create(10));
    }

    [Fact]
    public void A_copy_to_extend_costs_its_references_and_leaves_what_it_copies_as_it_was()
    {
        var held = new PdfDictionary();
        var original = new PdfArray(Enumerable.Range(0, 1_000).Select(PdfObject (_) => PdfInteger.Create(1)).Append(held)) { IsCut = true };
        var item = PdfInteger.Create(2);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var copy = original.CloneToExtend();
        copy.Add(item);
        copy.Insert(0, item);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(10_000, "eight bytes a reference, and nothing for what they lead to");
        copy.Should().HaveCount(1_003);
        copy[^2].Should().BeSameAs(held);
        copy.IsCut.Should().BeTrue();
        original.Should().HaveCount(1_001);
        original[0].Should().NotBeSameAs(item);
    }

    [Fact]
    public void A_copy_to_extend_of_a_read_array_is_writable_down_to_what_it_holds()
    {
        var read = PdfArray.CreateReadOnly();
        read.AddEntry(PdfDictionary.CreateReadOnly());

        var copy = read.CloneToExtend();

        copy.IsReadOnly.Should().BeFalse();
        copy[0].Should().BeOfType<PdfDictionary>().Which.IsReadOnly.Should().BeFalse();
    }

    [Fact]
    public void A_clone_without_an_entry_has_every_other_those_below_included()
    {
        var name = PdfName.Get("Without");
        var below = new PdfDictionary();
        below.Set(name, PdfBoolean.True);
        var original = new PdfDictionary();
        original.Set(name, new PdfArray());
        original.Set(PdfName.Kids, below);

        var clone = original.CloneWithout(name);

        clone.Keys.Should().Equal(PdfName.Kids);
        clone.GetDictionary(PdfName.Kids)!.ContainsKey(name).Should().BeTrue();
        original.ContainsKey(name).Should().BeTrue();
    }

    [Fact]
    public void A_clone_keeps_a_container_held_twice_held_twice_and_one_that_holds_itself_holding_itself()
    {
        var shared = new PdfArray([PdfInteger.Create(1)]);
        var loop = new PdfArray();
        loop.Add(loop);
        loop.Add(shared);
        loop.Add(shared);

        var clone = loop.Clone();

        clone[0].Should().BeSameAs(clone);
        clone[1].Should().NotBeSameAs(shared);
        clone[2].Should().BeSameAs(clone[1]);

        var dictionary = new PdfDictionary();
        dictionary.Set(Loop, dictionary);
        var dictionaryClone = dictionary.Clone();
        dictionaryClone[Loop].Should().BeSameAs(dictionaryClone);
    }

    [Fact]
    public void A_clone_follows_a_nesting_far_deeper_than_a_threads_stack_without_recursion()
    {
        var root = new PdfArray();
        var current = root;

        for (var depth = 0; depth < 200_000; depth++)
        {
            var next = new PdfArray();
            current.Add(next);
            current = next;
        }

        var clone = root.Clone();

        var copied = 0;
        PdfObject walk = clone;

        while (walk is PdfArray { Count: 1 } array)
        {
            array.IsReadOnly.Should().BeFalse();
            walk = array[0];
            copied++;
        }

        copied.Should().Be(200_000);
    }

    [Fact]
    public void An_array_built_from_items_refuses_a_null_item_naming_its_index()
    {
        FluentActions.Invoking(() => new PdfArray([PdfInteger.Create(1), null!]))
            .Should().Throw<ArgumentException>().WithParameterName("items").WithMessage("*index 1*");
        FluentActions.Invoking(() => new PdfArray((IEnumerable<PdfObject>)null!))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void An_edit_survives_the_eviction_of_its_object_from_a_small_cache()
    {
        const int Objects = 10_050;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 3; number <= Objects; number++)
        {
            builder.WithObject(number, $"<< /N {number} /A [{number} 1] >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(rootNumber: 1));
        var catalog = document.Catalog!.Clone();
        catalog.Set(Edited, PdfBoolean.True);
        document.SetObject(new PdfObjectId(1), catalog);

        for (var number = 3; number <= Objects; number++)
        {
            ((PdfDictionary)document.GetObject(number))[PdfName.Get("N")].AsInteger().Should().Be(number);
        }

        document.GetObject(new PdfObjectId(1)).Should().BeSameAs(catalog);
        document.GetObject(1).Should().BeSameAs(catalog);
        document.Catalog.Should().BeSameAs(catalog);
        ((PdfReference)document.Trailer[PdfName.Root]!).Resolve().Should().BeSameAs(catalog);
    }

    [Fact]
    public void A_set_object_reads_under_its_generation_and_null_under_another()
    {
        using var document = new PdfReader().Open(SmallDocument());
        var value = PdfString.FromText("new");

        document.SetObject(new PdfObjectId(3, 1), value);

        document.GetObject(new PdfObjectId(3, 1)).Should().BeSameAs(value);
        document.GetObject(new PdfObjectId(3, 0)).Should().BeSameAs(PdfNull.Instance);
        document.GetObject(3).Should().BeSameAs(value);
        document.Diagnostics.Contains(PdfDiagnosticCode.ObjectGenerationMismatch).Should().BeFalse();

        document.SetObject(new PdfObjectId(3), PdfInteger.Create(5));
        document.GetObject(new PdfObjectId(3)).Should().Be(PdfInteger.Create(5));
    }

    [Fact]
    public void An_added_object_takes_the_number_after_the_highest_and_resolves_through_the_document()
    {
        using var document = new PdfReader().Open(SmallDocument());
        var first = new PdfDictionary();

        var reference = document.AddObject(first);
        var second = document.AddObject(PdfInteger.Create(2));

        reference.Id.Should().Be(new PdfObjectId(4));
        second.Id.Should().Be(new PdfObjectId(5));
        reference.Source.Should().NotBeNull();
        reference.Resolve().Should().BeSameAs(first);
        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(first);

        document.SetObject(new PdfObjectId(10), PdfBoolean.True);
        document.AddObject(PdfBoolean.False).Id.Number.Should().Be(11, "a number the caller set is not given again");

        document.RemoveObject(new PdfObjectId(11));
        document.AddObject(PdfBoolean.False).Id.Number.Should().Be(12, "a number given is never given again");
    }

    [Fact]
    public void An_added_object_is_numbered_past_a_number_set_before_the_first_addition()
    {
        using var document = new PdfReader().Open(SmallDocument());

        document.SetObject(new PdfObjectId(40), PdfBoolean.True);

        document.AddObject(PdfBoolean.False).Id.Number.Should().Be(41);
    }

    [Fact]
    public void An_added_object_is_numbered_past_the_free_entries_of_the_file()
    {
        // The table's rows run to 6, objects 4 and 5 free: a new object takes 7, past the free rows, not 4.
        var text = Encoding.ASCII.GetString(SmallDocument());
        var rows = "0000000000 00000 f \n0000000000 00000 f \n0000000000 00000 f \n";
        text = text.Replace("xref\n0 4\n", "xref\n0 7\n", StringComparison.Ordinal);
        text = text.Replace("trailer", rows + "trailer", StringComparison.Ordinal).Replace("/Size 4", "/Size 7", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(text));
        document.ObjectNumbers.Should().Contain(6);

        document.AddObject(PdfBoolean.True).Id.Number.Should().Be(7);
    }

    [Fact]
    public void The_first_edit_settles_the_index_so_no_rebuild_after_it_reads_an_edit()
    {
        // Every row lies past the end of the file: the first edit rebuilds the index from the file, before it records anything. The
        // catalog it then removes stays removed: no later read rebuilds the index and searches for another catalog.
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Type /Catalog /Pages 2 0 R /Stale true >>")
            .BuildClassic(rootNumber: 1, offsetError: 100_000));

        document.RemoveObject(new PdfObjectId(1));

        document.WasRepaired.Should().BeTrue();
        document.Trailer.IsReadOnly.Should().BeTrue("the trailer a rebuild makes is read-only too");
        document.GetObject(2).Should().BeOfType<PdfDictionary>();
        document.GetObject(3).Should().BeOfType<PdfDictionary>();
        document.Catalog.Should().BeNull();
        ((PdfReference)document.Trailer[PdfName.Root]!).Id.Number.Should().Be(1);
        document.Diagnostics.Contains(PdfDiagnosticCode.TrailerRootRecovered).Should().BeFalse();
    }

    [Fact]
    public void An_info_set_after_a_rebuild_is_set_on_the_rebuilt_trailer()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildClassic(rootNumber: 1, offsetError: 100_000));
        var info = new PdfDictionary();

        document.SetInfo(info);

        document.WasRepaired.Should().BeTrue();
        document.Info.Should().BeSameAs(info);
        document.Catalog!.GetName(PdfName.Type).Should().Be(PdfName.Catalog);
    }

    [Fact]
    public void A_first_edit_whose_settling_reaches_a_guard_records_nothing_and_the_next_records()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxIndexEntries = 8 } }).Open(GuardedRebuild());
        var catalog = new PdfDictionary();

        FluentActions.Invoking(() => document.SetObject(new PdfObjectId(1), catalog)).Should().Throw<PdfLimitExceededException>();

        document.Changes.Should().BeNull();
        document.Catalog.Should().NotBeSameAs(catalog);
        document.SetObject(new PdfObjectId(1), catalog);
        document.Catalog.Should().BeSameAs(catalog);
    }

    [Fact]
    public void A_validation_that_throws_leaves_the_document_reading_its_change_set_after_it()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxIndexEntries = 8 } }).Open(GuardedRebuild());

        FluentActions.Invoking(() => new PdfValidator().Validate(document)).Should().Throw<PdfLimitExceededException>();

        var catalog = new PdfDictionary();
        document.SetObject(new PdfObjectId(1), catalog);
        document.Catalog.Should().BeSameAs(catalog);
    }

    [Fact]
    public void Setting_the_info_of_a_document_whose_info_names_its_catalog_adds_a_dictionary_and_leaves_the_catalog()
    {
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(SmallDocument())
            .Replace("/Root 1 0 R >>", "/Root 1 0 R /Info 1 0 R >>", StringComparison.Ordinal));
        using var document = new PdfReader().Open(bytes);
        var catalog = document.Catalog;
        var info = new PdfDictionary();

        document.SetInfo(info);

        document.Catalog.Should().BeSameAs(catalog);
        document.Info.Should().BeSameAs(info);
        ((PdfReference)document.Trailer[PdfName.Info]!).Id.Number.Should().Be(4);
    }

    [Theory]
    [InlineData("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Title (T) >>", true)]
    [InlineData("<< /Parent 2 0 R /MediaBox [0 0 612 792] /Title (T) >>", true)]
    [InlineData("<< /Kids [] /Count 0 /Title (T) >>", true)]
    [InlineData("<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Title (T) >>", true)]
    [InlineData("<< /Title (T) /Author (A) >>", false)]
    [InlineData("<< /Title (T) /Type (manual) /Parent (P) /Kids (K) >>", false)]
    [InlineData("<< /Title (T) /Type 3 0 R >>", false)]
    public void Setting_the_info_replaces_an_information_dictionary_and_adds_one_beside_another_object_the_info_names(string body, bool other)
    {
        // A damaged file's /Info can name a page, or another object of the document: SetInfo replaces only a dictionary an
        // information dictionary could be, one with no name /Type, dictionary /Parent or array /Kids (#667). Acrobat PDFMaker
        // writes a custom property /Type as text; a /Type that refers to the dictionary itself is no name either.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, body)
            .BuildClassic(1, trailerEntries: "/Info 3 0 R");
        using var document = new PdfReader().Open(bytes);
        var named = document.GetObject(new PdfObjectId(3));
        var info = new PdfDictionary();

        document.SetInfo(info);

        document.Info.Should().BeSameAs(info);
        ((PdfReference)document.Trailer[PdfName.Info]!).Id.Number.Should().Be(other ? 4 : 3);
        document.Changes!.InfoChanged.Should().Be(other);

        if (other)
        {
            document.GetObject(new PdfObjectId(3)).Should().BeSameAs(named, "the object the trailer named is left as it is");
            var output = new MemoryStream();
            document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
            using var updated = new PdfReader().Open(output.ToArray());
            updated.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfDictionary>().Which.ContainsKey(PdfName.Get("Title")).Should().BeTrue();
            ((PdfReference)updated.Trailer[PdfName.Info]!).Id.Number.Should().Be(4);
        }
    }

    [Theory]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf")]
    [InlineData("vendor/opf-format-corpus/distiller505-va-portland-adjuvant-guidelines.pdf")]
    public void Setting_the_info_of_an_acrobat_file_with_a_type_property_replaces_its_information_dictionary(string path)
    {
        // Acrobat PDFMaker and Distiller write the custom document property /Type into /Info as text (#667).
        using var document = new PdfReader().Open(Corpus.Read(path));
        var number = ((PdfReference)document.Trailer[PdfName.Info]!).Id.Number;
        document.Info!.Get(PdfName.Type).Should().BeOfType<PdfString>();
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Title"), PdfString.FromText("Edited"));

        document.SetInfo(info);
        document.SetInfo(info.Clone());

        ((PdfReference)document.Trailer[PdfName.Info]!).Id.Number.Should().Be(number);
        document.Changes!.InfoChanged.Should().BeFalse("the object /Info names takes the new dictionary");
    }

    [Fact]
    public void Setting_the_info_of_a_document_whose_info_names_no_dictionary_adds_one()
    {
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(SmallDocument())
            .Replace("/Root 1 0 R >>", "/Root 1 0 R /Info 9 0 R >>", StringComparison.Ordinal));
        using var document = new PdfReader().Open(bytes);
        var info = new PdfDictionary();

        document.SetInfo(info);

        document.Info.Should().BeSameAs(info);
        ((PdfReference)document.Trailer[PdfName.Info]!).Id.Number.Should().NotBe(9);
    }

    [Fact]
    public void A_removed_object_reads_as_null_through_a_reference_still_held_until_set_again()
    {
        using var document = new PdfReader().Open(SmallDocument());
        var pages = (PdfReference)document.Catalog![PdfName.Pages]!;

        document.RemoveObject(pages.Id);

        pages.Resolve().Should().BeSameAs(PdfNull.Instance);
        document.GetObject(pages.Id.Number).Should().BeSameAs(PdfNull.Instance);
        document.Catalog!.GetDictionary(PdfName.Pages).Should().BeNull();

        var restored = new PdfDictionary();
        document.SetObject(pages.Id, restored);
        pages.Resolve().Should().BeSameAs(restored);
    }

    [Fact]
    public void Setting_the_info_of_a_document_that_has_one_changes_the_object_it_refers_to()
    {
        using var document = new PdfReader().Open(SmallDocument(withInfo: true));
        var trailer = document.Trailer;
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText("Edited"));

        document.SetInfo(info);

        document.Trailer.Should().BeSameAs(trailer, "the trailer still refers to the same object");
        document.Info.Should().BeSameAs(info);
        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(info);
        document.Changes!.InfoChanged.Should().BeFalse();
    }

    [Fact]
    public void Setting_the_info_of_a_document_without_one_adds_it_and_the_trailer_refers_to_it()
    {
        using var document = new PdfReader().Open(SmallDocument());
        var keys = document.Trailer.Keys.ToList();
        var info = new PdfDictionary();

        document.SetInfo(info);

        var trailer = document.Trailer;
        trailer.IsReadOnly.Should().BeTrue();
        trailer.Keys.Should().Equal([.. keys, PdfName.Info]);
        ((PdfReference)trailer[PdfName.Info]!).Id.Should().Be(new PdfObjectId(4));
        document.Info.Should().BeSameAs(info);
        document.Trailer.Should().BeSameAs(trailer, "the edited trailer is made once");
        document.Changes!.InfoChanged.Should().BeTrue();
        document.Changes.Info!.Id.Should().Be(new PdfObjectId(4));
    }

    [Fact]
    public void Setting_no_info_is_refused_and_records_nothing()
    {
        using var document = new PdfReader().Open(SmallDocument(withInfo: true));

        FluentActions.Invoking(() => document.SetInfo(null!)).Should().Throw<ArgumentNullException>().WithParameterName("info");

        document.Changes.Should().BeNull("RemoveInfo is what removes it");
        document.Info.Should().NotBeNull();
    }

    [Fact]
    public void Removing_the_info_removes_it_from_the_trailer_in_place_and_keeps_the_other_keys_in_order()
    {
        using var document = new PdfReader().Open(SmallDocument(withInfo: true));
        var keys = document.Trailer.Keys.Where(key => !key.Equals(PdfName.Info)).ToList();

        document.RemoveInfo();

        document.Trailer.ContainsKey(PdfName.Info).Should().BeFalse();
        document.Trailer.Keys.Should().Equal(keys);
        document.Info.Should().BeNull();
        document.Changes!.Info.Should().BeNull();

        var info = new PdfDictionary();
        document.SetInfo(info);
        document.Info.Should().BeSameAs(info);
        ((PdfReference)document.Trailer[PdfName.Info]!).Id.Number.Should().Be(4, "with no /Info to refer to, the dictionary is added");
    }

    [Fact]
    public void The_change_set_gives_the_writer_its_changes_ordered_by_number_whatever_the_order_they_were_made_in()
    {
        using var document = new PdfReader().Open(SmallDocument());
        document.Changes.Should().BeNull();

        var added = document.AddObject(PdfInteger.Create(4));
        document.RemoveObject(new PdfObjectId(2));
        document.SetObject(new PdfObjectId(3), PdfInteger.Create(3));
        document.SetObject(added.Id, PdfInteger.Create(40));

        var changes = document.Changes!;
        changes.IsEmpty.Should().BeFalse();
        changes.Count.Should().Be(3);
        changes.HighestNumber.Should().Be(4);
        changes.Changes().Should().Equal(
            new PdfChange(new PdfObjectId(2), PdfChangeKind.Removed),
            new PdfChange(new PdfObjectId(3), PdfChangeKind.Changed, PdfInteger.Create(3)),
            new PdfChange(added.Id, PdfChangeKind.Added, PdfInteger.Create(40)));
    }

    [Fact]
    public void A_change_set_that_only_changed_info_is_not_empty()
    {
        using var document = new PdfReader().Open(SmallDocument(withInfo: true));

        document.RemoveInfo();

        document.Changes!.IsEmpty.Should().BeFalse();
        document.Changes.Count.Should().Be(0);
    }

    [Fact]
    public void The_change_set_refuses_what_no_indirect_object_can_be()
    {
        using var document = new PdfReader().Open(SmallDocument());
        var reference = new PdfReference(new PdfObjectId(1));

        FluentActions.Invoking(() => document.SetObject(new PdfObjectId(1), null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.AddObject(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.SetObject(new PdfObjectId(1), reference)).Should().Throw<ArgumentException>()
            .WithParameterName("value");
        FluentActions.Invoking(() => document.AddObject(reference)).Should().Throw<ArgumentException>().WithParameterName("value");

        PdfObjectId[] invalid = [new(0), new(-1), new(1, -1), new(1, 65_536)];

        foreach (var id in invalid)
        {
            FluentActions.Invoking(() => document.SetObject(id, PdfNull.Instance)).Should().Throw<ArgumentOutOfRangeException>();
            FluentActions.Invoking(() => document.RemoveObject(id)).Should().Throw<ArgumentOutOfRangeException>();
        }

        document.SetObject(new PdfObjectId(1, 65_535), PdfNull.Instance);
        document.Changes!.Count.Should().Be(1);
    }

    [Fact]
    public void The_change_set_refuses_an_edit_once_the_document_is_disposed()
    {
        var document = new PdfReader().Open(SmallDocument());
        document.Dispose();

        FluentActions.Invoking(() => document.SetObject(new PdfObjectId(1), PdfNull.Instance)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.RemoveObject(new PdfObjectId(1))).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.RemoveInfo()).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.Info).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void The_number_after_the_last_cannot_be_given()
    {
        using var document = new PdfReader().Open(SmallDocument());
        document.SetObject(new PdfObjectId(int.MaxValue), PdfNull.Instance);

        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<InvalidOperationException>();

        using var other = new PdfReader().Open(SmallDocument());
        other.AddObject(PdfNull.Instance);
        other.SetObject(new PdfObjectId(int.MaxValue - 1), PdfNull.Instance);
        other.AddObject(PdfNull.Instance).Id.Number.Should().Be(int.MaxValue);
        FluentActions.Invoking(() => other.AddObject(PdfNull.Instance)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void The_readers_own_read_of_a_streams_indirect_length_reads_the_file()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Data 3 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Length 4 0 R >>\nstream\nabcdefgh\nendstream")
            .WithObject(4, "8")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);

        document.SetObject(new PdfObjectId(4), PdfInteger.Create(3));

        var stream = (PdfStream)document.GetObject(3);
        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("abcdefgh");
        stream.Dictionary.GetRaw(PdfName.Length)!.Resolve().Should().Be(PdfInteger.Create(3), "a reference read from the document reads the edit");
    }

    [Fact]
    public void The_readers_own_read_of_an_object_stream_reads_the_file_whatever_the_change_set_holds()
    {
        // Objects 3 and 4 lie in object stream 10, whose /First is object 9: the caller sets 9 to 0 and removes the stream
        // itself, and the members still read as the file holds them, read-only.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /A 1 >>")
            .WithObject(4, "<< /B [2] >>")
            .WithObject(9, "9")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [3, 4], objectStreamEntries: "/First 9 0 R");
        using var document = new PdfReader().Open(bytes);

        document.SetObject(new PdfObjectId(9), PdfInteger.Create(0));
        document.RemoveObject(new PdfObjectId(10));

        var first = (PdfDictionary)document.GetObject(3);
        first.GetInteger(PdfName.Get("A")).Should().Be(1);
        first.IsReadOnly.Should().BeTrue();
        var second = (PdfDictionary)document.GetObject(4);
        second.IsReadOnly.Should().BeTrue();
        ((PdfArray)second[PdfName.Get("B")]!).IsReadOnly.Should().BeTrue();
        document.GetObject(10).Should().BeSameAs(PdfNull.Instance);
        document.GetObject(9).Should().Be(PdfInteger.Create(0));
    }

    [Fact]
    public void A_source_that_reads_the_document_from_inside_a_load_reads_the_file()
    {
        using var source = new CallbackSource(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Title (Original) >>")
            .WithObject(4, "<< /Other true >>")
            .BuildClassic(rootNumber: 1));
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.SetObject(new PdfObjectId(3), PdfString.FromText("edited"));
        PdfObject? byNumber = null;
        PdfObject? byId = null;
        source.OnNextRead = () =>
        {
            byNumber = document.GetObject(3);
            byId = document.GetObject(new PdfObjectId(3));
        };

        _ = document.GetObject(4);

        byNumber.Should().BeOfType<PdfDictionary>();
        byId.Should().BeOfType<PdfDictionary>();
        document.GetObject(3).Should().BeOfType<PdfString>();
    }

    [Fact]
    public void A_source_that_reads_the_document_from_inside_a_validation_reads_the_file()
    {
        using var source = new CallbackSource(SmallDocument());
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.SetObject(new PdfObjectId(3), PdfString.FromText("edited"));
        PdfObject? byNumber = null;
        source.OnNextRead = () => byNumber = document.GetObject(3);

        _ = new PdfValidator().Validate(document);

        byNumber.Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void A_validation_judges_the_files_info_whatever_the_change_set_sets()
    {
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(SmallDocument(withInfo: true))
            .Replace("/Title (Original)", "/Title 7", StringComparison.Ordinal));
        using var document = new PdfReader().Open(bytes);
        var validator = new PdfValidator();
        validator.Validate(document).Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong);

        document.RemoveInfo();

        validator.Validate(document).Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong);
        document.Info.Should().BeNull();
    }

    [Fact]
    public void A_documents_own_diagnostics_refuse_a_callers_entry_and_a_callers_own_take_it()
    {
        using var document = new PdfReader().Open(SmallDocument());
        var count = document.Diagnostics.Count;

        FluentActions.Invoking(() => document.Diagnostics.Add(PdfDiagnosticSeverity.Repair, PdfDiagnosticCode.Create("caller.code"), "Mine."))
            .Should().Throw<InvalidOperationException>().WithMessage("*new PdfDiagnostics*");
        FluentActions.Invoking(() => document.Diagnostics.Repair(PdfDiagnosticCode.Create("caller.code"), "Mine.")).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => document.Diagnostics.Warn(PdfDiagnosticCode.Create("caller.code"), "Mine.")).Should().Throw<InvalidOperationException>();

        document.Diagnostics.Count.Should().Be(count);
        document.Diagnostics.HasRepairs.Should().BeFalse();

        var own = new PdfDiagnostics();
        own.Repair(PdfDiagnosticCode.Create("caller.repair"), "Mine.");
        own.Warn(PdfDiagnosticCode.Create("caller.warning"), "Mine.");
        own.Add(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.Create("caller.information"), "Mine.");
        own.Count.Should().Be(3);
        own.HasRepairs.Should().BeTrue();
    }

    [Fact]
    public void A_validation_judges_the_file_and_returns_over_a_cycle_set_into_the_catalog()
    {
        using var document = new PdfReader().Open(Corpus.PathOf(Invoice));
        var validator = new PdfValidator();
        var before = validator.Validate(document);
        var catalogId = ((PdfReference)document.Trailer[PdfName.Root]!).Id;
        var catalog = document.Catalog!.Clone();
        var loop = new PdfArray();
        loop.Add(loop);
        catalog.Set(Loop, loop);
        catalog.Set(PdfName.Pages, PdfInteger.Create(7));
        document.SetObject(catalogId, catalog);
        document.RemoveInfo();

        var clock = Stopwatch.StartNew();
        var after = validator.Validate(document);

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30));
        after.Findings.Select(finding => (finding.RuleId, finding.Message))
            .Should().Equal(before.Findings.Select(finding => (finding.RuleId, finding.Message)));
        document.Catalog.Should().BeSameAs(catalog, "outside a validation, the document reads the change set");
        document.Info.Should().BeNull();
    }

    [Fact]
    public void A_validation_leaves_the_document_reading_its_change_set_after_it()
    {
        using var document = new PdfReader().Open(SmallDocument());
        var catalog = new PdfDictionary();
        document.SetObject(new PdfObjectId(1), catalog);

        _ = new PdfValidator().Validate(document);

        document.Catalog.Should().BeSameAs(catalog);
    }

    [Fact]
    public void The_change_sets_memory_follows_the_edits_not_the_document()
    {
        var small = Corpus.Read(Invoice);
        var journal = Corpus.Read(Journal);

        var oneInTheSmall = FirstEdits(small, 1);
        var oneInTheJournal = FirstEdits(journal, 1);
        var hundredInTheJournal = FirstEdits(journal, 100);

        oneInTheJournal.Should().Be(oneInTheSmall, "one edit costs the same in a 1000-page document as in a one-page one");
        oneInTheSmall.Should().BeLessThan(1024);
        hundredInTheJournal.Should().BeGreaterThan(oneInTheJournal).And.BeLessThan(100 * 1024, "a hundred edits hold a hundred entries");
    }

    /// <summary>What the first <paramref name="edits"/> edits of a document just opened from <paramref name="bytes"/> allocate.</summary>
    private static long FirstEdits(byte[] bytes, int edits)
    {
        var allocated = Allocations.Least(
            () =>
            {
                var document = new PdfReader().Open(bytes);
                var catalog = document.Catalog!.Clone();
                return (Document: document, Catalog: catalog);
            },
            state =>
            {
                for (var number = 1; number <= edits; number++)
                {
                    state.Document.SetObject(new PdfObjectId(number), state.Catalog);
                }

                return state.Document.Changes!.Count;
            },
            out var last,
            out var count);

        last.Document.Dispose();
        count.Should().Be(edits);
        return allocated;
    }

    /// <summary>
    /// A document whose row 5 leads nowhere and which defines ten objects its table does not index: the rebuild that settling
    /// its index runs reaches a <see cref="PdfReaderLimits.MaxIndexEntries"/> of 8.
    /// </summary>
    private static byte[] GuardedRebuild()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = 9,
        };

        for (var number = 10; number < 20; number++)
        {
            file.Object(number, "(orphan)");
        }

        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>A document of three objects: the catalog, an empty page tree, and object 3, its information dictionary or not.</summary>
    private static byte[] SmallDocument(bool withInfo = false)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Title (Original) >>");
        var bytes = builder.BuildClassic(rootNumber: 1);

        return withInfo
            ? Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(bytes).Replace("/Root 1 0 R >>", "/Root 1 0 R /Info 3 0 R >>", StringComparison.Ordinal))
            : bytes;
    }

    private static PdfDictionary PageOf(PdfDocument document)
    {
        foreach (var number in document.ObjectNumbers)
        {
            if (document.GetObject(number) is PdfDictionary dictionary && dictionary[PdfName.Type] is PdfName { Value: "Page" })
            {
                return dictionary;
            }
        }

        throw new InvalidOperationException("The document has no page.");
    }

    private static PdfArray FirstReadArray(PdfDocument document) =>
        (PdfArray)PageOf(document)[PdfName.Get("MediaBox")]!;

    private static PdfStream FirstReadStream(PdfDocument document)
    {
        foreach (var number in document.ObjectNumbers)
        {
            if (document.GetObject(number) is PdfStream stream)
            {
                return stream;
            }
        }

        throw new InvalidOperationException("The document has no stream.");
    }
}
