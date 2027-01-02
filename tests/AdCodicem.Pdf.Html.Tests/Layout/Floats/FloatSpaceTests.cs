using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Layout.Floats;

/// <summary>Holds the room that floats leave to what it is when each of them is gone through.</summary>
public class FloatSpaceTests
{
    private const int Width = 20;

    /// <summary>A place no float is at.</summary>
    [Fact]
    public void A_block_with_no_float_has_all_its_room()
    {
        new FloatSpace().Find(Of(3), Of(10), Of(5), Of(2)).Should().Be(new FloatRoom(Of(3), Of(10), Until: null, IsNarrowed: false));
    }

    [Theory]
    [InlineData(Keyword.Left, 7)]
    [InlineData(Keyword.Right, 4)]
    [InlineData(Keyword.Both, 7)]
    [InlineData(Keyword.None, null)]
    public void What_is_to_be_clear_of_floats_is_under_those_of_the_side_it_asks(object sides, int? bottom)
    {
        var space = new FloatSpace();
        space.Add(Of(0), Of(0), isRight: false, Of(3), Of(7));
        space.Add(Of(17), Of(0), isRight: true, Of(3), Of(4));
        space.Add(Of(3), Of(0), isRight: false, Of(3), Of(2));

        space.BottomOf((Keyword)sides).Should().Be(bottom is { } place ? Of(place) : null);
    }

    [Fact]
    public void Nothing_is_to_be_clear_of_where_no_float_is()
    {
        new FloatSpace().BottomOf(Keyword.Both).Should().BeNull();
    }

    /// <summary>Whatever the floats are, the margins less than nothing that make them narrower than that among them.</summary>
    [Fact]
    public void The_room_is_what_the_floats_leave_when_each_is_gone_through() =>
        Check.One(Campaign.Properties, Prop.ForAll(Floats().ToArbitrary(), floats =>
        {
            var space = new FloatSpace();
            List<(int Left, int Top, int Right, int Bottom, bool IsRight)> all = [];

            foreach (var (top, isRight, width, height) in floats)
            {
                var (left, at) = space.PlaceOf(Of(0), Of(Width), Of(top), isRight, Of(width));
                var lowest = all.Count == 0 ? top : Math.Max(top, all.Max(one => one.Top));
                var expected = Enumerable.Range(lowest, 200).First(place => RoomIn(all, place, place) is var room && (!room.IsNarrowed || width <= room.Right - room.Left));
                var (from, to, _) = RoomIn(all, expected, expected);
                (left, at).Should().Be((Of(isRight ? to - width : from), Of(expected)));
                space.Add(left, at, isRight, Of(width), Of(height));
                all.Add(((int)left.Pixels, expected, (int)left.Pixels + width, expected + height, isRight));
            }

            for (var top = -1; top < 60; top++)
            {
                for (var height = 0; height < 20; height += 5)
                {
                    var room = space.Find(Of(0), Of(Width), Of(top), Of(height));
                    var expected = RoomIn(all, top, top + height);

                    if ((room.Left, room.Width, room.IsNarrowed) != (Of(expected.Left), Of(expected.Right - expected.Left), expected.IsNarrowed))
                    {
                        throw new InvalidOperationException($"{room} at {top} over {height}, and not {expected}, with {string.Join(", ", all)}.");
                    }

                    // Nothing changes before the place it says.
                    var until = room.Until is { } next ? (int)next.Pixels : 60;

                    if (height == 0 && (until <= top && until < 60 || Enumerable.Range(top, Math.Max(until - top, 0)).Any(place => RoomIn(all, place, place) != expected)))
                    {
                        throw new InvalidOperationException($"The room changes after {top} before {until}, with {string.Join(", ", all)}.");
                    }
                }
            }
        }));

    /// <summary>Past as many steps, those put together leave no more room than each, and no other step is taken with them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stair_of_more_steps_than_are_kept_leaves_no_more_room_than_there_is(bool isPast)
    {
        const int Count = (FloatSide.MostSteps * 2) + 10;
        var space = new FloatSpace();

        for (var index = 0; index < Count; index++)
        {
            // Each comes in more and ends higher than the one before, or is under it and comes in more, then less.
            var (top, height, width) = isPast ? (index, 1, 100 + (index % 7)) : (0, Count - index, index + 1);
            space.Add(Of(0), Of(top), isRight: false, Of(width), Of(height));
        }

        for (var place = 0; place < Count; place++)
        {
            int At(int at) => isPast ? 100 + (at % 7) : Count - at;
            var room = space.Find(Of(0), Of(5000), Of(place), Of(0));
            var around = Enumerable.Range(Math.Max(place - 8, 0), 17).Where(static at => at < Count).Max(At);

            room.Left.Should().BeGreaterThanOrEqualTo(Of(At(place))).And.BeLessThanOrEqualTo(Of(around));
        }
    }

    /// <summary>As many as are kept are each told apart, and one more puts them together.</summary>
    [Theory]
    [InlineData(false, FloatSide.MostSteps, FloatSide.MostSteps)]
    [InlineData(false, FloatSide.MostSteps + 1, (FloatSide.MostSteps / 2) + 1)]
    [InlineData(true, FloatSide.MostSteps, FloatSide.MostSteps)]
    [InlineData(true, FloatSide.MostSteps + 1, (FloatSide.MostSteps / 2) + 2)]
    public void A_stair_has_so_many_steps(bool isPast, int count, int steps)
    {
        var space = new FloatSpace();

        for (var index = 0; index < count; index++)
        {
            space.Add(Of(0), Of(isPast ? index : 0), isRight: false, Of(isPast ? 100 + (index % 7) : index + 1), Of(isPast ? 1 : count - index));
        }

        var found = 0;

        for (LayoutUnit? place = Of(0); place is { } top && space.Find(Of(0), Of(5000), top, Of(0)) is { IsNarrowed: true, Until: var until }; place = until)
        {
            found++;
        }

        found.Should().Be(steps);
    }

    [Fact]
    public void A_stair_of_many_steps_is_not_copied_to_try_something()
    {
        var space = new FloatSpace();

        for (var index = 0; index < 100; index++)
        {
            (space.Copy(Of(0)) is null).Should().Be(index > 63, $"what is above the first counts, and there are {index} floats");
            space.Add(Of(0), Of(0), isRight: false, Of(index + 1), Of(100 - index));
        }
    }

    /// <summary>It is as wide as what a margin less than nothing has left of it.</summary>
    [Fact]
    public void A_float_of_no_height_takes_no_room()
    {
        var space = new FloatSpace();
        space.Add(Of(0), Of(0), isRight: false, Of(5), Of(0));

        space.Find(Of(0), Of(10), Of(0), Of(5)).IsNarrowed.Should().BeFalse();
    }

    private static (int Left, int Right, bool IsNarrowed) RoomIn(List<(int Left, int Top, int Right, int Bottom, bool IsRight)> floats, int top, int bottom)
    {
        var there = floats.Where(one => one.Bottom > top && (one.Top < bottom || one.Top <= top) && one.Bottom > one.Top && one.Right > one.Left).ToList();
        var left = there.Where(one => !one.IsRight).Select(one => one.Right).Append(0).Max();
        var right = there.Where(one => one.IsRight).Select(one => one.Left).Append(Width).Min();

        return (left, right, left != 0 || right != Width);
    }

    private static Gen<(int Top, bool IsRight, int Width, int Height)[]> Floats() =>
        (from down in Gen.Choose(0, 3)
         from isRight in Gen.Elements(true, false)
         from width in Gen.Frequency((5, Gen.Choose(0, 12)), (1, Gen.Choose(-3, 25)))
         from height in Gen.Frequency((5, Gen.Choose(0, 12)), (1, Gen.Choose(-2, 30)))
         select (down, isRight, width, height)).ArrayOf().Select(all =>
         {
             var top = 0;

             return all.Take(12).Select(one => (top += one.down, one.isRight, one.width, one.height)).ToArray();
         });

    private static LayoutUnit Of(int pixels) => LayoutUnit.Of(pixels);
}
