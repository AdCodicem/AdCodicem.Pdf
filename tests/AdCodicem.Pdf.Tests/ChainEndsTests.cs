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
    public void A_reference_no_source_resolves_ends_at_the_object_it_names()
    {
        var reference = new PdfReference(new(6));

        new ChainEnds().Of(reference).Should().Be(new PdfObjectId(6)).And.Be(reference.Target());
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
    public void Chains_that_meet_a_long_one_near_its_end_read_each_of_their_objects_once()
    {
        // Objects 1 to 30 each name the next, 31 is the array: 30 links from 1. A hundred chains of two links of their own
        // each meet it at 29, two links from its end: each ends at 31 through what the first chain recorded.
        var source = new CountingSource { Values = { [31] = new PdfArray() } };

        for (var i = 1; i < 31; i++)
        {
            source.Values[i] = new PdfReference(new(i + 1), source);
        }

        for (var i = 100; i < 200; i++)
        {
            source.Values[i] = new PdfReference(new(i + 100), source);
            source.Values[i + 100] = new PdfReference(new(29), source);
        }

        var ends = new ChainEnds();
        ends.Of(new PdfReference(new(1), source)).Should().Be(new PdfObjectId(31));

        for (var i = 100; i < 200; i++)
        {
            ends.Of(new PdfReference(new(i), source)).Should().Be(new PdfObjectId(31));
        }

        source.Reads.Values.Should().AllSatisfy(reads => reads.Should().Be(1));
        source.Reads.Should().HaveCount(231);
    }

    [Fact]
    public void A_chain_that_meets_another_past_the_links_a_resolution_follows_ends_where_a_resolution_stops()
    {
        // Objects 1 to 32 each name the next, 33 is the array: 32 links from 1, one more than a resolution follows. Followed
        // from 20 and from 10 first, from 1 it meets what they recorded 9 links on, 23 from the end: a resolution stops at 32.
        var source = new CountingSource { Values = { [33] = new PdfArray() } };

        for (var i = 1; i < 33; i++)
        {
            source.Values[i] = new PdfReference(new(i + 1), source);
        }

        var ends = new ChainEnds();
        ends.Of(new PdfReference(new(20), source)).Should().Be(new PdfObjectId(33));
        ends.Of(new PdfReference(new(10), source)).Should().Be(new PdfObjectId(33));

        var first = new PdfReference(new(1), source);
        ends.Of(first).Should().Be(new PdfObjectId(32)).And.Be(first.Target());
    }

    [Theory]
    [InlineData("long")]
    [InlineData("meets")]
    [InlineData("loop")]
    public void A_cut_chain_many_starts_lead_into_reads_each_of_its_objects_once(string how)
    {
        // Objects 1 to 40 each name the next, past the 32 links a resolution follows — followed first from object 20, whose
        // chain ends within them, or not —, or objects 1 and 2 name each other; ten starts of their own name object 1: each
        // object, a link that may be large, is read once, whatever the starts.
        var source = new CountingSource();
        var loops = how == "loop";
        var last = loops ? 2 : 40;

        for (var i = 1; i <= last; i++)
        {
            source.Values[i] = new PdfReference(new(i == last && loops ? 1 : i + 1), source);
        }

        source.Values[last + 1] = new PdfArray();
        var starts = new PdfReference[10];
        var ends = new ChainEnds();

        if (how == "meets")
        {
            ends.Of(new PdfReference(new(20), source)).Should().Be(new PdfObjectId(41));
        }

        for (var k = 0; k < starts.Length; k++)
        {
            source.Values[100 + k] = new PdfReference(new(1), source);
            starts[k] = new PdfReference(new(100 + k), source);
            _ = ends.Of(starts[k]);
        }

        source.Reads.Values.Should().AllSatisfy(reads => reads.Should().Be(1));
        var found = starts.Select(ends.Of).ToArray();
        found.Should().Equal(starts.Select(start => start.Target()), "a chain cut ends where a resolution stops");
    }

    [Fact]
    public void A_chain_that_loops_followed_from_many_starts_reads_each_of_its_objects_once()
    {
        // Objects 1 to 40 each name the next, 40 names 1 again: no end. A hundred objects of their own each name 1, and every
        // start is followed twice: each ends where a resolution stops, and no link is read again.
        var source = new CountingSource();

        for (var i = 1; i <= 40; i++)
        {
            source.Values[i] = new PdfReference(new((i % 40) + 1), source);
        }

        for (var i = 100; i < 200; i++)
        {
            source.Values[i] = new PdfReference(new(1), source);
        }

        var ends = new ChainEnds();

        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var start in Enumerable.Range(1, 40).Concat(Enumerable.Range(100, 100)))
            {
                // Where a resolution stops: 31 links on, around the loop.
                var stops = start <= 40 ? ((start - 1 + 31) % 40) + 1 : 31;
                ends.Of(new PdfReference(new(start), source)).Should().Be(new PdfObjectId(stops), "chain from {0}", start);
            }
        }

        source.Reads.Values.Should().AllSatisfy(reads => reads.Should().Be(1));
    }

    [Fact]
    public void A_chain_past_the_links_a_resolution_follows_followed_again_reads_none_of_its_objects_again()
    {
        // Objects 1 to 39 each name the next, 40 is the array: 39 links from 1, past the 31 a resolution follows. Followed from
        // 20 first, then from 1, each twice.
        var source = new CountingSource { Values = { [40] = new PdfArray() } };

        for (var i = 1; i < 40; i++)
        {
            source.Values[i] = new PdfReference(new(i + 1), source);
        }

        var ends = new ChainEnds();

        for (var pass = 0; pass < 2; pass++)
        {
            ends.Of(new PdfReference(new(20), source)).Should().Be(new PdfObjectId(40));
            ends.Of(new PdfReference(new(1), source)).Should().Be(new PdfObjectId(32));
        }

        source.Reads.Values.Should().AllSatisfy(reads => reads.Should().Be(1));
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
