using AdCodicem.Pdf.Html;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the address of a resource owes as a value object.</summary>
public sealed class HtmlResourceAddressContract : ValueObjectContract<HtmlResourceAddress, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues =>
    [
        "a", "images/logo.svg", "images/a b.svg", "a%20b.svg", "%C3%A9.svg", "é.svg", ".well-known/a", "...a", "a.", "a.css?v=3", "a?../b:c/", "images/../logo.svg", "a/./b",
        "https://example.com/logo.svg", "https://example.com/", "HTTPS://example.com/a?b", "app://templates/a.css", "ab:c", "css2?family=Roboto:wght@400", "console.css", "com.css", "com10.css", "comx", "nula", "conin.css", "file:///srv/logo.svg", "FILE:///srv/a b", "file:///C:/logo.svg",
        new('a', 8192),
    ];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues =>
    [
        "", " ", "?v=3", "#top", "a#top", "/etc/passwd", "//server/a", "/a/../b", @"\\server\share", @"a\b", @"C:\logo.svg", "C:/logo.svg", "c:logo.svg", "images/", "a//b", ".", "..", "a/..", "a/.",
        "../logo.svg", "a/../../b", "a/..//b", "..%2Flogo.svg", "..%5Clogo.svg", "%2e%2e/logo.svg", "a/%2E/b", "a/.. /b", "a/. ./b", "a/%20/b", "a/ /b", "a/c:/b", "a/b:stream", "a%3Ab", "a/../https:/b",
        "a%00", "a%1f", "a%7F", "a%C2%85", "a\u007F", "a\u0085", "con", "CON.css", "a/Nul/b", "prn .css", "aux.a.b", "com1", "LPT0.css", "com\u00B9", "lpt%C2%B2", "com\u00B3.a", "ConIn$", "conout$.a", "file:///dev/nul", "a\0", "a\n", "a?\u0001", "https://", "http://[a/", @"https://example.com\a", "https://example.com/#a", "1:a",
        "file:", "file:a", "file:/a", "file://server/a", "file://localhost/a", "file:////server/a", "file:///", "file:///a/", "file:///../a", "file:///%2e%2e/a", "file:///a:b", "file:///1:/a", "file:///C:",
        "file:///C:/", "file:///C:/D:/a", new('a', 8193),
    ];
}

/// <summary>The address a resolver is given (ADR 77).</summary>
public class HtmlResourceAddressTests
{
    [Theory]
    [InlineData("images/../logo.svg", "logo.svg")]
    [InlineData("./a/b/../../c/./d.svg", "c/d.svg")]
    [InlineData("a/../b?c/../d", "b?c/../d")]
    [InlineData("a%20b", "a%20b")]
    [InlineData("https://example.com/a/../b", "https://example.com/a/../b")]
    public void Steps_that_stay_inside_are_taken_and_nothing_else_is_changed(string written, string address)
    {
        string text = (HtmlResourceAddress)written;

        text.Should().Be(address);
    }

    [Theory]
    [InlineData("/etc/passwd", "*starts from the root*")]
    [InlineData(@"\\server\a", "*no backslash*")]
    [InlineData("C:/a", "*path of Windows*")]
    [InlineData("../a", "*step*")]
    [InlineData("a%2Fb", "*separator*encoded*")]
    [InlineData("a/b:c", "*colon*")]
    [InlineData("a%01", "*control character*")]
    [InlineData("a/con.css", "*device*")]
    [InlineData("a/", "*folder*")]
    [InlineData("https://", "*no address*")]
    [InlineData("file://server/a", "*on this machine*")]
    [InlineData("FILE://server/a", "*on this machine*")]
    [InlineData("file:////server/a", "*on this machine*")]
    [InlineData("file:/x/a", "*on this machine*")]
    [InlineData("file:a//b", "*on this machine*")]
    [InlineData("file:///a//b", "*A step*")]
    [InlineData("vsmacros:///a", "*no address*")]
    [InlineData("file:///srv/?a", "*a folder*")]
    [InlineData("file:///\u00E9:/a", "*a colon*")]
    public void An_address_refused_says_the_rule_it_breaks(string written, string rule) =>
        FluentActions.Invoking(() => (HtmlResourceAddress)written).Should().Throw<ValueObjectException>().WithMessage(rule);

    [Theory]
    [InlineData("images/a%20b%C3%A9.svg?v=../../3", "images|a b\u00E9.svg")]
    [InlineData("a", "a")]
    [InlineData("https://example.com/a", "")]
    [InlineData("foo:../../a", "")]
    [InlineData("file:///srv/a", "")]
    public void The_names_of_a_relative_address_are_decoded_and_an_absolute_one_has_none(string written, string names) =>
        string.Join('|', ((HtmlResourceAddress)written).Names).Should().Be(names);

    [Theory]
    [InlineData("images/a.svg", false)]
    [InlineData("https://example.com/a", true)]
    [InlineData("file:///srv/a", true)]
    [InlineData("file:///srv/a?b:c/", true)]
    public void An_address_says_whether_it_is_absolute(string written, bool isAbsolute) =>
        ((HtmlResourceAddress)written).IsAbsolute.Should().Be(isAbsolute);

    /// <summary>Naming Files, Paths, and Namespaces, of Windows: in any case, with any extension, and with the three superscript digits.</summary>
    [Theory]
    [InlineData("CON", true)]
    [InlineData("Prn", true)]
    [InlineData("AUX", true)]
    [InlineData("Nul.txt", true)]
    [InlineData("con .css", true)]
    [InlineData("a/con.a.b", true)]
    [InlineData("CONIN$", true)]
    [InlineData("ConOut$", true)]
    [InlineData("COM0", true)]
    [InlineData("com9.css", true)]
    [InlineData("LPT1", true)]
    [InlineData("lpt\u00B9", true)]
    [InlineData("com\u00B2", true)]
    [InlineData("com\u00B3.css", true)]
    [InlineData("cons", false)]
    [InlineData("xcon", false)]
    [InlineData("a.con", false)]
    [InlineData(".con", false)]
    [InlineData("com", false)]
    [InlineData("com10", false)]
    [InlineData("coma", false)]
    [InlineData("lpt\u0661", false)]
    [InlineData("conin", false)]
    [InlineData("conout$$", false)]
    public void A_name_Windows_takes_for_a_device_is_refused(string written, bool isDevice) =>
        HtmlResourceAddress.TryCreate(written, out _).Should().Be(!isDevice);

    /// <summary>RFC 3986, section 3.1.</summary>
    [Theory]
    [InlineData("a+b:c")]
    [InlineData("a-b:c")]
    [InlineData("a.b:c")]
    [InlineData("h09:c")]
    public void A_scheme_may_have_digits_and_signs_after_its_first_letter(string written) => ((HtmlResourceAddress)written).IsAbsolute.Should().BeTrue();

    [Theory]
    [InlineData("a?b\u0001")]
    [InlineData("a?b\u0085")]
    [InlineData("foo:a\u0085b")]
    public void A_control_character_is_refused_where_no_name_has_it(string written) =>
        FluentActions.Invoking(() => (HtmlResourceAddress)written).Should().Throw<ValueObjectException>().WithMessage("*no control character*");

    [Theory]
    [InlineData("", "")]
    [InlineData("a/b/../c", "a/c")]
    [InlineData("a/../../b", "../b")]
    [InlineData("../../b", "../../b")]
    [InlineData("..", "..")]
    [InlineData("a/..", "")]
    [InlineData("a/b/.", "a/b/")]
    [InlineData("/a/../b", "/a/../b")]
    [InlineData("a:b/../c", "a:b/../c")]
    [InlineData("a\\b/../c", "a\\b/../c")]
    public void Steps_are_taken_as_far_as_they_stay_inside(string written, string expected) => HtmlResourceAddress.NormalizeValue(written).Should().Be(expected);

    [Fact]
    public void An_address_that_is_the_default_value_has_no_name() => (new HtmlResourceAddress[1])[0].Names.Should().BeEmpty();

    [Fact]
    public void Two_addresses_that_differ_by_case_are_two() => ((HtmlResourceAddress)"a.svg").Should().NotBe((HtmlResourceAddress)"A.svg");
}
