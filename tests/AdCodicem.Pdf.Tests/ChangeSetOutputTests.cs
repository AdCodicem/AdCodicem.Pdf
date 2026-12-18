using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// #1038: <see cref="ChangeSetOutput"/> rebuilds what a copy writes as values of the document the pages are inserted into,
/// as the serializer would write them, and records nothing before its commit.
/// </summary>
public class ChangeSetOutputTests
{
    private static readonly PdfName Key = PdfName.Get("Key");
    private static readonly PdfName Other = PdfName.Get("Other");

    [Fact]
    public void A_value_rebuilt_without_a_map_keeps_its_references_and_shares_no_container()
    {
        using var document = PageInsertTests.Document("A");
        var output = new ChangeSetOutput(document, 8);
        var inner = new PdfArray([new PdfReference(new PdfObjectId(3)), PdfInteger.Create(1)]);
        var nested = new PdfDictionary();
        nested.Set(Key, new PdfReference(new PdfObjectId(4)));
        var value = new PdfDictionary();
        value.Set(Key, inner);
        value.Set(Other, nested);

        var rebuilt = (PdfDictionary)output.Rebuild(value, null, []);

        var array = rebuilt[Key].Should().BeOfType<PdfArray>().Subject;
        array.Should().NotBeSameAs(inner);
        ((PdfReference)array[0]).Id.Should().Be(new PdfObjectId(3));
        array[1].Should().Be(PdfInteger.Create(1));
        var dictionary = rebuilt[Other].Should().BeOfType<PdfDictionary>().Subject;
        dictionary.Should().NotBeSameAs(nested);
        ((PdfReference)dictionary[Key]!).Id.Should().Be(new PdfObjectId(4));
        output.Room.Should().Be(int.MaxValue);
        output.Document.Should().BeSameAs(document);
    }

    [Fact]
    public void A_reference_the_map_gives_no_number_is_no_entry_and_an_element_to_nothing()
    {
        using var document = PageInsertTests.Document("A");
        var output = new ChangeSetOutput(document, 8);
        var value = new PdfDictionary();
        value.Set(Key, new PdfReference(new PdfObjectId(5)));
        value.Set(Other, new PdfArray([new PdfReference(new PdfObjectId(5)), new PdfReference(new PdfObjectId(6))]));

        var rebuilt = (PdfDictionary)output.Rebuild(value, new Map(new() { [6] = 60 }), []);
        var nothing = (PdfDictionary)output.Rebuild(value, new Map([], nothing: 99), []);

        rebuilt.ContainsKey(Key).Should().BeFalse();
        var array = (PdfArray)rebuilt[Other]!;
        array[0].Should().BeSameAs(PdfNull.Instance);
        ((PdfReference)array[1]).Id.Should().Be(new PdfObjectId(60));
        ((PdfReference)((PdfArray)nothing[Other]!)[0]).Id.Should().Be(new PdfObjectId(99));
        ((PdfReference)output.Rebuild(new PdfReference(new PdfObjectId(6)), new Map(new() { [6] = 60 }), [])).Id
            .Should().Be(new PdfObjectId(60));
    }

    [Fact]
    public void A_direct_stream_is_written_as_the_object_the_map_gives_it_and_refused_without_one()
    {
        using var document = PageInsertTests.Document("A");
        var output = new ChangeSetOutput(document, 8);
        var stream = new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(new byte[] { 1 }));
        var value = new PdfArray([stream]);

        var rebuilt = (PdfArray)output.Rebuild(value, new Map([]), []);

        ((PdfReference)rebuilt[0]).Id.Should().Be(new PdfObjectId(77));
        FluentActions.Invoking(() => output.Rebuild(value, null, [])).Should().Throw<PdfWriteException>();
        FluentActions.Invoking(() => output.WriteObject(new PdfObjectId(1), stream)).Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(20, 20, false)]
    [InlineData(20, 21, true)]
    [InlineData(3, 4, true)]
    public void A_value_nested_past_the_bound_is_refused(int bound, int depth, bool refused)
    {
        using var document = PageInsertTests.Document("A");
        var output = new ChangeSetOutput(document, bound);
        PdfObject value = PdfInteger.Create(1);

        for (var level = 0; level < depth; level++)
        {
            value = level % 2 == 0 ? new PdfArray([value]) : Wrap(value);
        }

        var rebuild = FluentActions.Invoking(() => output.Rebuild(value, null, []));

        if (refused)
        {
            rebuild.Should().Throw<PdfWriteException>();
        }
        else
        {
            rebuild.Should().NotThrow();
        }
    }

    [Fact]
    public void The_entries_given_in_place_are_written_as_they_are_given()
    {
        using var document = PageInsertTests.Document("A");
        var output = new ChangeSetOutput(document, 8);
        var nested = new PdfDictionary();
        nested.Set(Key, PdfInteger.Create(1));
        nested.Set(Other, PdfInteger.Create(2));
        var value = new PdfDictionary();
        value.Set(Key, PdfInteger.Create(3));
        value.Set(Other, nested);
        value.Set(PdfName.Type, PdfInteger.Create(4));
        var map = new Map([]) { Replaced = [new(Key, new PdfReference(new PdfObjectId(8)))] };

        var rebuilt = (PdfDictionary)output.Rebuild(value, map,
        [
            new(Key, new PdfArray([new PdfReference(new PdfObjectId(9)), PdfInteger.Create(5)])),
            new(PdfName.Type, null),
        ]);

        var replaced = (PdfArray)rebuilt[Key]!;
        ((PdfReference)replaced[0]).Id.Should().Be(new PdfObjectId(9));
        replaced[1].Should().Be(PdfInteger.Create(5));
        rebuilt.ContainsKey(PdfName.Type).Should().BeFalse();
        var inner = (PdfDictionary)rebuilt[Other]!;
        ((PdfReference)inner[Key]!).Id.Should().Be(new PdfObjectId(8));
        inner[Other].Should().Be(PdfInteger.Create(2));
    }

    [Fact]
    public async Task Nothing_is_recorded_before_the_commit()
    {
        using var document = PageInsertTests.Document("A");
        var version = document.ChangeVersion;
        var output = new ChangeSetOutput(document, 8);
        var id = output.Reserve();
        var dictionary = new PdfDictionary();
        dictionary.Set(Key, PdfInteger.Create(1));

        output.WriteStream(id, dictionary, [1, 2, 3]);
        var other = output.Reserve();
        output.WriteDictionary(other, dictionary, [new(Other, PdfInteger.Create(2))], null);
        await output.FlushAsync(TestContext.Current.CancellationToken);

        document.ChangeVersion.Should().Be(version);
        output.Commit();
        var stream = (PdfStream)document.GetObject(id);
        stream.Dictionary[PdfName.Length].Should().Be(PdfInteger.Create(3));
        ((PdfDictionary)document.GetObject(other))[Other].Should().Be(PdfInteger.Create(2));
        document.AddObject(PdfNull.Instance).Id.Number.Should().BeGreaterThan(other.Number);
    }

    [Fact]
    public void No_number_is_reserved_past_the_last()
    {
        using var document = PageInsertTests.Document("A");
        document.SetObject(new PdfObjectId(int.MaxValue), PdfNull.Instance);
        var output = new ChangeSetOutput(document, 8);

        FluentActions.Invoking(output.Reserve).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void The_last_number_is_reserved()
    {
        using var document = PageInsertTests.Document("A");
        document.SetObject(new PdfObjectId(int.MaxValue - 1), PdfNull.Instance);
        var output = new ChangeSetOutput(document, 8);

        output.Reserve().Should().Be(new PdfObjectId(int.MaxValue));
    }

    private static PdfDictionary Wrap(PdfObject value)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(Key, value);
        return dictionary;
    }

    /// <summary>A map that gives the numbers it is given, and the entries a nested dictionary is written with.</summary>
    private sealed class Map(Dictionary<int, int> numbers, int nothing = 0) : IPdfReferenceMap
    {
        public KeyValuePair<PdfName, PdfObject?>[]? Replaced { get; init; }

        public bool TryMap(PdfReference reference, out PdfObjectId mapped) => TryMap(reference.Id, out mapped);

        public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
        {
            var found = numbers.TryGetValue(id.Number, out var number);
            mapped = found ? new PdfObjectId(number) : default;
            return found;
        }

        public PdfObjectId MapNothing(PdfObjectId id) => nothing == 0 ? default : new PdfObjectId(nothing);

        public PdfObjectId MapStream(PdfStream stream) => new(77);

        public KeyValuePair<PdfName, PdfObject?>[]? Replacing(PdfDictionary dictionary) => Replaced;
    }
}
