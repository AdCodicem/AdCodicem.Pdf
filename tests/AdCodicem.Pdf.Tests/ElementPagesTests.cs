using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the search for the page of an element keeps and reads, from a source that keeps nothing it gave.</summary>
public sealed class ElementPagesTests
{
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Pg = PdfName.Get("Pg");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_chain_of_elements_does_not_stay_in_memory_while_it_is_followed(bool inLists)
    {
        const int Links = 400;
        var source = new Source((id, source) => Long(id == Links ? null : inLists ? new PdfArray([PdfInteger.Create(0), new PdfArray([source.To(id + 1), new PdfString(new byte[100])])]) : source.To(id + 1)));

        Of(source).Should().BeNull();

        source.MostHeld.Should().BeLessThan(200, "what each link holds is let go before the end is reached");
        source.Reads.Should().BeLessThan(5 * Links);
    }

    [Fact]
    public void The_search_goes_on_where_it_was_in_an_object_read_again()
    {
        // 1 leads to nothing by its first two kids, one of them in a list in a list, and to the page by its third.
        var source = new Source((id, source) => id switch
        {
            1 => Element(new PdfArray([PdfInteger.Create(1), new PdfArray([PdfInteger.Create(3), new PdfArray([source.To(2), source.To(3), source.To(4)])])])),
            2 or 3 => Element(new PdfArray([source.To(5)])),
            4 => Naming(source.To(9)),
            _ => new PdfDictionary(),
        });

        Of(source)!.Id.Number.Should().Be(9);
    }

    [Fact]
    public void A_long_list_is_not_read_again_for_each_of_the_long_ones_in_it()
    {
        // It alone weighs more than is held in any case, and each kid a tenth of it.
        const int Kids = 20;
        var source = new Source((id, source) => id == 1
            ? new PdfArray(Enumerable.Repeat<PdfObject>(PdfInteger.Create(0), 4_000_000).Concat(Enumerable.Range(2, Kids).Select(source.To)))
            : new PdfArray(Enumerable.Repeat<PdfObject>(PdfInteger.Create(0), 400_000).Append(source.To(100))));

        Of(source).Should().BeNull();

        source.ReadsOf(1).Should().BeLessThan(4, "one for the chain and one for the search");
    }

    [Fact]
    public void A_long_list_let_go_is_read_again_once_whatever_is_left_in_it()
    {
        // What its first kid leads to weighs more than it does; the others, next to nothing.
        const int Chain = 100;
        const int End = Chain + 300;
        var source = new Source((id, source) => id switch
        {
            1 => new PdfArray(Enumerable.Repeat<PdfObject>(PdfInteger.Create(0), 4_000_000).Append(source.To(Chain)).Concat(Enumerable.Range(2, 50).Select(source.To))),
            >= Chain and < End => Long(source.To(id + 1)),
            _ => Element(new PdfArray([PdfInteger.Create(0)])),
        });

        Of(source).Should().BeNull();

        source.ReadsOf(1).Should().Be(3, "one for the chain, one for the search and one once let go");
    }

    [Fact]
    public void Elements_of_next_to_nothing_weigh_the_memory_they_take()
    {
        // Each takes hundreds of bytes for a few written.
        const int Links = 300_000;
        var held = 0;
        var source = new Source((id, source) =>
        {
            if (id < Links)
            {
                return Element(source.To(id + 1));
            }

            held = source.Alive();
            return PdfNull.Instance;
        });

        Of(source).Should().BeNull();

        held.Should().BeLessThan(Links / 2);
    }

    [Fact]
    public void A_second_chain_holds_no_more_than_the_first()
    {
        const int Links = 400;
        var source = new Source((id, source) => id == 1 ? Element(new PdfArray([source.To(2), source.To(1_002)])) : Long(id % 1_000 == Links ? null : source.To(id + 1)));

        Of(source).Should().BeNull();

        source.MostHeld.Should().BeLessThan(200);
    }

    [Fact]
    public void A_search_starts_with_nothing_held_whatever_the_one_before_it_found()
    {
        // The first leaves off with nearly the most that is held; the second, of a few elements, lets nothing go.
        const int Page = 9_000;
        var source = new Source((id, source) => id switch
        {
            Page => new PdfDictionary(),
            120 => Naming(source.To(Page)),
            < 120 => Long(source.To(id + 1)),
            1_000 => Element(new PdfArray([source.To(1_001), source.To(2_000)])),
            < 1_020 => Long(source.To(id + 1)),
            _ => Element(new PdfArray([PdfInteger.Create(0)])),
        });
        var pages = new ElementPages(new ChainEnds());
        pages.Of(source.To(1))!.Id.Number.Should().Be(Page);

        pages.Of(source.To(1_000)).Should().BeNull();

        source.ReadsOf(1_000).Should().Be(2, "one for the chain and one for the search");
    }

    [Fact]
    public void What_is_known_of_an_element_in_place_is_not_what_is_known_of_the_one_beside_it()
    {
        var source = new Source((_, _) => PdfNull.Instance);
        var (first, second) = (Element(new PdfArray([PdfInteger.Create(0)])), Element(new PdfArray([Naming(source.To(9))])));
        var pages = new ElementPages(new ChainEnds());

        pages.Of(Element(new PdfArray([first, second])))!.Id.Number.Should().Be(9);
        pages.Of(first).Should().BeNull();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(100)]
    public void What_is_known_of_the_elements_in_place_is_let_go_before_another_object(int elements)
    {
        var source = new Source((_, _) => PdfNull.Instance);
        PdfDictionary[] inPlace = [.. Enumerable.Range(0, elements).Select(_ => Element(new PdfArray([PdfInteger.Create(0)])))];
        var pages = new ElementPages(new ChainEnds());
        pages.Of(Element(new PdfArray(inPlace))).Should().BeNull();

        inPlace[0].Set(PdfName.Get("Pg"), source.To(9));
        pages.Of(inPlace[0]).Should().BeNull("it was gone through");
        pages.Begin();

        pages.Of(inPlace[0])!.Id.Number.Should().Be(9);
    }

    [Fact]
    public void An_object_that_can_no_longer_be_read_leads_to_nothing()
    {
        var reads = 0;
        var source = new Source((id, source) => id switch
        {
            // Let go for the weight of the chain below its first kid.
            1 when reads++ < 2 => Element(new PdfArray([source.To(10), source.To(3)])),
            3 => Naming(source.To(9)),
            >= 10 and < 200 => Long(source.To(id + 1)),
            _ => PdfNull.Instance,
        });

        Of(source).Should().BeNull();
        source.ReadsOf(1).Should().Be(3);
    }

    [Fact]
    public void An_object_that_comes_back_shorter_leads_nowhere_past_its_end()
    {
        var reads = 0;
        var source = new Source((id, source) => id switch
        {
            1 when reads++ < 2 => new PdfArray([source.To(10), source.To(3)]),
            1 => new PdfArray([source.To(10)]),
            3 => Naming(source.To(9)),
            _ => id < 200 ? Long(source.To(id + 1)) : PdfNull.Instance,
        });

        Of(source).Should().BeNull();
        source.ReadsOf(1).Should().Be(3);
    }

    [Fact]
    public void Nothing_is_held_once_a_page_is_found()
    {
        const int Links = 60;
        var source = new Source((id, source) => id == Links ? Naming(source.To(9_000)) : Long(source.To(id + 1)));
        var pages = new ElementPages(new ChainEnds());

        pages.Of(source.To(1)).Should().NotBeNull();

        source.Alive().Should().BeLessThan(5, "the last read alone may still be at hand");
        GC.KeepAlive(pages);
    }

    [Fact]
    public void A_search_after_one_that_failed_starts_anew()
    {
        var source = new Source((id, source) => id switch
        {
            1 => new PdfArray([source.To(2), source.To(4)]),
            2 => throw new InvalidOperationException(),
            4 => Naming(source.To(9)),
            _ => PdfNull.Instance,
        });
        var pages = new ElementPages(new ChainEnds());
        pages.Invoking(failing => failing.Of(source.To(1))).Should().Throw<InvalidOperationException>();

        pages.Of(source.To(3)).Should().BeNull("it is not what the search before it had left");
    }

    [Fact]
    public void Letting_go_of_a_few_elements_in_place_costs_nothing_of_the_many_before_them()
    {
        var pages = new ElementPages(new ChainEnds());
        pages.Of(new PdfArray(Enumerable.Range(0, 1_000_000).Select(_ => Element(PdfInteger.Create(0))))).Should().BeNull();
        var one = Element(PdfInteger.Create(0));
        var started = ThreadCpuTime.Used;

        for (var round = 0; round < 50_000; round++)
        {
            pages.Begin();
            _ = pages.Of(one);
        }

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    private static PdfReference? Of(Source source) => new ElementPages(new ChainEnds()).Of(source.To(1));

    private static PdfDictionary Naming(PdfReference page)
    {
        var element = new PdfDictionary();
        element.Set(Pg, page);
        return element;
    }

    /// <summary>An element that weighs a quarter of a megabyte: a hundred of them are held at most.</summary>
    private static PdfDictionary Long(PdfObject? kids)
    {
        var element = Element(kids);
        element.Set(PdfName.Get("T"), new PdfString(new byte[1 << 18]));
        return element;
    }

    private static PdfDictionary Element(PdfObject? kids)
    {
        var element = new PdfDictionary();

        if (kids is not null)
        {
            element.Set(K, kids);
        }

        return element;
    }

    private sealed class Source(Func<int, Source, PdfObject> give) : IPdfObjectSource
    {
        private readonly List<WeakReference> _given = [];

        private readonly Dictionary<int, int> _reads = [];

        public int Reads { get; private set; }

        public int MostHeld { get; private set; }

        /// <summary>How many of the objects given are still held.</summary>
        public int Alive()
        {
            GC.Collect();
            return _given.Count(given => given.IsAlive);
        }

        public int ReadsOf(int number) => _reads.GetValueOrDefault(number);

        public PdfReference To(int number) => new(new PdfObjectId(number), this);

        public PdfObject GetObject(PdfObjectId id)
        {
            // Collected no more often than a test of a few objects needs.
            if (++Reads % 50 == 0 && Reads < 5_000)
            {
                GC.Collect();
                _ = _given.RemoveAll(given => !given.IsAlive);
                MostHeld = Math.Max(MostHeld, _given.Count);
            }

            _reads[id.Number] = ReadsOf(id.Number) + 1;
            return Give(id.Number);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private PdfObject Give(int number)
        {
            var value = give(number, this);
            _given.Add(new WeakReference(value is PdfDictionary element && element.GetRaw(K) is PdfArray kids ? kids : value));
            return value;
        }
    }
}
