using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The object a chain of references ends at, the one a resolution reads, each object of the chains followed read once: the
/// key a merge of forms keeps what it read by, at what the file writes rather than at what its fields and pages name (#885).
/// </summary>
public class ChainEndsTests
{
    private const int Count = 80;

    [Fact]
    public void An_object_many_references_name_is_read_once()
    {
        var source = new CountingSource { Values = { [6] = new PdfArray() } };
        var ends = new ChainEnds();

        for (var i = 0; i < 1_000; i++)
        {
            ends.Of(new PdfReference(new(6), source)).Should().Be(new PdfObjectId(6));
        }

        source.Reads.Should().Equal(new Dictionary<int, int> { [6] = 1 });
    }

    [Fact]
    public void Chains_that_meet_read_each_of_their_objects_once()
    {
        // A hundred links of their own, each naming link 7, which names the array 6, each followed twice.
        var source = new CountingSource { Values = { [6] = new PdfArray() } };
        source.Values[7] = new PdfReference(new(6), source);
        var ends = new ChainEnds();

        for (var i = 100; i < 200; i++)
        {
            source.Values[i] = new PdfReference(new(7), source);
        }

        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 100; i < 200; i++)
            {
                ends.Of(new PdfReference(new(i), source)).Should().Be(new PdfObjectId(6));
            }
        }

        source.Reads.Values.Should().AllSatisfy(reads => reads.Should().Be(1));
        source.Reads.Should().HaveCount(102);
    }

    [Fact]
    public void The_end_is_the_one_a_resolution_finds_whatever_the_chains()
    {
        // Objects 1 to 80, each a value or a reference — mostly to the next, so that chains run past the 32 links a resolution
        // follows, or to any other, so that they meet and loop —, followed from starts in any order, one memo for them all.
        var files =
            from kinds in Gen.ArrayOf(Gen.Choose(0, 99), Count)
            from targets in Gen.ArrayOf(Gen.Choose(1, Count), Count)
            from starts in Gen.ArrayOf(Gen.Choose(1, Count), 40)
            select (Kinds: kinds, Targets: targets, Starts: starts);

        Check.One(Settings, Prop.ForAll(files.ToArbitrary(), file =>
        {
            var source = new CountingSource();

            for (var number = 1; number <= Count; number++)
            {
                var kind = file.Kinds[number - 1];
                source.Values[number] = kind < 70 && number < Count ? new PdfReference(new(number + 1), source)
                    : kind < 85 ? new PdfReference(new(file.Targets[number - 1]), source)
                    : PdfInteger.Create(number);
            }

            var ends = new ChainEnds();

            foreach (var start in file.Starts)
            {
                var reference = new PdfReference(new(start), source);
                ends.Of(reference).Should().Be(reference.Target(), "chain from {0}", start);
            }
        }));
    }

    private static Config Settings =>
        Config.QuickThrowOnFailure.WithMaxTest(500).WithReplay(0x0885_C4A1UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    /// <summary>Gives the objects a test writes, counting how many times each is read.</summary>
    private sealed class CountingSource : IPdfObjectSource
    {
        public Dictionary<int, PdfObject> Values { get; } = [];

        public Dictionary<int, int> Reads { get; } = [];

        public PdfObject GetObject(PdfObjectId id)
        {
            Reads[id.Number] = Reads.GetValueOrDefault(id.Number) + 1;
            return Values.GetValueOrDefault(id.Number) ?? PdfNull.Instance;
        }
    }
}
