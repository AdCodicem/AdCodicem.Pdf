using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

public class CssLayersTests
{
    [Fact]
    public void A_copy_has_the_same_layers_in_the_same_order_and_what_is_added_to_it_is_in_it_alone()
    {
        var layers = new CssLayers();
        var a = layers.Named(layers.None, "a");
        var inA = layers.Named(a, "in");
        var anonymous = CssLayers.Anonymous(layers.None);
        var b = layers.Named(layers.None, "b");
        layers.Rank();

        var copy = layers.Copy(out var copies);
        var added = copy.Named(copies[a], "added");
        var last = copy.Named(copy.None, "last");
        copy.Rank();

        copy.Named(copy.None, "a").Should().BeSameAs(copies[a]).And.NotBeSameAs(a);
        copy.Named(copies[a], "in").Should().BeSameAs(copies[inA]);
        new[] { copies[inA], added, copies[a], copies[anonymous], copies[b], last, copies[layers.None] }.Select(layer => layer.Rank).Should().Equal(0, 1, 2, 3, 4, 5, 6);
        copies[layers.None].Should().BeSameAs(copy.None);
        layers.Rank();
        new[] { inA, a, anonymous, b, layers.None }.Select(layer => layer.Rank).Should().Equal(0, 1, 2, 3, 4);
    }

    /// <summary>A stylesheet of two characters a level chooses how deep they are.</summary>
    [Fact]
    public void Layers_as_deep_as_a_stylesheet_is_long_are_copied()
    {
        var layers = new CssLayers();
        var deepest = layers.None;

        for (var depth = 0; depth < 200_000; depth++)
        {
            deepest = CssLayers.Anonymous(deepest);
        }

        var copy = layers.Copy(out var copies);
        copy.Rank();

        copies.Should().HaveCount(200_001);
        copies[deepest].Rank.Should().Be(0);
        copy.None.Rank.Should().Be(200_000);
    }

    [Fact]
    public void A_layer_that_comes_after_several_nested_in_one_is_copied()
    {
        var layers = new CssLayers();
        var deepest = layers.Named(layers.Named(layers.Named(layers.None, "a"), "b"), "c");
        var after = layers.Named(layers.None, "d");

        layers.Copy(out var copies).Rank();

        copies.Should().HaveCount(5);
        new[] { copies[deepest], copies[after], copies[layers.None] }.Select(layer => layer.Rank).Should().Equal(0, 3, 4);
    }
}
