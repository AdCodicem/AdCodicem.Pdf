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
    public void What_is_known_of_an_element_in_place_is_not_what_is_known_of_the_one_beside_it()
    {
        var source = new Source((_, _) => PdfNull.Instance);
        var (first, second) = (Element(new PdfArray([PdfInteger.Create(0)])), Naming(source.To(9)));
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

        public int ReadsOf(int number) => _reads.GetValueOrDefault(number);

        public PdfReference To(int number) => new(new PdfObjectId(number), this);

        public PdfObject GetObject(PdfObjectId id)
        {
            if (++Reads % 50 == 0)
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
