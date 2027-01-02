namespace AdCodicem.Pdf.Html.Tests.Layout.Flex;

/// <summary>Where the items of a flexible box are, by CSS Flexible Box Layout 1. Each place is the one Chromium 159 has; the sections are of that specification.</summary>
public class FlexLayoutTests
{
    /// <summary>Items are beside each other. They are in the order they are written, as wide as what they hold, and as high as the line (sections 3, 9.7).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; '><div id=a style='width: 100px; height: 20px'></div><div id=b style='width: 50px; height: 40px'></div></div>",
        "c 0 0 800 40, a 0 0 100 20, b 100 0 50 40")]
    [InlineData("<div id=c style='display: flex; '><div id=a><b style='display: block; width: 60px; height: 30px'></b></div><div id=b><b style='display: block; width: 40px; height: 50px'></b></div></div>",
        "c 0 0 800 50, a 0 0 60 50, b 0 0 60 30, b 60 0 40 50, b 60 0 40 50")]
    [InlineData("<div id=c style='display: flex; flex-direction: row-reverse'><div id=a style='width: 100px; height: 20px'></div><div id=b style='width: 50px; height: 20px'></div></div>",
        "c 0 0 800 20, a 700 0 100 20, b 650 0 50 20")]
    [InlineData("<div id=c style='display: flex; direction: rtl'><div id=a style='width: 100px; height: 20px'></div><div id=b style='width: 50px; height: 20px'></div></div>",
        "c 0 0 800 20, a 700 0 100 20, b 650 0 50 20")]
    [InlineData("<div id=c style='display: flex; direction: rtl; flex-direction: row-reverse'><div id=a style='width: 100px; height: 20px'></div><div id=b style='width: 50px; height: 20px'></div></div>",
        "c 0 0 800 20, a 0 0 100 20, b 100 0 50 20")]
    public void Items_are_beside_each_other(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>The margins of items never collapse. Neither with each other, nor with those of the box, nor with what comes after it (section 3).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 300px; margin-bottom: 10px'><div id=a style='margin: 20px 5px; width: 10px; height: 10px'></div><div id=b style='margin: 0 5px; width: 10px; height: 10px'></div></div><div id=n style='margin-top: 15px; height: 5px'></div>",
        "c 0 0 300 50, a 5 20 10 10, b 25 0 10 10, n 0 65 800 5")]
    [InlineData("<div id=o><div id=c style='display: flex; flex-direction: column'><div id=a style='margin: 20px 0; height: 10px'></div><div id=b style='margin: 20px 0; height: 10px'></div></div></div>",
        "o 0 0 800 100, c 0 0 800 100, a 0 20 800 10, b 0 70 800 10")]
    [InlineData("<div id=c style='display: flex; '><div id=a style='width: 100px'><div id=x style='margin: 10px 0; height: 5px'></div></div></div>",
        "c 0 0 800 25, a 0 0 100 25, x 0 10 100 5")]
    public void The_margins_of_items_never_collapse(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A flexible box is beside a float or under it. It is a block that no float goes in (section 3).</summary>
    [Theory]
    [InlineData("<div id=f style='float: left; width: 100px; height: 50px'></div><div id=c style='display: flex; '><div id=a style='flex: 1; height: 20px'></div></div>",
        "f 0 0 100 50, c 100 0 700 20, a 100 0 700 20")]
    [InlineData("<div id=f style='float: left; width: 500px; height: 50px'></div><div id=c style='display: flex; width: 400px'><div id=a style='flex: 1; height: 20px'></div></div>",
        "f 0 0 500 50, c 0 50 400 20, a 0 50 400 20")]
    [InlineData("<div id=c style='display: flex; '><div id=a style='float: left; width: 100px'><b style='float: left; width: 20px; height: 10px'></b></div><div id=b style='clear: both; width: 50px'></div></div>",
        "c 0 0 800 10, a 0 0 100 10, b 0 0 20 10, b 100 0 50 10")]
    public void A_flexible_box_is_beside_a_float_or_under_it(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Items grow into the room there is. Each by its share of it; of less than a whole, that part of it alone (section 9.7).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex: 1; height: 10px'></div><div id=b style='flex: 2'></div></div>",
        "c 0 0 300 10, a 0 0 100 10, b 100 0 200 10")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex: 1 1 auto; height: 10px'><b style='display: block; width: 50px; height: 10px'></b></div><div id=b style='flex: 1 1 auto'><b style='display: block; width: 150px; height: 10px'></b></div></div>",
        "c 0 0 300 10, a 0 0 100 10, b 0 0 50 10, b 100 0 200 10, b 100 0 150 10")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex: .25 0 50px; height: 10px'></div><div id=b style='flex: .25 0 50px'></div></div>",
        "c 0 0 300 10, a 0 0 100 10, b 100 0 100 10")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex: 1 0 0; max-width: 50px; height: 10px'></div><div id=b style='flex: 1 0 0'></div><div id=e style='flex: 1 0 0; min-width: 180px'></div></div>",
        "c 0 0 300 10, a 0 0 50 10, b 50 0 70 10, e 120 0 180 10")]
    [InlineData("<div id=c style='display: flex; width: 300px; gap: 30px'><div id=a style='flex: 1; height: 10px'></div><div id=b style='flex: 1'></div><div id=e style='flex: 1'></div></div>",
        "c 0 0 300 10, a 0 0 80 10, b 110 0 80 10, e 220 0 80 10")]
    public void Items_grow_into_the_room_there_is(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Items shrink to the room there is. Each by its share times what it starts from; no less than what it holds needs (section 9.7).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex: 0 1 200px; height: 10px'></div><div id=b style='flex: 0 1 400px'></div></div>",
        "c 0 0 300 10, a 0 0 100 10, b 100 0 200 10")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex: 0 2 300px; height: 10px'></div><div id=b style='flex: 0 1 300px'></div></div>",
        "c 0 0 300 10, a 0 0 100 10, b 100 0 200 10")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex: 0 .25 400px; height: 10px'></div><div id=b style='flex: 0 .25 100px'></div></div>",
        "c 0 0 300 10, a 0 0 320 10, b 320 0 80 10")]
    [InlineData("<div id=c style='display: flex; width: 100px'><div id=a style='flex: 0 1 100px'><b style='display: block; width: 80px; height: 10px'></b></div><div id=b style='flex: 0 1 100px; height: 10px'></div></div>",
        "c 0 0 100 10, a 0 0 80 10, b 0 0 80 10, b 80 0 20 10")]
    [InlineData("<div id=c style='display: flex; width: 100px'><div id=a style='flex: none; width: 80px; height: 10px'></div><div id=b style='flex: none; width: 80px'></div></div>",
        "c 0 0 100 10, a 0 0 80 10, b 80 0 80 10")]
    [InlineData("<div id=c style='display: flex; width: 100px'><div id=a style='flex: 0 1 100px; margin: 0 10px; padding: 0 5px; height: 10px'></div><div id=b style='flex: 0 1 100px; border: 1px solid'></div></div>",
        "c 0 0 100 10, a 10 0 44 10, b 64 0 36 10")]
    public void Items_shrink_to_the_room_there_is(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>The least width of an item is what it holds needs. Where its style says none, and it cuts nothing; no more than the width it asks for, nor than the most it may have (section 4.5).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 50px'><div id=a><b style='display: block; width: 80px; height: 10px'></b></div></div>",
        "c 0 0 50 10, a 0 0 80 10, b 0 0 80 10")]
    [InlineData("<div id=c style='display: flex; width: 50px'><div id=a style='width: 60px'><b style='display: block; width: 80px; height: 10px'></b></div></div>",
        "c 0 0 50 10, a 0 0 60 10, b 0 0 80 10")]
    [InlineData("<div id=c style='display: flex; width: 50px'><div id=a style='max-width: 70px'><b style='display: block; width: 80px; height: 10px'></b></div></div>",
        "c 0 0 50 10, a 0 0 70 10, b 0 0 80 10")]
    [InlineData("<div id=c style='display: flex; width: 50px'><div id=a style='min-width: 0'><b style='display: block; width: 80px; height: 10px'></b></div></div>",
        "c 0 0 50 10, a 0 0 50 10, b 0 0 80 10")]
    [InlineData("<div id=c style='display: flex; width: 50px'><div id=a style='overflow: hidden'><b style='display: block; width: 80px; height: 10px'></b></div></div>",
        "c 0 0 50 10, a 0 0 50 10, b 0 0 80 10")]
    [InlineData("<div id=c style='display: flex; width: 50px'><div id=a style='width: 200px'><b style='float: left; width: 40px; height: 10px'></b><b style='float: left; width: 40px; height: 10px'></b></div></div>",
        "c 0 0 50 20, a 0 0 50 20, b 0 0 40 10, b 0 10 40 10")]
    public void The_least_width_of_an_item_is_what_it_holds_needs(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>What an item starts from is its basis. A length, a percentage, or what it holds; never less than its border and its padding (section 9.2).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex-basis: 100px; width: 50px; height: 10px'></div><div id=b style='flex-basis: 20%'></div><div id=e style='flex-basis: auto; width: 40px'></div></div>",
        "c 0 0 300 10, a 0 0 100 10, b 100 0 60 10, e 160 0 40 10")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='flex-basis: content; width: 50px'><b style='display: block; width: 70px; height: 10px'></b></div><div id=b style='flex: 0 0 min-content'><b style='float: left; width: 40px; height: 10px'></b><b style='float: left; width: 40px; height: 10px'></b></div><div id=e style='flex: 0 0 max-content'><b style='float: left; width: 20px; height: 10px'></b><b style='float: left; width: 20px; height: 10px'></b></div></div>",
        "c 0 0 300 20, a 0 0 70 20, b 0 0 70 10, b 70 0 40 20, b 70 0 40 10, b 70 10 40 10, e 110 0 40 20, b 110 0 20 10, b 130 0 20 10")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='box-sizing: border-box; flex: 1; padding: 0 20px; height: 10px'></div><div id=b style='box-sizing: border-box; flex: 1; padding: 0 40px'></div></div>",
        "c 0 0 300 10, a 0 0 130 10, b 130 0 170 10")]
    [InlineData("<div id=c style='display: flex; width: 100px'><div id=a style='box-sizing: border-box; flex: 1 1 0; padding-left: 60px; height: 10px'></div><div id=b style='flex: 1 1 0'></div></div>",
        "c 0 0 100 10, a 0 0 80 10, b 80 0 20 10")]
    public void What_an_item_starts_from_is_its_basis(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Justify content places the items of a line. Where nothing grows (section 8.2).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: flex-start'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 0 0 40 10, b 40 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: flex-end'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 100 0 40 10, b 140 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: center'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 50 0 40 10, b 90 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: space-between'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 0 0 40 10, b 140 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: space-around'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 25 0 40 10, b 115 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: space-evenly'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 33.33 0 40 10, b 106.66 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: left'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 0 0 40 10, b 40 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: right'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 100 0 40 10, b 140 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: start'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 0 0 40 10, b 40 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: end'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 100 0 40 10, b 140 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; justify-content: stretch'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 0 0 40 10, b 40 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; flex-direction: row-reverse; justify-content: end'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 160 0 40 10, b 100 0 60 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; flex-direction: row-reverse; justify-content: right'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 160 0 40 10, b 100 0 60 10")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 50px; height: 50px; justify-content: right'><div id=a style='height: 10px'></div></div>",
        "c 0 0 50 50, a 0 0 50 10")]
    [InlineData("<div id=c style='display: flex; width: 200px; flex-direction: row-reverse; justify-content: left'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 200 10, a 60 0 40 10, b 0 0 60 10")]
    public void Justify_content_places_the_items_of_a_line(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Items that overflow are placed as safely as asked. What parts them has nothing to part: the two that go around an item are then safely in the middle (section 8.2).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 50px; justify-content: center'><div id=a style='flex: none; width: 40px; height: 10px'></div><div id=b style='flex: none; width: 40px'></div></div>",
        "c 0 0 50 10, a -15 0 40 10, b 25 0 40 10")]
    [InlineData("<div id=c style='display: flex; width: 50px; justify-content: safe center'><div id=a style='flex: none; width: 40px; height: 10px'></div><div id=b style='flex: none; width: 40px'></div></div>",
        "c 0 0 50 10, a 0 0 40 10, b 40 0 40 10")]
    [InlineData("<div id=c style='display: flex; width: 50px; justify-content: flex-end'><div id=a style='flex: none; width: 40px; height: 10px'></div><div id=b style='flex: none; width: 40px'></div></div>",
        "c 0 0 50 10, a -30 0 40 10, b 10 0 40 10")]
    [InlineData("<div id=c style='display: flex; width: 50px; justify-content: space-between'><div id=a style='flex: none; width: 40px; height: 10px'></div><div id=b style='flex: none; width: 40px'></div></div>",
        "c 0 0 50 10, a 0 0 40 10, b 40 0 40 10")]
    [InlineData("<div id=c style='display: flex; width: 50px; justify-content: space-around'><div id=a style='flex: none; width: 40px; height: 10px'></div><div id=b style='flex: none; width: 40px'></div></div>",
        "c 0 0 50 10, a 0 0 40 10, b 40 0 40 10")]
    [InlineData("<div id=c style='display: flex; width: 50px; justify-content: space-evenly'><div id=a style='flex: none; width: 40px; height: 10px'></div><div id=b style='flex: none; width: 40px'></div></div>",
        "c 0 0 50 10, a 0 0 40 10, b 40 0 40 10")]
    [InlineData("<div id=c style='display: flex; width: 50px; flex-direction: row-reverse; justify-content: space-between'><div id=a style='flex: none; width: 40px; height: 10px'></div><div id=b style='flex: none; width: 40px'></div></div>",
        "c 0 0 50 10, a 10 0 40 10, b -30 0 40 10")]
    public void Items_that_overflow_are_placed_as_safely_as_asked(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Auto margins take the room there is first. In a line, and across it (section 8.1).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 300px; justify-content: center'><div id=a style='width: 40px; height: 10px'></div><div id=b style='width: 40px; margin-left: auto'></div><div id=e style='width: 20px'></div></div>",
        "c 0 0 300 10, a 0 0 40 10, b 240 0 40 10, e 280 0 20 10")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='width: 40px; height: 10px; margin: 0 auto'></div><div id=b style='width: 40px; margin-right: auto'></div></div>",
        "c 0 0 300 10, a 73.33 0 40 10, b 186.66 0 40 10")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: flex-end'><div id=a style='width: 40px; height: 10px; margin: auto 0'></div><div id=b style='width: 40px; height: 10px; margin-bottom: auto'></div><div id=e style='width: 40px; height: 10px; margin-top: auto'></div></div>",
        "c 0 0 300 100, a 0 45 40 10, b 40 0 40 10, e 80 90 40 10")]
    [InlineData("<div id=c style='display: flex; width: 50px; height: 10px'><div id=a style='flex: none; width: 80px; height: 30px; margin: auto'></div></div>",
        "c 0 0 50 10, a 0 0 80 30")]
    public void Auto_margins_take_the_room_there_is_first(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Items are aligned across their line. By the box, or by what each says of itself (section 8.3).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: stretch'><div id=a style='width: 40px; height: 20px'></div><div id=b style='width: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 300 100, a 0 0 40 20, b 40 0 40 100, b 40 0 10 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: flex-start'><div id=a style='width: 40px; height: 20px'></div><div id=b style='width: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 300 100, a 0 0 40 20, b 40 0 40 30, b 40 0 10 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: flex-end'><div id=a style='width: 40px; height: 20px'></div><div id=b style='width: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 300 100, a 0 80 40 20, b 40 70 40 30, b 40 70 10 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: center'><div id=a style='width: 40px; height: 20px'></div><div id=b style='width: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 300 100, a 0 40 40 20, b 40 35 40 30, b 40 35 10 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: start'><div id=a style='width: 40px; height: 20px'></div><div id=b style='width: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 300 100, a 0 0 40 20, b 40 0 40 30, b 40 0 10 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: end'><div id=a style='width: 40px; height: 20px'></div><div id=b style='width: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 300 100, a 0 80 40 20, b 40 70 40 30, b 40 70 10 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: self-start'><div id=a style='width: 40px; height: 20px'></div><div id=b style='width: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 300 100, a 0 0 40 20, b 40 0 40 30, b 40 0 10 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: self-end'><div id=a style='width: 40px; height: 20px'></div><div id=b style='width: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 300 100, a 0 80 40 20, b 40 70 40 30, b 40 70 10 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px; align-items: center'><div id=a style='width: 40px; height: 20px; align-self: flex-end'></div><div id=b style='width: 40px; align-self: stretch'></div><div id=e style='width: 40px; height: 10px; align-self: auto'></div></div>",
        "c 0 0 300 100, a 0 80 40 20, b 40 0 40 100, e 80 45 40 10")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 10px'><div id=a style='width: 40px; height: 30px; align-self: center'></div><div id=b style='width: 40px; height: 30px; align-self: safe center'></div></div>",
        "c 0 0 300 10, a 0 -10 40 30, b 40 0 40 30")]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px'><div id=a style='width: 40px; max-height: 50px'></div><div id=b style='width: 40px; min-height: 120px'></div></div>",
        "c 0 0 300 100, a 0 0 40 50, b 40 0 40 120")]
    public void Items_are_aligned_across_their_line(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Order places items before others. Those of the same are in the order they are written (section 5.4).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='width: 10px; height: 10px; order: 1'></div><div id=b style='width: 20px'></div><div id=e style='width: 30px; order: -1'></div><div id=f style='width: 40px'></div></div>",
        "c 0 0 300 10, a 90 0 10 10, b 30 0 20 10, e 0 0 30 10, f 50 0 40 10")]
    public void Order_places_items_before_others(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Items that do not fit start a line. Lines share the height there is, and are laid in the other direction where the wrap is reversed (sections 6, 9.3).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 100px; flex-wrap: wrap'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 40px; height: 20px'></div><div id=e style='width: 10px; height: 30px'></div></div>",
        "c 0 0 100 50, a 0 0 60 10, b 60 0 40 20, e 0 20 10 30")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap'><div id=a style='width: 60px'></div><div id=b style='width: 60px'></div></div>",
        "c 0 0 100 100, a 0 0 60 50, b 0 50 60 50")]
    [InlineData("<div id=c style='display: flex; width: 100px; flex-wrap: wrap-reverse'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 30, a 0 20 60 10, b 0 0 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; flex-wrap: wrap; gap: 5px 10px'><div id=a style='width: 50px; height: 10px'></div><div id=b style='width: 45px; height: 20px'></div><div id=e style='width: 45px; height: 30px'></div></div>",
        "c 0 0 100 45, a 0 0 50 10, b 0 15 45 20, e 55 15 45 30")]
    [InlineData("<div id=c style='display: flex; width: 100px; flex-wrap: wrap'><div id=a style='width: 150px; height: 10px'></div><div id=b style='flex: 1 0 20px; height: 10px'></div></div>",
        "c 0 0 100 20, a 0 0 100 10, b 0 10 100 10")]
    [InlineData("<div id=c style='display: flex; width: 300px; flex-wrap: wrap'><div id=a style='box-sizing: border-box; flex: 0 0 33.333333%; padding: 0 10px; height: 10px'></div><div id=b style='box-sizing: border-box; flex: 0 0 33.333333%; padding: 0 10px; height: 10px'></div><div id=e style='box-sizing: border-box; flex: 0 0 33.333333%; padding: 0 10px; height: 10px'></div><div id=f style='box-sizing: border-box; flex: 0 0 33.333333%; padding: 0 10px; height: 10px'></div></div>",
        "c 0 0 300 20, a 0 0 99.98 10, b 99.98 0 99.98 10, e 199.97 0 99.98 10, f 0 10 99.98 10")]
    public void Items_that_do_not_fit_start_a_line(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Align content places the lines. Of a box that may have several, even where it has one (section 8.4).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: normal'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 0 60 10, b 0 45 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: stretch'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 0 60 10, b 0 45 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: flex-start'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 0 60 10, b 0 10 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: flex-end'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 70 60 10, b 0 80 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: center'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 35 60 10, b 0 45 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: space-between'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 0 60 10, b 0 80 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: space-around'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 17.5 60 10, b 0 62.5 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: space-evenly'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 23.33 60 10, b 0 56.66 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: start'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 0 60 10, b 0 10 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: end'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 70 60 10, b 0 80 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 20px; flex-wrap: wrap; align-content: center'><div id=a style='width: 60px; height: 20px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 20, a 0 -10 60 20, b 0 10 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 20px; flex-wrap: wrap; align-content: safe center'><div id=a style='width: 60px; height: 20px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 20, a 0 0 60 20, b 0 20 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 20px; flex-wrap: wrap; align-content: space-around'><div id=a style='width: 60px; height: 20px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 20, a 0 0 60 20, b 0 20 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap-reverse; align-content: flex-start'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 90 60 10, b 0 70 60 20")]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap-reverse; align-content: start; align-items: start'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 20px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 0 60 10, b 60 0 20 20")]
    public void Align_content_places_the_lines(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A column has its items under each other. They grow and shrink in height, where there is one to share (sections 5.1, 9.2).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px'><div id=a style='height: 10px'></div><div id=b><b style='display: block; width: 30px; height: 20px'></b></div></div>",
        "c 0 0 100 30, a 0 0 100 10, b 0 10 100 20, b 0 10 30 20")]
    [InlineData("<div id=c style='display: flex; flex-direction: column-reverse; width: 100px; height: 100px'><div id=a style='height: 10px'></div><div id=b style='height: 20px'></div></div>",
        "c 0 0 100 100, a 0 90 100 10, b 0 70 100 20")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; height: 100px'><div id=a style='flex: 1'></div><div id=b style='height: 20px'></div></div>",
        "c 0 0 100 100, a 0 0 100 80, b 0 80 100 20")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; min-height: 200px'><div id=a style='flex: 1'></div><div id=b style='height: 20px'></div></div>",
        "c 0 0 100 200, a 0 0 100 180, b 0 180 100 20")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; height: 50px'><div id=a style='height: 40px'></div><div id=b style='height: 40px'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 100 50, a 0 0 100 20, b 0 20 100 30, b 0 20 10 30")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; max-height: 50px'><div id=a style='height: 40px'></div><div id=b style='height: 40px'></div></div>",
        "c 0 0 100 50, a 0 0 100 25, b 0 25 100 25")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; height: 100px; justify-content: center; align-items: center; gap: 10px'><div id=a style='width: 20px; height: 10px'></div><div id=b><b style='display: block; width: 40px; height: 20px'></b></div></div>",
        "c 0 0 100 100, a 40 30 20 10, b 30 50 40 20, b 30 50 40 20")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; direction: rtl; align-items: flex-start'><div id=a style='width: 20px; height: 10px'></div><div id=b style='width: 30px; height: 10px; align-self: flex-end'></div></div>",
        "c 0 0 100 20, a 80 0 20 10, b 0 10 30 10")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; height: 100px'><div id=a style='box-sizing: border-box; flex: 1 1 0; padding: 20px 0'></div><div id=b style='flex: 1 1 0'></div></div>",
        "c 0 0 100 100, a 0 0 100 70, b 0 70 100 30")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; height: 200px'><div id=a style='max-height: min-content; flex-basis: 200px'><b style='display: block; width: 10px; height: 100px'></b></div><div id=b style='flex: 0 0 10px; min-height: min-content'><b style='display: block; width: 10px; height: 30px'></b></div></div>",
        "c 0 0 100 200, a 0 0 100 100, b 0 0 10 100, b 0 100 100 30, b 0 100 10 30")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; gap: 10%'><div id=a style='height: 10px'></div><div id=b style='height: 10px'></div></div>",
        "c 0 0 100 20, a 0 0 100 10, b 0 10 100 10")]
    public void A_column_has_its_items_under_each_other(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A column that wraps has its lines beside each other (sections 9.3, 9.4).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; flex-flow: column wrap; width: 200px; height: 50px'><div id=a style='height: 40px'><b style='display: block; width: 30px; height: 10px'></b></div><div id=b style='height: 40px'><b style='display: block; width: 50px; height: 10px'></b></div></div>",
        "c 0 0 200 50, a 0 0 90 40, b 0 0 30 10, b 90 0 110 40, b 90 0 50 10")]
    [InlineData("<div id=c style='display: flex; flex-flow: column wrap; width: 200px; height: 50px; align-content: flex-start'><div id=a style='height: 40px'><b style='display: block; width: 30px; height: 10px'></b></div><div id=b style='height: 40px'><b style='display: block; width: 50px; height: 10px'></b></div></div>",
        "c 0 0 200 50, a 0 0 30 40, b 0 0 30 10, b 30 0 50 40, b 30 0 50 10")]
    [InlineData("<div id=c style='display: flex; flex-flow: column wrap-reverse; width: 200px; height: 50px; align-content: flex-start'><div id=a style='height: 40px'><b style='display: block; width: 30px; height: 10px'></b></div><div id=b style='height: 40px'><b style='display: block; width: 50px; height: 10px'></b></div></div>",
        "c 0 0 200 50, a 170 0 30 40, b 170 0 30 10, b 120 0 50 40, b 120 0 50 10")]
    [InlineData("<div id=c style='display: flex; flex-flow: column wrap; width: 200px; max-height: 50px'><div id=a style='height: 40px'><b style='display: block; width: 30px; height: 10px'></b></div><div id=b style='height: 40px'><b style='display: block; width: 50px; height: 10px'></b></div></div>",
        "c 0 0 200 40, a 0 0 90 40, b 0 0 30 10, b 90 0 110 40, b 90 0 50 10")]
    public void A_column_that_wraps_has_its_lines_beside_each_other(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A percentage of the height of an item is of the one its box gives it. Where that is known: stretched to the line of a box of one line, or grown in a column that is as high as said (section 9.8).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 200px; height: 100px'><div id=a style='width: 50px'><div id=x style='height: 50%'></div></div></div>",
        "c 0 0 200 100, a 0 0 50 100, x 0 0 50 50")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><div id=x style='height: 50%'></div></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 50 40, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 200px; height: 100px'><div id=a style='flex: 1'><div id=x style='height: 50%'></div></div></div>",
        "c 0 0 200 100, a 0 0 200 100, x 0 0 200 50")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 200px'><div id=a style='flex: 0 0 60px'><div id=x style='height: 50%'></div></div></div>",
        "c 0 0 200 60, a 0 0 200 60, x 0 0 200 30")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='height: 50%'><b style='display: block; width: 50px; height: 10px'></b></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 10, b 0 0 50 10, b 50 0 0 80")]
    public void A_percentage_of_the_height_of_an_item_is_of_the_one_its_box_gives_it(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>An item with a ratio has its width from its height (sections 9.2, 9.4).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 300px; height: 100px'><div id=a style='aspect-ratio: 2 / 1'></div><div id=b style='aspect-ratio: 2 / 1; height: 20px'></div></div>",
        "c 0 0 300 100, a 0 0 200 100, b 200 0 40 20")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='aspect-ratio: 2 / 1; width: 50px'></div><div id=b style='width: 10px; height: 80px'></div></div>",
        "c 0 0 300 80, a 0 0 50 80, b 50 0 10 80")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 300px; align-items: flex-start'><div id=a style='aspect-ratio: 2 / 1; height: 20px'></div><div id=b style='aspect-ratio: 2 / 1; width: 20px'></div></div>",
        "c 0 0 300 30, a 0 0 40 20, b 0 20 20 10")]
    [InlineData("<div style='float: left; display: flex; height: 100px' id=c><div id=a style='aspect-ratio: 1'></div></div>",
        "c 0 0 100 100, a 0 0 100 100")]
    public void An_item_with_a_ratio_has_its_width_from_its_height(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A flexible box is as wide as its items. One that fits its content, of a row, of one that wraps and of a column (section 9.9).</summary>
    [Theory]
    [InlineData("<div style='float: left; display: flex; gap: 5px' id=c><div id=a><b style='float: left; width: 40px; height: 10px'></b><b style='float: left; width: 40px; height: 10px'></b></div><div id=b style='margin: 0 3px'><b style='display: block; width: 50px; height: 10px'></b></div></div>",
        "c 0 0 141 10, a 0 0 80 10, b 0 0 40 10, b 40 0 40 10, b 88 0 50 10, b 88 0 50 10")]
    [InlineData("<div id=o style='width: 60px'><div style='float: left; display: flex; gap: 5px' id=c><div id=a><b style='float: left; width: 40px; height: 10px'></b><b style='float: left; width: 40px; height: 10px'></b></div><div id=b><b style='display: block; width: 50px; height: 10px'></b></div></div></div>",
        "o 0 0 60 0, c 0 0 95 20, a 0 0 40 20, b 0 0 40 10, b 0 10 40 10, b 45 0 50 20, b 45 0 50 10")]
    [InlineData("<div id=o style='width: 60px'><div style='float: left; display: flex; flex-wrap: wrap; gap: 5px' id=c><div id=a><b style='float: left; width: 40px; height: 10px'></b><b style='float: left; width: 40px; height: 10px'></b></div><div id=b><b style='display: block; width: 50px; height: 10px'></b></div></div></div>",
        "o 0 0 60 0, c 0 0 60 35, a 0 0 60 20, b 0 0 40 10, b 0 10 40 10, b 0 25 50 10, b 0 25 50 10")]
    [InlineData("<div style='float: left; display: flex; flex-direction: column' id=c><div id=a><b style='display: block; width: 40px; height: 10px'></b></div><div id=b><b style='display: block; width: 50px; height: 10px'></b></div></div>",
        "c 0 0 50 20, a 0 0 50 10, b 0 0 40 10, b 0 10 50 10, b 0 10 50 10")]
    [InlineData("<div style='float: left; display: flex' id=c><div id=a style='flex: 0 0 100px'><b style='display: block; width: 40px; height: 10px'></b></div><div id=b style='flex: 1 1 100px'><b style='display: block; width: 50px; height: 10px'></b></div><div id=e style='width: 20px'></div></div>",
        "c 0 0 170 10, a 0 0 100 10, b 0 0 40 10, b 100 0 58.33 10, b 100 0 50 10, e 158.33 0 11.67 10")]
    [InlineData("<div style='float: left; display: flex; flex-flow: column wrap; height: 30px' id=c><div id=a style='height: 20px'><b style='display: block; width: 40px; height: 10px'></b></div><div id=b style='height: 20px'><b style='display: block; width: 50px; height: 10px'></b></div></div>",
        "c 0 0 90 30, a 0 0 40 20, b 0 0 40 10, b 40 0 50 20, b 40 0 50 10")]
    [InlineData("<div style='float: left; display: flex' id=c></div>",
        "c 0 0 0 0")]
    public void A_flexible_box_is_as_wide_as_its_items(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A box out of the flow is where it would be alone. Whatever the other items are, and it takes no gap (section 4.1).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; '><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 0 0 50 20, b 0 0 20 100")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: center; align-items: center'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 75 40 50 20, b 90 50 20 0")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: flex-end; align-items: flex-end'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 150 80 50 20, b 180 100 20 0")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: space-between; align-items: stretch'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 0 0 50 20, b 0 0 20 100")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: space-around; align-items: baseline'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 75 0 50 20, b 90 0 20 0")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; flex-direction: row-reverse'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 150 0 50 20, b 180 0 20 100")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; flex-wrap: wrap-reverse'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 0 80 50 20, b 0 0 20 100")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; flex-direction: column; justify-content: end; align-items: center'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 75 80 50 20, b 90 100 20 0")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; flex-direction: column-reverse'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 0 80 50 20, b 0 100 20 0")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; flex-direction: column; direction: rtl; align-items: flex-start'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 150 0 50 20, b 180 0 20 0")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; align-items: last baseline; gap: 30px'><div id=a style='position: absolute; width: 50px; height: 20px'></div><div id=b style='width: 20px'></div></div>",
        "c 0 0 200 100, a 0 80 50 20, b 0 100 20 0")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; align-items: center'><div id=a style='position: absolute; width: 50px; height: 20px; align-self: flex-end; top: auto; left: 5px'></div></div>",
        "c 0 0 200 100, a 5 80 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; min-height: 100px; padding: 10px; align-items: center; justify-content: center'><div id=a style='position: absolute; margin-left: 10px'><b style='display: block; width: 50px; height: 20px'></b></div></div>",
        "c 0 0 220 120, a 90 50 50 20, b 90 50 50 20")]
    public void A_box_out_of_the_flow_is_where_it_would_be_alone(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>Flexible boxes hold others (section 3).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 400px'><div id=a style='display: flex; flex: 1; justify-content: space-between'><div id=x style='width: 20px; height: 10px'></div><div id=y style='width: 20px'></div></div><div id=b style='display: flex; flex: 1; flex-direction: column; align-items: flex-end'><div id=z style='width: 30px; height: 30px'></div></div></div>",
        "c 0 0 400 30, a 0 0 200 30, x 0 0 20 10, y 180 0 20 30, b 200 0 200 30, z 370 0 30 30")]
    [InlineData("<div id=c style='display: flex; width: 400px; height: 100px; flex-direction: column'><div id=a style='display: flex; flex: 1; align-items: center'><div id=x style='width: 20px; height: 10px'></div></div><div id=b style='height: 20px'></div></div>",
        "c 0 0 400 100, a 0 0 400 80, x 0 35 20 10, b 0 80 400 20")]
    public void Flexible_boxes_hold_others(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>What an item holds follows the height it is given. A share of it, and a place from its bottom, are of the height of the line where it is stretched to that (sections 9.4, 9.8).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 200px; height: 100px'><div id=a style='position: relative; width: 50px'><div id=x style='position: absolute; bottom: 5px; width: 10px; height: 10px'></div></div></div>",
        "c 0 0 200 100, a 0 0 50 100, x 0 85 10 10")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><div id=x style='position: relative; top: 50%; height: 10px'></div></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 40 50 10, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><div id=x style='min-height: 50%'></div></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 50 40, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><div id=x style='max-height: 25%'><b style='display: block; width: 10px; height: 40px'></b></div></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 50 20, b 0 0 10 40, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><div id=x style='height: calc(50% + 1px)'></div></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 50 41, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px; overflow: hidden'><b style='display: block; width: 10px; height: 20px'></b></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, b 0 0 10 20, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='display: flex; width: 50px; align-items: center'><div id=x style='width: 10px; height: 10px'></div></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 35 10 10, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='position: relative; width: 50px'><div id=x style='position: absolute; bottom: 5px; width: 10px; height: 10px'></div></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 65 10 10, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><b id=x style='display: inline-block; width: 10px; height: 50%'></b></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 10 40, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><div id=y></div><b id=x style='display: inline-block; width: 10px; height: 50%'></b></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, y 0 0 50 0, x 0 0 10 40, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><b id=x style='float: left; width: 10px; height: 50%'></b></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 10 40, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><b id=x style='float: left; width: 10px; height: 5px'></b></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 10 5, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px; height: auto; overflow: hidden; max-height: 10px'><div id=x style='height: 20px'></div>.</div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 10, x 0 0 50 20, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'>.<b id=x style='float: left; width: 10px; height: 50%'></b></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 10 40, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'>.<b id=x style='float: left; width: 10px; height: 5px'></b><i style='position: relative; top: 5px'>.</i></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 0 10 5, b 50 0 0 80")]
    [InlineData("<div id=c style='display: flex; width: 200px; position: relative'><div id=a style='width: 50px'><div id=x style='position: absolute; bottom: 5px; right: 5px; width: 10px; height: 10px'></div></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 185 65 10 10, b 50 0 0 80")]
    public void What_an_item_holds_follows_the_height_it_is_given(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>The sizes of an item are held to what its style says. Of a percentage too, and of what it holds in a column (sections 4.5, 7).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='min-width: 50%; height: 10px'></div><div id=b style='max-width: 10%; flex: 1'></div><div id=e style='min-width: 10px; padding: 0 10px'></div></div>",
        "c 0 0 200 10, a 0 0 100 10, b 100 0 20 10, e 120 0 30 10")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; height: 50px'><div id=a style='height: 60px; overflow: hidden'><b style='display: block; width: 10px; height: 80px'></b></div><div id=b style='min-height: 20px'></div></div>",
        "c 0 0 100 50, a 0 0 100 30, b 0 0 10 80, b 0 30 100 20")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; height: 50px'><div id=a style='max-height: 30px'><b style='display: block; width: 10px; height: 80px'></b></div><div id=b style='min-height: 50%'></div></div>",
        "c 0 0 100 50, a 0 0 100 30, b 0 0 10 80, b 0 30 100 25")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 100px; height: 50px'><div id=a style='aspect-ratio: 1; width: 40px'><b style='display: block; width: 10px; height: 20px'></b></div><div id=b style='flex: none; height: 30px'></div></div>",
        "c 0 0 100 50, a 0 0 40 40, b 0 0 10 20, b 0 40 100 30")]
    [InlineData("<div id=c style='display: flex; flex-flow: row wrap; width: 100px; max-height: 50px; align-content: center'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 10px'></div></div>",
        "c 0 0 100 20, a 0 0 60 10, b 0 10 60 10")]
    [InlineData("<div id=c style='display: flex; flex-flow: column wrap; width: 200px; min-height: 50px; max-height: 20px'><div id=a style='height: 40px; width: 20px'></div><div id=b style='height: 20px; width: 20px'></div></div>",
        "c 0 0 200 50, a 0 0 20 40, b 100 0 20 20")]
    [InlineData("<div id=c style='display: flex; width: 100px'><div id=a style='min-width: calc(10px + 20%); flex: 0 1 200px; height: 10px'></div><div id=b style='flex: 0 1 100px'></div></div>",
        "c 0 0 100 10, a 0 0 66.67 10, b 66.67 0 33.33 10")]
    [InlineData("<div id=c style='display: flex; flex-direction: column; width: 200px; align-items: flex-start'><div id=a style='aspect-ratio: 2; height: 20px; min-width: 50px'></div><div id=b style='aspect-ratio: 2; height: 20px; min-width: 0'><b style='display: block; width: 60px; height: 5px'></b></div><div id=e style='aspect-ratio: 2; height: 20px; overflow: hidden'><b style='display: block; width: 60px; height: 5px'></b></div></div>",
        "c 0 0 200 60, a 0 0 50 20, b 0 20 40 20, b 0 20 60 5, e 0 40 40 20, b 0 40 60 5")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='flex: 1 1 0.001px; height: 10px'></div><div id=b style='flex: 0.00001 1 0'></div></div>",
        "c 0 0 200 10, a 0 0 200 10, b 200 0 0 10")]
    public void The_sizes_of_an_item_are_held_to_what_its_style_says(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A box out of the flow follows the side that is asked for. Left and right are those of the page in a row, and the start of a column (section 4.1).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: start; flex-direction: row-reverse'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 0 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: end; flex-direction: row-reverse'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 150 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: left; flex-direction: row-reverse'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 0 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: right'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 150 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: left'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 0 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: right; flex-direction: column'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 0 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: left; flex-direction: column-reverse'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 0 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; justify-content: space-evenly'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 75 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; align-items: self-end'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 0 80 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; align-items: self-start; direction: rtl; flex-direction: column'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 150 0 50 20")]
    [InlineData("<div id=c style='display: flex; position: relative; width: 200px; height: 100px; align-items: end; flex-wrap: wrap-reverse'><div id=a style='position: absolute; width: 50px; height: 20px'></div></div>",
        "c 0 0 200 100, a 0 80 50 20")]
    public void A_box_out_of_the_flow_follows_the_side_that_is_asked_for(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A baseline of lines is their start (section 8.4).</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 100px; height: 100px; flex-wrap: wrap; align-content: baseline'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>",
        "c 0 0 100 100, a 0 0 60 10, b 0 10 60 20")]
    public void A_baseline_of_lines_is_their_start(string body, string places) => LayoutBench.Say(body).Should().Be(places);

    /// <summary>A last baseline is of a box among others like it, which no line of a flexible box is with: the lines are at the end (CSS Box Alignment 3, section 5.3). Chromium 159 does nothing of it.</summary>
    [Fact]
    public void Lines_with_a_last_baseline_are_at_the_end() =>
        LayoutBench.Say("<div id=c style='display: flex; flex-wrap: wrap; width: 100px; height: 100px; align-content: last baseline'><div id=a style='width: 60px; height: 10px'></div><div id=b style='width: 60px; height: 20px'></div></div>")
            .Should().Be("c 0 0 100 100, a 0 70 60 10, b 0 80 60 20");

    /// <summary>An item that is not there has no box, and the line it would be in is still as high as with it (section 4.4); with no other, nor is that one wide.</summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='visibility: collapse; width: 50px; height: 50px'></div><div id=b style='width: 50px'></div></div>",
        "c 0 0 200 50, b 0 0 50 50")]
    [InlineData("<div id=c style='display: flex; gap: 10px; width: 200px'><div id=a style='width: 20px'></div><div id=b style='visibility: collapse; width: 50px; height: 50px'></div><div id=d style='flex: 1'></div></div>",
        "c 0 0 200 50, a 0 0 20 50, d 30 0 170 50")]
    [InlineData("<div id=c style='display: flex; flex-wrap: wrap; width: 100px'><div id=a style='width: 60px; height: 10px'></div><div id=b style='visibility: collapse; width: 60px; height: 50px'></div><div id=d style='width: 40px; height: 20px'></div></div>",
        "c 0 0 100 50, a 0 0 60 10, d 60 0 40 20")]
    [InlineData("<div id=c style='display: flex; width: 100px'><div id=a style='visibility: collapse; width: 60px; height: 10px'></div></div>", "c 0 0 100 10")]
    public void A_collapsed_item_leaves_its_height(string body, string places) => LayoutBench.Say(body).Should().Be(places);
}
