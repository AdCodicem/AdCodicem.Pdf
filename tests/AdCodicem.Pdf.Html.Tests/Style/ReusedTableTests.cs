using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>A table filled for one element after the other gives back the room one of them took.</summary>
public class ReusedTableTests
{
    [Fact]
    public void A_table_keeps_its_room_for_an_element_like_the_last_one_and_gives_it_back_after_a_small_one()
    {
        Dictionary<string, int> table = new(StringComparer.OrdinalIgnoreCase);
        Fill(1_000);
        var room = table.Capacity;

        table.Empty();

        table.Should().BeEmpty();
        table.Capacity.Should().Be(room);

        Fill(1);
        table.Empty();

        table.Should().BeEmpty();
        table.Capacity.Should().BeLessThan(10);
        Fill(1);
        table.Should().ContainKey("A0", "it compares as it did");

        void Fill(int count)
        {
            for (var index = 0; index < count; index++)
            {
                table.Add($"a{index}", index);
            }
        }
    }

    [Fact]
    public void A_small_table_keeps_its_room()
    {
        Dictionary<int, int> table = new(40) { [1] = 1 };
        var room = table.Capacity;

        table.Empty();

        table.Capacity.Should().Be(room);
    }
}
