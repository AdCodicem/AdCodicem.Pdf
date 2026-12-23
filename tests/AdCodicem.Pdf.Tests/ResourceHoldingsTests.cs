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

    private readonly List<string> _told = [];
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
            typeof(PdfObject), typeof(List<PdfOperationEntry>),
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
        var holdings = Holdings();
        var text = new PdfString(new byte[1024 * 1024]);

        for (var i = 0; i < 63; i++)
        {
            _ = holdings.List(States, new PdfDictionary(), Entries(text), out _);
        }

        _told.Should().BeEmpty();

        _ = holdings.List(States, new PdfDictionary(), Entries(text), out _);

        _told.Should().ContainSingle();
    }

    [Fact]
    public void A_name_direct_in_a_category_counts_its_length()
    {
        var holdings = Holdings();

        _ = holdings.List(States, new PdfDictionary(), Entries(PdfName.Get(new string('n', 32 * 1024 * 1024))), out _);

        _told.Should().ContainSingle();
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
        _told.Should().BeEmpty();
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
        var holdings = Holdings();

        for (var number = 1; number <= 1_000_000; number++)
        {
            holdings.Meet(Role, new PdfObjectId(number, 0)).Should().BeTrue();
        }

        holdings.KeptForPart.Should().BeLessThan(2_000_000);
        holdings.Meet(Role, new PdfObjectId(1_000_000, 0)).Should().BeFalse();
        holdings.Meet(Role, new PdfObjectId(1_000_000, 1)).Should().BeTrue("another generation is another object");
        holdings.Meet(States, new PdfObjectId(1_000_000, 0)).Should().BeTrue("it was met as something else");
        _told.Should().BeEmpty();

        for (var i = 0; i < ResourceHoldings.MaxKept / 80; i++)
        {
            _ = holdings.Meet(States, new PdfObjectId(2_000_000 + (i * 64), 0));
        }

        _told.Should().ContainSingle();
    }

    [Fact]
    public void What_is_kept_for_the_part_outlives_its_pages_and_the_readers_tables_count_with_it()
    {
        var holdings = Holdings();
        _ = holdings.Meet(Role, new PdfObjectId(1, 0));
        var kept = holdings.KeptForPart;

        holdings.BeginPage();

        holdings.KeptForPart.Should().Be(kept).And.BePositive();
        holdings.Meet(Role, new PdfObjectId(1, 0)).Should().BeFalse();

        _tables = ResourceHoldings.MaxKept / 80;
        holdings.CheckPart();
        _told.Should().ContainSingle();
    }

    [Fact]
    public void What_was_pruned_is_let_go_once_written_or_with_its_page()
    {
        var holdings = Holdings();
        var resources = Entries(Entries(PdfInteger.Zero), "ExtGState");
        var category = holdings.List(States, new PdfDictionary(), Entries(PdfInteger.Zero), out _);
        _ = holdings.Hold(default, new PdfDictionary(), [], out _);
        _ = holdings.Hold(new PdfObjectId(1, 0), resources, [category], out _);
        _ = holdings.Hold(new PdfObjectId(2, 0), resources, [category], out _);
        holdings.Prune();

        holdings.PrunedOf(new PdfObjectId(1, 0)).Should().NotBeNull().And.BeEmpty();
        holdings.Written(new PdfObjectId(1, 0));
        holdings.PrunedOf(new PdfObjectId(1, 0)).Should().BeNull();
        holdings.PrunedOf(new PdfObjectId(2, 0)).Should().NotBeNull();

        holdings.BeginPage();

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

        holdings.Release();

        (holdings.Held, holdings.KeptForPart, holdings.Holders).Should().Be((0, 0, 0));
        holdings.Listed(States, value).Should().BeNull();
        holdings.TryDequeue(out _).Should().BeFalse();
        holdings.Meet(Role, new PdfObjectId(1, 0)).Should().BeTrue();
    }

    private ResourceHoldings Holdings() => new(() => _tables, _told.Add);

    private static PdfDictionary Entries(PdfObject value, string key = "a")
    {
        var entries = new PdfDictionary();
        entries.Set(PdfName.Get(key), value);
        return entries;
    }
}
