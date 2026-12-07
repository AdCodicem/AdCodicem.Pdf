using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The buffer the writer gathers an object stream's objects in (M03, slice 4): grown for an object larger than a group, given
/// back once it is written, and refusing, typed, an object no array holds.
/// </summary>
public sealed class ObjectStreamGroupTests
{
    [Fact]
    public void A_buffer_grown_for_a_large_object_is_given_back_keeping_what_the_group_holds()
    {
        using var group = new ObjectStreamGroup();
        "1 0 obj"u8.CopyTo(group.GetSpan(7));
        group.Advance(7);
        group.Add(1, 0);

        _ = group.GetSpan(1024 * 1024);
        group.Advance(1024 * 1024);
        group.Capacity.Should().BeGreaterThan(1024 * 1024);

        group.Truncate(7);
        group.Shrink();

        group.Capacity.Should().BeLessThanOrEqualTo(2 * ObjectStreamGroup.MaxDecodedLength);
        group.From(0).ToArray().Should().Equal("1 0 obj"u8.ToArray());
        group.Count.Should().Be(1);
    }

    [Fact]
    public void Memory_and_span_give_the_same_room_after_what_the_group_holds()
    {
        using var group = new ObjectStreamGroup();
        "ab"u8.CopyTo(group.GetMemory(2).Span);
        group.Advance(2);

        var room = group.GetMemory(100_000);
        room.Length.Should().BeGreaterThanOrEqualTo(100_000);
        room.Span[0] = (byte)'c';
        group.Advance(1);

        group.From(0).ToArray().Should().Equal("abc"u8.ToArray());
        FluentActions.Invoking(() => group.Advance(-1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => group.GetSpan(-1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_buffer_of_a_groups_size_is_kept()
    {
        using var group = new ObjectStreamGroup();
        var capacity = group.Capacity;

        group.Shrink();

        group.Capacity.Should().Be(capacity);
    }

    [Fact]
    public void An_object_no_array_holds_is_refused_typed_and_nothing_is_rented_for_it()
    {
        using var group = new ObjectStreamGroup();
        group.GetSpan(1)[0] = (byte)'1';
        group.Advance(1);

        FluentActions.Invoking(() => group.GetSpan(Array.MaxLength)).Should().Throw<PdfWriteException>().WithMessage("An object serializes to more bytes than an array holds*");
        group.Length.Should().Be(1);
    }

    [Fact]
    public void An_object_fits_beside_the_group_up_to_64_KB_decoded_header_included()
    {
        using var group = new ObjectStreamGroup();
        _ = group.GetSpan(10);
        group.Advance(10);
        group.Add(1, 0);

        // Entries "1 0 " and "2 10 ": nine bytes of header, then ten bytes of the first object and the second's.
        _ = group.GetSpan(65_517);
        group.Advance(65_517);
        group.Fits(2, 10).Should().BeTrue("9 + 10 + 65,517 bytes is 64 KB");

        _ = group.GetSpan(1);
        group.Advance(1);
        group.Fits(2, 10).Should().BeFalse("one byte more is past 64 KB");
    }

    [Fact]
    public void An_object_fits_a_group_of_its_own_up_to_64_KB_decoded_header_included()
    {
        using var group = new ObjectStreamGroup();
        _ = group.GetSpan(10);
        group.Advance(10);
        group.Add(1, 0);

        // Alone, its entry is "2 0 ": four bytes of header.
        _ = group.GetSpan(65_532);
        group.Advance(65_532);
        group.FitsAlone(2, 10).Should().BeTrue("4 + 65,532 bytes is 64 KB");

        _ = group.GetSpan(1);
        group.Advance(1);
        group.FitsAlone(2, 10).Should().BeFalse("one byte more is past 64 KB");
    }

    [Fact]
    public void A_buffer_of_twice_a_groups_size_is_kept()
    {
        using var group = new ObjectStreamGroup();
        _ = group.GetSpan((64 * 1024) + 1);
        group.Capacity.Should().Be(2 * 64 * 1024);

        group.Shrink();

        group.Capacity.Should().Be(2 * 64 * 1024);
    }

    [Fact]
    public void The_room_asked_is_given_without_growing_when_the_buffer_has_it_and_no_more_is_advanced()
    {
        using var group = new ObjectStreamGroup();
        "ab"u8.CopyTo(group.GetSpan(2));
        group.Advance(2);
        var capacity = group.Capacity;

        group.GetSpan(capacity - 2).Length.Should().Be(capacity - 2);
        group.Capacity.Should().Be(capacity, "the room asked is the room left");

        FluentActions.Invoking(() => group.Advance(capacity - 1)).Should().Throw<ArgumentOutOfRangeException>();
        group.Length.Should().Be(2);
        group.Advance(capacity - 2);
        group.Length.Should().Be(capacity);
    }
}
