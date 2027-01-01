using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>Where an address leads from what names it, before anything is looked at.</summary>
public class AddressResolverTests
{
    [Theory]
    [InlineData("", "a.css", "a.css")]
    [InlineData("", "/css/a.css", "css/a.css")]
    [InlineData("css/invoice.css", "../img/a.png", "img/a.png")]
    [InlineData("css/invoice.css", "a.css", "css/a.css")]
    [InlineData("css/invoice.css", "/a.css", "a.css")]
    [InlineData("css/", "a.css", "css/a.css")]
    [InlineData("css", "a.css", "a.css")]
    [InlineData("css/invoice.css", "../../../a.css", "a.css")]
    [InlineData("", "a/./b//c/../d.css", "a/b/d.css")]
    [InlineData("", "a/b/../../../c.css", "c.css")]
    [InlineData("", ".//a.css", "a.css")]
    [InlineData("", "css//../img//a.css", "css/img/a.css")]
    [InlineData("", "a//b/../../c.css", "a/c.css")]
    [InlineData("", ".//../a.css", "a.css")]
    [InlineData("", @"images\logo.png", "images/logo.png")]
    [InlineData("", @"images\..\logo.png", "logo.png")]
    [InlineData("", "a.css?v=3#top", "a.css?v=3")]
    [InlineData("", "a.css#top?", "a.css")]
    [InlineData("css/a.css", "?v=3", "css/a.css?v=3")]
    [InlineData("", @"a.css?v=c:\x", "a.css?v=c:%5Cx")]
    [InlineData("css/a.css?v=3", "#top", "css/a.css")]
    [InlineData("", " \u0001a.\n\tcss\r ", "a.css")]
    [InlineData("", "a.\tcss", "a.css")]
    [InlineData("", "a.\ncss", "a.css")]
    [InlineData("", "a.\rcss", "a.css")]
    [InlineData("", "a%20b.css", "a%20b.css")]
    [InlineData("", "...a.css", "...a.css")]
    public void A_relative_address_is_one_of_the_places(string from, string text, string expected) =>
        AddressResolver.Resolve(text, AddressResolver.ResolveBase(from, ResourceAddress.Root)).Should().BeOfType<PlacedAddress>().Which.Text.Should().Be(expected);

    [Theory]
    [InlineData("file:///srv/a.css", "file:///srv/a.css")]
    [InlineData("FILE:/srv/a.css", "file:///srv/a.css")]
    [InlineData("file://localhost/srv/a.css?x#y", "file:///srv/a.css")]
    [InlineData(@"file:\\\srv\a.css", "file:///srv/a.css")]
    [InlineData("file:///srv/../etc/a.css", "file:///etc/a.css")]
    [InlineData("file:///c:/srv/a.css", "file:///C:/srv/a.css")]
    [InlineData("file://c:/srv/a.css", "file:///C:/srv/a.css")]
    [InlineData("file:///ab/a.css", "file:///ab/a.css")]
    public void An_address_of_a_file_is_its_full_path(string text, string expected) =>
        AddressResolver.Resolve(text, ResourceAddress.Root).Should().BeOfType<FileAddress>().Which.Text.Should().Be(expected);

    [Theory]
    [InlineData("file:///srv/css/a.css", "../img/a.png", "file:///srv/img/a.png")]
    [InlineData("file:///srv/css/a.css", "/a.png", "file:///a.png")]
    [InlineData("file:///C:/css/a.css", "/a.png", "file:///C:/a.png")]
    [InlineData("file:///C:", "a.css", "file:///C:/a.css")]
    [InlineData("https://example.com/css/a.css", "../img/a.png?x#y", "https://example.com/img/a.png?x")]
    [InlineData("https://example.com/css/a.css", "//cdn.example.com/a.png", "https://cdn.example.com/a.png")]
    [InlineData("https://example.com/css/a.css", @"\\server\share\a.css", "https://server/share/a.css")]
    [InlineData("https://example.com/css/a.css", @"/\cdn.example.com/a.css", "https://cdn.example.com/a.css")]
    [InlineData("https://example.com/css/a.css", "///cdn.example.com/a.css", "https://cdn.example.com/a.css")]
    [InlineData("https://example.com/css/a.css", @"\img\a.css?\", "https://example.com/img/a.css?%5C")]
    [InlineData("app://templates/css/a.css", @"\\server\a.css", "app://server/a.css")]
    [InlineData("https://example.com/css/a.css", "/a.css", "https://example.com/a.css")]
    [InlineData("", "HTTPS://Example.com/a.css", "https://example.com/a.css")]
    [InlineData("", "app://templates/a.css", "app://templates/a.css")]
    public void An_address_is_relative_to_what_names_it(string from, string text, string expected) =>
        AddressResolver.Resolve(text, AddressResolver.ResolveBase(from, ResourceAddress.Root)).Text.Should().Be(expected);

    [Theory]
    [InlineData("%2e%2e/a.css", "*step*encoded*")]
    [InlineData("css/.%2E/a.css", "*step*encoded*")]
    [InlineData("css/%2e/a.css", "*step*encoded*")]
    [InlineData("css/..%20/a.css", "*step*periods and spaces*")]
    [InlineData("css/.. /a.css", "*step*periods and spaces*")]
    [InlineData("..%2fa.css", "*separator*encoded*")]
    [InlineData("..%5Ca.css", "*separator*encoded*")]
    [InlineData("a.css%00.png", "*control character*")]
    [InlineData("a%1F.css", "*control character*")]
    [InlineData("css/a.css:stream", "*colon*")]
    [InlineData("a.css%3A%3A$DATA", "*colon*")]
    [InlineData("./c:/a.css", "*colon*")]
    [InlineData("./a.css:stream", "*colon*")]
    [InlineData("file:///./C:/a.css", "*colon*")]
    [InlineData("aux.css", "*device*")]
    [InlineData("./https:/example.com/a.css", "*colon*")]
    [InlineData("//server/share/a.css", "*another machine*")]
    [InlineData(@"\\server\share\a.css", "*another machine*")]
    [InlineData(@"/\server\share\a.css", "*another machine*")]
    [InlineData(@"\\?\C:\a.css", "*another machine*")]
    [InlineData(@"\\.\pipe\a", "*another machine*")]
    [InlineData("file://server/share/a.css", "*another machine*")]
    [InlineData("file:////server/share/a.css", "*another machine*")]
    [InlineData("file://localhost//server/share/a.css", "*another machine*")]
    [InlineData("file:////?/C:/a.css", "*another machine*")]
    [InlineData("file:////./pipe/a", "*another machine*")]
    [InlineData(@"file:\\server\share\a.css", "*another machine*")]
    [InlineData("file:///srv/%2e%2e/a.css", "*step*encoded*")]
    [InlineData("file:///srv/..%2fa.css", "*separator*encoded*")]
    [InlineData("file:///srv/a.css:stream", "*colon*")]
    [InlineData("file:///C:a.css", "*colon*")]
    [InlineData("file:///%43:/a.css", "*colon*")]
    [InlineData("file:///1:/a.css", "*colon*")]
    [InlineData("1a:b.css", "*colon*")]
    [InlineData("file://1:/a.css", "*another machine*")]
    [InlineData(@"file:\\\\server\share\a.css", "*another machine*")]
    [InlineData("file:///C:", "*folder*")]
    [InlineData("file:///srv/css/", "*folder*")]
    [InlineData("file:///C:/D:/", "*folder*")]
    [InlineData("file:///C:a/", "*folder*")]
    [InlineData("https://\u200E", "*no address*")]
    [InlineData("file:a.css", "*no full path*")]
    [InlineData("file:", "*no full path*")]
    [InlineData("file://localhost", "*folder*")]
    [InlineData(@"C:\a.css", "*path of Windows*")]
    [InlineData("./", "*folder*")]
    [InlineData("css/", "*folder*")]
    [InlineData("#top", "*folder*")]
    [InlineData("  ", "*folder*")]
    public void An_address_that_leads_to_no_file_of_a_place_is_refused_with_the_rule_it_breaks(string text, string reason)
    {
        var refused = AddressResolver.Resolve(text, ResourceAddress.Root).Should().BeOfType<RefusedAddress>().Subject;

        refused.Text.Should().Be(text);
        refused.Reason.Should().Match(reason);
    }

    [Theory]
    [InlineData("data:text/css,a", "a.css", "*data: address*")]
    [InlineData("mailto:a@example.com", "a.css", "*no others under it*")]
    [InlineData("mailto:", "a.css", "*no others under it*")]
    [InlineData("file:///srv/css/a.css", "//server/share/a.css", "*another machine*")]
    [InlineData("file:///srv/css/a.css", @"\\server\share\a.css", "*another machine*")]
    [InlineData("//server/", "a.css", "It is relative to //server/, which is refused: It names another machine*")]
    [InlineData("https://", "a.css", "It is relative to https://, which is no address.")]
    public void An_address_is_refused_for_what_it_is_relative_to(string from, string text, string reason) =>
        AddressResolver.Resolve(text, AddressResolver.ResolveBase(from, ResourceAddress.Root)).Should().BeOfType<RefusedAddress>().Which.Reason.Should().Match(reason);

    [Theory]
    [InlineData("", "https://")]
    [InlineData("", "http://[a/")]
    [InlineData("https://example.com/", @"\\?\C:\a.css")]
    [InlineData("https://example.com/", "//")]
    [InlineData("vsmacros://C.", "/a.css")]
    [InlineData("", "vsmacros:///a.css")]
    [InlineData("https://example.com/", "a|/windows/win.ini")]
    public void A_text_that_is_no_address_is_read_as_none(string from, string text) =>
        AddressResolver.Resolve(text, AddressResolver.ResolveBase(from, ResourceAddress.Root)).Should().Be(new UnreadableAddress(text));

    [Theory]
    [InlineData("", 8192, true)]
    [InlineData("", 8193, false)]
    [InlineData("css/", 8188, true)]
    [InlineData("css/", 8189, false)]
    [InlineData("file:///srv/", 8180, true)]
    [InlineData("file:///srv/", 8181, false)]
    [InlineData("https://example.com/", 8172, true)]
    [InlineData("https://example.com/", 8173, false)]
    public void An_address_has_8192_characters_at_most_with_what_it_is_relative_to(string from, int length, bool isResolved)
    {
        var address = AddressResolver.Resolve(new string('a', length), AddressResolver.ResolveBase(from, ResourceAddress.Root));

        address.Should().Match<ResourceAddress>(resolved => resolved is RefusedAddress != isResolved);
        (isResolved || address is RefusedAddress { Reason: "It is longer than 8192 characters." }).Should().BeTrue();
    }

    [Fact]
    public void An_address_too_long_as_it_is_written_is_refused_even_if_its_steps_make_it_short() =>
        AddressResolver.Resolve(string.Concat(Enumerable.Repeat("./", 4096)) + "a", ResourceAddress.Root)
            .Should().BeOfType<RefusedAddress>().Which.Reason.Should().Be("It is longer than 8192 characters.");

    [Fact]
    public void A_data_address_is_as_long_as_what_it_holds() =>
        AddressResolver.Resolve($"DATA:,{new string('a', 10_000)}", ResourceAddress.Root).Should().BeOfType<DataAddress>();

    [Fact]
    public void Steps_are_followed_however_many()
    {
        var path = string.Concat(Enumerable.Repeat("a/", 500_000)) + string.Concat(Enumerable.Repeat("../", 500_000)) + "b";

        AddressPath.Follow(string.Empty, path).Should().Be("b");
    }
}
