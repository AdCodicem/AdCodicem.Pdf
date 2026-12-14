using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

public sealed class ContainerWalkTests
{
    [Fact]
    public void A_container_held_twice_or_holding_itself_is_given_once()
    {
        var shared = new PdfDictionary();
        shared.Set(PdfName.Get("Self"), shared);
        var root = new PdfArray([shared, shared, PdfInteger.Create(1)]);
        var walk = new ContainerWalk();
        var given = new List<PdfObject>();

        walk.Push(root);

        while (walk.TryPop(out var container))
        {
            given.Add(container);

            foreach (var entry in container is PdfArray array ? [.. array] : ((PdfDictionary)container).Select(pair => pair.Value))
            {
                walk.Push(entry);
            }
        }

        given.Should().Equal(root, shared);
    }

    [Fact]
    public void A_walk_ended_before_its_last_container_starts_the_next_with_nothing_reached()
    {
        var first = new PdfArray();
        var second = new PdfDictionary();
        var walk = new ContainerWalk();
        walk.Push(first);
        walk.Push(second);
        walk.End();

        walk.Push(second);

        walk.TryPop(out var container).Should().BeTrue();
        container.Should().BeSameAs(second);
        walk.TryPop(out _).Should().BeFalse("the first walk's containers left with it");
    }

    [Theory]
    [InlineData(1_023, false)]
    [InlineData(1_024, true)]
    public void A_walk_past_the_kept_visits_leaves_the_walk_as_a_fresh_one(int count, bool released)
    {
        // Kept, a large walk's set would be cleared whole by every later walk, a time of the large walk's size each: past
        // 1,024 containers reached, the array and those it holds, a later walk grows its memory anew, as on a fresh walk.
        var small = Containers(500);
        var earlier = Containers(count);

        var fresh = Allocations.Least<ContainerWalk, int>(() => new ContainerWalk(), walk => Walk(walk, small), out _, out _);
        var after = Allocations.Least<ContainerWalk, int>(
            () =>
            {
                var walk = new ContainerWalk();
                _ = Walk(walk, earlier);
                return walk;
            },
            walk => Walk(walk, small),
            out _,
            out var walked);

        walked.Should().Be(501);

        if (released)
        {
            after.Should().Be(fresh);
        }
        else
        {
            after.Should().BeLessThan(fresh, "a walk within the bound leaves its room to the next");
        }
    }

    /// <summary>Walks <paramref name="array"/> and the containers it holds, then ends the walk: the containers given.</summary>
    private static int Walk(ContainerWalk walk, PdfArray array)
    {
        var given = 0;
        walk.Push(array);

        while (walk.TryPop(out var container))
        {
            given++;

            if (container is PdfArray held)
            {
                for (var i = 0; i < held.Count; i++)
                {
                    walk.Push(held[i]);
                }
            }
        }

        walk.End();
        return given;
    }

    private static PdfArray Containers(int count)
    {
        var array = new PdfArray(count);

        for (var i = 0; i < count; i++)
        {
            array.Add(new PdfDictionary());
        }

        return array;
    }
}
