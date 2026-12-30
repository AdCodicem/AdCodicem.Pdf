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
        const int Links = 2_000;
        var source = new Source((id, source) => Element(id == Links ? null : inLists ? new PdfArray([PdfInteger.Create(0), new PdfArray([source.To(id + 1), new PdfString(new byte[100])])]) : source.To(id + 1)));

        Of(source).Should().BeNull();

        source.MostHeld.Should().BeLessThan(500, "what each link holds is let go before the end is reached");
        source.Reads.Should().BeLessThan(5 * Links);
    }

    [Fact]
    public void The_search_goes_on_where_it_was_in_an_object_read_again()
    {
        // 1 leads to nothing by its first two kids, one of them in a list in a list, and to the page by its third.
        var source = new Source((id, source) => id switch
        {
            1 => Element(new PdfArray([new PdfArray([PdfInteger.Create(3), new PdfArray([source.To(2), source.To(3)])]), source.To(4)])),
            2 or 3 => Element(new PdfArray([source.To(5)])),
            4 => Naming(source.To(9)),
            _ => new PdfDictionary(),
        });

        Of(source)!.Id.Number.Should().Be(9);
    }

    [Fact]
    public void An_object_that_can_no_longer_be_read_leads_to_nothing()
    {
        var reads = 0;
        var source = new Source((id, source) => id switch
        {
            1 when reads++ < 2 => Element(new PdfArray([source.To(2), source.To(3)])),
            2 => Element(new PdfArray([source.To(4)])),
            3 => Naming(source.To(9)),
            _ => PdfNull.Instance,
        });

        Of(source).Should().BeNull();
    }

    private static PdfReference? Of(Source source) => new ElementPages(new ChainEnds()).Of(source.To(1));

    private static PdfDictionary Naming(PdfReference page)
    {
        var element = new PdfDictionary();
        element.Set(Pg, page);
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

        public int Reads { get; private set; }

        public int MostHeld { get; private set; }

        public PdfReference To(int number) => new(new PdfObjectId(number), this);

        public PdfObject GetObject(PdfObjectId id)
        {
            if (++Reads % 250 == 0)
            {
                GC.Collect();
                _ = _given.RemoveAll(given => !given.IsAlive);
                MostHeld = Math.Max(MostHeld, _given.Count);
            }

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
