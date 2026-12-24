using System.Collections;
using System.Reflection;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>The account of what the search for the resources pages use keeps in memory.</summary>
public class ResourceHoldingsTests
{
    private static readonly PdfName Role = PdfName.Get("Role");
    private static readonly PdfName States = PdfName.Get("ExtGState");

    private int _told;
    private int _tables;

    [Fact]
    public void The_search_keeps_nothing_outside_the_account()
    {
        // The search's own fields are numbers, flags, what it was built with, and the account: a collection, a holder or a
        // category added to it would be kept without being counted.
        var fields = typeof(PdfResourceUsage).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        fields.Select(field => Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType).Distinct().Should().BeSubsetOf(
        [
            typeof(int), typeof(long), typeof(bool), typeof(ResourceHoldings), typeof(PdfObjectCopier), typeof(IO.PdfLimitGuard),
            typeof(PdfObject), typeof(List<PdfOperationEntry>), typeof(DocumentReads),
        ]);
        fields.Count(field => field.FieldType == typeof(List<PdfOperationEntry>)).Should().Be(1, "the report's entries, the caller's");
        fields.Count(field => field.FieldType == typeof(PdfObject)).Should().Be(1, "the document's form");
    }

    [Fact]
    public void The_accounts_collections_are_its_own()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        typeof(ResourceHoldings).GetFields(all).Should().OnlyContain(field => field.IsPrivate);
        typeof(ResourceHoldings).GetProperties(all).Should().NotContain(property => typeof(IEnumerable).IsAssignableFrom(property.PropertyType));
    }

    [Fact]
    public void A_string_direct_in_a_category_counts_its_length()
    {
        var holdings = Holdings(64 * 1024 * 1024);
        var text = new PdfString(new byte[1024 * 1024]);

        for (var i = 0; i < 63; i++)
        {
            _ = holdings.List(States, new PdfDictionary(), Entries(text), out _);
        }

        _told.Should().Be(0);

        _ = holdings.List(States, new PdfDictionary(), Entries(text), out _);

        _told.Should().Be(1);
    }

    [Fact]
    public void A_name_direct_in_a_category_counts_its_length()
    {
        var holdings = Holdings(64 * 1024 * 1024);

        _ = holdings.List(States, new PdfDictionary(), Entries(PdfName.Get(new string('n', 32 * 1024 * 1024))), out _);

        _told.Should().Be(1);
    }

    [Fact]
    public void A_value_of_no_category_and_one_waiting_to_be_followed_count_what_they_hold()
    {
        var value = Entries(new PdfString(new byte[60 * 1024 * 1024]));
        var (first, second) = (Holdings(), Holdings());

        _ = first.Hold(default, Entries(value), [], out _);
        _ = second.Queue(PdfName.XObject, value);

        first.Held.Should().BeInRange(60 * 1024 * 1024, 61 * 1024 * 1024);
        second.Held.Should().BeInRange(60 * 1024 * 1024, 61 * 1024 * 1024);
        _told.Should().Be(0);
    }

    [Fact]
    public void A_value_that_is_no_resource_is_not_kept()
    {
        var holdings = Holdings();

        _ = holdings.Queue(PdfName.XObject, new PdfString(new byte[1024]));
        _ = holdings.Queue(PdfName.XObject, PdfNull.Instance);

        holdings.Held.Should().Be(0);
        holdings.TryDequeue(out _).Should().BeFalse();
    }

    [Fact]
    public void A_category_counts_again_on_the_next_page_and_no_more_once_two_pages_did_not_list_it()
    {
        var holdings = Holdings();
        var value = new PdfDictionary();
        var category = holdings.List(States, value, Entries(new PdfString(new byte[1024 * 1024])), out _);
        var held = holdings.Held;

        holdings.Listed(States, value).Should().BeSameAs(category);
        holdings.Held.Should().Be(held, "it is held once");

        holdings.BeginPage();
        holdings.Held.Should().Be(0);
        holdings.Listed(States, value).Should().BeSameAs(category);
        holdings.Listed(States, value).Should().BeSameAs(category);
        holdings.Held.Should().Be(held);

        holdings.BeginPage();
        holdings.BeginPage();
        holdings.Listed(States, value).Should().BeNull();
    }

    [Fact]
    public void An_entry_kept_counts_its_place_once()
    {
        var holdings = Holdings();
        var category = holdings.List(States, new PdfDictionary(), Entries(PdfInteger.Zero), out _);
        var holder = holdings.Hold(new PdfObjectId(1, 0), new PdfDictionary(), [category], out _);
        var held = holdings.Held;

        holdings.Keep(holder, category, 0).Should().BeTrue();
        holdings.Queue(category, 0);
        var once = holdings.Held;
        holdings.Keep(holder, category, 0).Should().BeFalse();
        holdings.Queue(category, 0);

        once.Should().BeGreaterThan(held);
        holdings.Held.Should().Be(once);
    }

    [Fact]
    public void Objects_met_in_a_row_take_a_bit_and_objects_far_apart_end_the_search()
    {
        var holdings = Holdings(4_000_000);

        for (var number = 1; number <= 1_000_000; number++)
        {
            holdings.Meet(Role, new PdfObjectId(number, 0)).Should().BeTrue();
        }

        holdings.KeptForPart.Should().BeLessThan(2_000_000);
        holdings.Meet(Role, new PdfObjectId(1_000_000, 0)).Should().BeFalse();
        holdings.Meet(Role, new PdfObjectId(1_000_000, 1)).Should().BeTrue("another generation is another object");
        holdings.Meet(States, new PdfObjectId(1_000_000, 0)).Should().BeTrue("it was met as something else");
        _told.Should().Be(0);

        for (var i = 0; i < 4_000_000 / 80; i++)
        {
            _ = holdings.Meet(States, new PdfObjectId(2_000_000 + (i * 64), 0));
        }

        _told.Should().Be(1);
    }

    [Fact]
    public void What_is_kept_for_the_part_outlives_its_pages_and_the_readers_tables_count_with_it()
    {
        var holdings = Holdings(1_000);
        _ = holdings.Meet(Role, new PdfObjectId(1, 0));
        var kept = holdings.KeptForPart;

        holdings.BeginPage();

        holdings.KeptForPart.Should().Be(kept).And.BePositive();
        holdings.Meet(Role, new PdfObjectId(1, 0)).Should().BeFalse();

        // One of the 1,000 bytes' twelve entries is kept already.
        _tables = 11;
        holdings.Check();
        _told.Should().Be(0);

        _tables = 12;
        holdings.Check();
        holdings.Check();
        _told.Should().Be(1);
    }

    [Fact]
    public void What_was_pruned_is_let_go_with_its_page()
    {
        var holdings = Holdings();
        var resources = Entries(Entries(PdfInteger.Zero), "ExtGState");
        var category = holdings.List(States, new PdfDictionary(), Entries(PdfInteger.Zero), out _);
        _ = holdings.Hold(default, new PdfDictionary(), [], out _);
        _ = holdings.Hold(default, resources, [category], out _);
        _ = holdings.Hold(new PdfObjectId(1, 0), resources, [category], out _);
        _ = holdings.Hold(new PdfObjectId(2, 0), resources, [category], out _);
        holdings.Prune();

        holdings.PrunedOf(default).Should().BeNull("a font written direct has no number to be written under");
        holdings.PrunedOf(new PdfObjectId(1, 0)).Should().NotBeNull().And.BeEmpty();
        holdings.PrunedOf(new PdfObjectId(2, 0)).Should().NotBeNull();

        holdings.BeginPage();

        holdings.PrunedOf(new PdfObjectId(1, 0)).Should().BeNull();
        holdings.PrunedOf(new PdfObjectId(2, 0)).Should().BeNull();
    }

    [Fact]
    public void Released_the_account_keeps_nothing()
    {
        var holdings = Holdings();
        var value = new PdfDictionary();
        _ = holdings.List(States, value, Entries(PdfInteger.Zero), out _);
        _ = holdings.Meet(Role, new PdfObjectId(1, 0));
        _ = holdings.Queue(States, new PdfDictionary());
        _ = holdings.Hold(new PdfObjectId(1, 0), new PdfDictionary(), [], out _);

        holdings.BeginPage();
        _ = holdings.Queue(States, new PdfDictionary());
        _ = holdings.Hold(new PdfObjectId(1, 0), new PdfDictionary(), [], out _);
        holdings.Release();

        (holdings.Held, holdings.KeptForPart, holdings.Holders).Should().Be((0, 0, 0));
        holdings.Listed(States, value).Should().BeNull();
        holdings.TryDequeue(out _).Should().BeFalse();
        holdings.Spread.Should().Be(0);
        holdings.Reaches("DefaultGray").Should().BeFalse();
        holdings.Meet(Role, new PdfObjectId(1, 0)).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Released_the_account_counts_nothing_of_the_pages_before(bool turned)
    {
        const int category = 512 + 128 + (64 + 64 + 2 + 64);
        var holdings = Holdings(category);
        _ = holdings.List(States, new PdfDictionary(), Entries(PdfInteger.Zero), out _);

        if (turned)
        {
            holdings.BeginPage();
        }

        holdings.Release();

        if (!turned)
        {
            holdings.BeginPage();
        }

        _ = holdings.List(States, new PdfDictionary(), Entries(PdfInteger.Zero), out _);

        _told.Should().Be(0);
    }

    [Fact]
    public void Each_thing_kept_counts_what_it_takes()
    {
        var holdings = Holdings();
        var entries = new PdfDictionary();

        for (var i = 10; i < 26; i++)
        {
            entries.Set(PdfName.Get($"n{i}"), PdfInteger.Zero);
        }

        // A category: itself, a place an entry, its dictionary, and each key of three characters and value in it.
        var listed = 512 + (16 * 128) + 64 + (16 * (64 + 6 + 64));
        var category = holdings.List(States, new PdfDictionary(), entries, out _);
        holdings.Held.Should().Be(listed);

        // A holder: itself, a value of no category, and its bits.
        var held = listed + 1024 + (64 + 64 + 3) + (512 + 2);
        var holder = holdings.Hold(new PdfObjectId(1, 0), Entries(new PdfString(new byte[3])), [category], out _);
        holdings.Held.Should().Be(held);

        _ = holdings.Keep(holder, category, 0);
        holdings.Held.Should().Be(held + 64);
        holdings.Queue(category, 0);
        holdings.Held.Should().Be(held + 128);
        _ = holdings.Queue(States, PdfName.Get("ab"));
        holdings.Held.Should().Be(held + 128 + 64 + 64 + 4);
    }

    [Fact]
    public void What_a_value_is_written_with_is_weighed_by_its_length()
    {
        var holdings = Holdings();

        holdings.Measure(PdfName.Get("abc")).Weight.Should().Be(16 + 9);
        holdings.Measure(new PdfString(new byte[5])).Weight.Should().Be(16 + 20);
        holdings.Measure(new PdfReal(1e300)).Weight.Should().Be(16 + 350);
        holdings.Measure(new PdfReal(1.5)).Weight.Should().Be(16);
        holdings.Measure(Entries(PdfInteger.Zero)).Weight.Should().Be(16 + 19 + 16);
    }

    [Fact]
    public void As_much_as_the_bound_may_be_held_and_no_more_which_is_told_once()
    {
        var holdings = Holdings(1_000);

        _ = holdings.Queue(States, Array(new PdfString(new byte[1_000 - 64 - 128])));

        holdings.Held.Should().Be(1_000);
        _told.Should().Be(0);

        _ = holdings.Queue(States, PdfName.Get("a"));
        _ = holdings.Queue(States, PdfName.Get("a"));

        _told.Should().Be(1);

        static PdfArray Array(PdfObject value)
        {
            var array = new PdfArray(1);
            array.Add(value);
            return array;
        }
    }

    [Fact]
    public void What_the_page_and_the_part_hold_counts_together()
    {
        // A value of a page, 64 and 64 more in the queue, a name of the part's, 96 and two a character, and an object met, 80.
        var holdings = Holdings(128 + 98 + 80);
        _ = holdings.Queue(States, new PdfDictionary());
        holdings.Reach("a");
        _ = holdings.Meet(Role, new PdfObjectId(1, 0));
        (holdings.Held, holdings.KeptForPart).Should().Be((128, 178));
        _told.Should().Be(0);

        _ = holdings.Meet(States, new PdfObjectId(1, 0));

        _told.Should().Be(1);
    }

    [Fact]
    public void What_the_page_before_listed_counts_until_the_page_after_the_next()
    {
        // A category of one entry takes 512, 128 more for the entry and 194 for its dictionary.
        const int category = 512 + 128 + (64 + 64 + 2 + 64);
        var holdings = Holdings((2 * category) + 64);
        var (first, second) = (new PdfDictionary(), new PdfDictionary());
        _ = holdings.List(States, first, Entries(PdfInteger.Zero), out _);
        holdings.Held.Should().Be(category);

        // The next page lists it again, which counts it once, and another.
        holdings.BeginPage();
        _ = holdings.Listed(States, first);
        _ = holdings.List(States, second, Entries(PdfInteger.Zero), out _);
        _told.Should().Be(0);

        // Both are held still on the page after, where one more is too much.
        holdings.BeginPage();
        _told.Should().Be(0);
        _ = holdings.List(States, new PdfDictionary(), Entries(PdfInteger.Zero), out _);
        _told.Should().Be(1);
    }

    [Fact]
    public void What_a_page_listed_is_let_go_two_pages_later()
    {
        const int category = 512 + 128 + (64 + 64 + 2 + 64);
        var holdings = Holdings((2 * category) + 64);

        for (var page = 0; page < 6; page++)
        {
            holdings.BeginPage();
            _ = holdings.List(States, new PdfDictionary(), Entries(PdfInteger.Zero), out _);
        }

        _told.Should().Be(0);
    }

    [Fact]
    public void Names_that_reach_further_are_kept_up_to_the_bound_each_once()
    {
        // A name of 52 characters takes 200.
        var holdings = Holdings(10 * 200);
        holdings.Spread.Should().Be(3);
        (holdings.SpreadAt(0), holdings.SpreadAt(1), holdings.SpreadAt(2)).Should().Be(("DefaultGray", "DefaultRGB", "DefaultCMYK"), "content names them by writing a device color");

        for (var i = 0; i < 10; i++)
        {
            holdings.Reach($"{i:D52}");
            holdings.Reach($"{i:D52}");
        }

        holdings.Spread.Should().Be(3 + 10);
        _told.Should().Be(0);

        holdings.Reach("one more");

        _told.Should().Be(1);
        holdings.Reaches("one more").Should().BeFalse();
    }

    [Fact]
    public void Without_a_bound_nothing_is_too_much()
    {
        var holdings = Holdings();

        _tables = int.MaxValue;
        holdings.Check();

        _told.Should().Be(0);
    }

    private ResourceHoldings Holdings(long bound = long.MaxValue) => new(bound, () => _tables, () => _told++);

    private static PdfDictionary Entries(PdfObject value, string key = "a")
    {
        var entries = new PdfDictionary();
        entries.Set(PdfName.Get(key), value);
        return entries;
    }
}
