using AdCodicem.Pdf.Html.Resources;
using Microsoft.Win32.SafeHandles;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>A folder allowed gives the files under it, and no other, whatever the address and the links say.</summary>
public sealed class FolderPlaceTests : IDisposable
{
    private readonly TemplateFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData("site.css")]
    [InlineData("css/../site.css")]
    [InlineData("../site.css")]
    [InlineData("/site.css")]
    [InlineData("site%2Ecss?v=3")]
    public async Task A_file_under_the_folder_is_given(string address) =>
        (await TextOf(await AskAsync(address))).Should().Be("p { color: red }");

    [Fact]
    public async Task A_file_under_the_folder_is_given_by_its_full_address()
    {
        _folder.Write("templates/my css/é.css", "e");

        (await TextOf(await AskAsync(_folder.AddressOf("templates/my css/é.css")))).Should().Be("e");
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("/../templates/")]
    public async Task The_folder_may_be_written_in_several_ways(string end) =>
        (await TextOf(await AskAsync("site.css", new FolderPlace(_folder.Allowed + end)))).Should().Be("p { color: red }");

    [Theory]
    [InlineData("gone.css")]
    [InlineData("gone/site.css")]
    [InlineData("site.css/a")]
    [InlineData("css")]
    [InlineData("secret.css")]
    [InlineData("%252e%252e/secret.css")]
    [InlineData("%c0%ae%c0%ae/secret.css")]
    public async Task What_is_not_there_is_missing(string address)
    {
        Directory.CreateDirectory(_folder.PathOf("templates/css"));

        (await AskAsync(address)).Value.Should().BeOfType<HtmlResourceMissing>();
    }

    [Fact]
    public async Task A_path_no_system_takes_is_missing() =>
        (await AskAsync(new string('a', 8000), new FolderPlace(Path.Join(_folder.Allowed, new string('a', 30_000))))).Value.Should().BeOfType<HtmlResourceMissing>();

    [Theory]
    [InlineData("secret.css")]
    [InlineData("templates/../secret.css")]
    [InlineData("templates-of-others/site.css")]
    [InlineData("gone.css")]
    public async Task A_file_outside_the_folder_is_not_its_own(string name)
    {
        _folder.Write("templates-of-others/site.css", "secret");

        (await AskAsync(_folder.AddressOf("templates")[..^"templates".Length] + name)).Value.Should().BeOfType<ResourceElsewhere>();
    }

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("https://example.com/site.css")]
    public async Task Addresses_of_elsewhere_are_not_its_own(string address) =>
        (await AskAsync(address)).Value.Should().BeOfType<ResourceElsewhere>();

    [Fact]
    public async Task A_link_to_a_file_outside_is_refused()
    {
        File.CreateSymbolicLink(_folder.PathOf("templates/link.css"), _folder.PathOf("secret.css"));
        File.CreateSymbolicLink(_folder.PathOf("templates/relative.css"), Path.Combine("..", "secret.css"));
        File.CreateSymbolicLink(_folder.PathOf("templates/again.css"), "link.css");

        // A name that starts as the folder's own does.
        _folder.Write("templates-of-others/site.css", "secret");
        File.CreateSymbolicLink(_folder.PathOf("templates/beside.css"), _folder.PathOf("templates-of-others/site.css"));

        foreach (var address in new[] { "link.css", "relative.css", "again.css", "beside.css", _folder.AddressOf("templates/link.css") })
        {
            (await AskAsync(address)).Value.Should().BeOfType<HtmlResourceRefused>().Which.Reason.Should().Match("*link leads out*");
        }
    }

    [Fact]
    public async Task A_link_to_a_folder_outside_is_refused()
    {
        _folder.Write("others/site.css", "secret");
        Directory.CreateSymbolicLink(_folder.PathOf("templates/css"), _folder.PathOf("others"));

        (await AskAsync("css/site.css")).Value.Should().BeOfType<HtmlResourceRefused>().Which.Reason.Should().Match("*link leads out*");
    }

    [Fact]
    public async Task Links_that_stay_under_the_folder_are_followed()
    {
        _folder.Write("templates/v2/site.css", "2");
        Directory.CreateSymbolicLink(_folder.PathOf("templates/current"), "v2");
        File.CreateSymbolicLink(_folder.PathOf("templates/current.css"), Path.Combine("current", "site.css"));
        Directory.CreateSymbolicLink(_folder.PathOf("alias"), _folder.Allowed);

        (await TextOf(await AskAsync("current.css"))).Should().Be("2");
        (await TextOf(await AskAsync("current/site.css", new FolderPlace(_folder.PathOf("alias"))))).Should().Be("2");
    }

    /// <summary>Windows takes the steps of a link by their text, and the other systems from where the links before them lead.</summary>
    [Fact]
    public async Task A_link_that_goes_up_through_another_leads_where_the_system_has_it_lead()
    {
        _folder.Write("templates/rel/v2/site.css", "2");
        _folder.Write("templates/rel/real.css", "beside v2");
        Directory.CreateSymbolicLink(_folder.PathOf("templates/current"), Path.Combine("rel", "v2"));
        File.CreateSymbolicLink(_folder.PathOf("templates/link.css"), Path.Combine("current", ".", "..", ".", "real.css"));

        var before = await AskAsync("link.css");
        _folder.Write("templates/real.css", "beside current");
        var after = await TextOf(await AskAsync("link.css"));

        if (OperatingSystem.IsWindows())
        {
            before.Value.Should().BeOfType<HtmlResourceMissing>();
            after.Should().Be("beside current");
        }
        else
        {
            (await TextOf(before)).Should().Be("beside v2");
            after.Should().Be("beside v2");
        }

        File.ReadAllText(_folder.PathOf("templates/link.css")).Should().Be(after);
    }

    /// <summary>Windows reads the steps by their text, and finds the file.</summary>
    [Theory]
    [InlineData("site.css/.")]
    [InlineData("site.css/")]
    [InlineData("site.css/../site.css")]
    [InlineData("gone/../site.css")]
    [InlineData("other.css/")]
    public async Task A_link_that_goes_through_what_is_no_folder_leads_nowhere(string target)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows takes the steps of a link by their text.");
        _folder.Write("templates/site.css", "1");
        File.CreateSymbolicLink(_folder.PathOf("templates/other.css"), "site.css");
        File.CreateSymbolicLink(_folder.PathOf("templates/link.css"), target);

        var reading = () => File.ReadAllText(_folder.PathOf("templates/link.css"));

        reading.Should().Throw<IOException>();
        (await AskAsync("link.css")).Value.Should().BeOfType<HtmlResourceMissing>();
    }

    [Fact]
    public async Task A_link_that_goes_up_past_the_root_stays_there()
    {
        File.CreateSymbolicLink(_folder.PathOf("templates/up.css"), Path.Combine([.. Enumerable.Repeat("..", 60), "nothing.css"]));

        (await AskAsync("up.css")).Value.Should().BeOfType<HtmlResourceRefused>().Which.Reason.Should().Match("*link leads out*");

        _folder.Write("templates/site.css", "1");
        var full = _folder.PathOf("templates/site.css");
        File.CreateSymbolicLink(_folder.PathOf("templates/down.css"), Path.Combine([.. Enumerable.Repeat("..", 60), full[Path.GetPathRoot(full)!.Length..]]));

        (await TextOf(await AskAsync("down.css"))).Should().Be("1");
    }

    [Fact]
    public async Task The_file_opened_is_the_one_the_links_lead_to()
    {
        _folder.Write("templates/v2/site.css", "2");
        File.CreateSymbolicLink(_folder.PathOf("templates/current.css"), Path.Combine("v2", "site.css"));
        var opened = string.Empty;

        var answer = await AskAsync("current.css", new FolderPlace(_folder.Allowed, file =>
        {
            opened = file;
            return File.OpenRead(file);
        }));

        (await TextOf(answer)).Should().Be("2");
        opened.Should().EndWith(Path.Combine("v2", "site.css"));
    }

    [Theory]
    [InlineData(40, true)]
    [InlineData(41, false)]
    public async Task Forty_links_are_followed_and_no_more(int count, bool isGiven)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The temporary folder of macOS is under a link of its own, and Windows may follow fewer.");

        for (var link = 1; link <= count; link++)
        {
            File.CreateSymbolicLink(_folder.PathOf($"templates/{link}.css"), link == count ? "site.css" : $"{link + 1}.css");
        }

        var answer = await AskAsync("1.css");

        if (isGiven)
        {
            (await TextOf(answer)).Should().Be("p { color: red }");
        }
        else
        {
            answer.Value.Should().BeOfType<HtmlResourceFailed>();
        }
    }

    [Fact]
    public async Task A_drive_is_one_of_Windows_alone()
    {
        var address = OperatingSystem.IsWindows() ? "file:///site.css" : "file:///C:/site.css";

        (await AskAsync(address, new FolderPlace(Path.GetPathRoot(Path.GetFullPath("."))!))).Value.Should().BeOfType<ResourceElsewhere>();
    }

    [Fact]
    public async Task A_path_that_leads_out_is_refused_even_if_the_address_was_not() =>
        (await AskAsync(new PlacedAddress("../secret.css", string.Empty), new FolderPlace(_folder.Allowed))).Value
            .Should().BeOfType<HtmlResourceRefused>().Which.Reason.Should().Match("*path leads out*");

    [Fact]
    public async Task The_folder_is_no_file_of_its_own() =>
        (await AskAsync(ResourceAddress.Root, new FolderPlace(Path.GetPathRoot(_folder.Allowed)!))).Value.Should().BeOfType<HtmlResourceRefused>();

    [Fact]
    public async Task Links_that_turn_in_a_circle_or_lead_nowhere_give_nothing()
    {
        File.CreateSymbolicLink(_folder.PathOf("templates/a.css"), "b.css");
        File.CreateSymbolicLink(_folder.PathOf("templates/b.css"), "a.css");
        File.CreateSymbolicLink(_folder.PathOf("templates/gone.css"), "nothing.css");

        (await AskAsync("a.css")).Value.Should().BeOfType<HtmlResourceFailed>();
        (await AskAsync("gone.css")).Value.Should().BeOfType<HtmlResourceMissing>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_folder_replaced_by_a_link_before_the_file_is_opened_gives_nothing(bool isPutBack)
    {
        Assert.SkipWhen(isPutBack && !OperatingSystem.IsLinux(), "Linux alone says where a file opened is once the link is taken away.");
        _folder.Write("templates/css/site.css", "a");
        _folder.Write("others/site.css", "secret");
        var css = _folder.PathOf("templates/css");
        FileStream? opened = null;

        var answer = await AskAsync("css/site.css", new FolderPlace(_folder.Allowed, file =>
        {
            Directory.Move(css, css + "-kept");
            Directory.CreateSymbolicLink(css, _folder.PathOf("others"));
            opened = File.OpenRead(file);

            if (isPutBack)
            {
                Directory.Delete(css);
                Directory.Move(css + "-kept", css);
            }

            return opened;
        }));

        answer.Value.Should().BeOfType<HtmlResourceRefused>().Which.Reason.Should().Match("*not a file under*");
        opened!.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task A_folder_replaced_by_a_link_to_another_of_the_place_gives_the_file_only_where_the_system_says_which_was_opened()
    {
        _folder.Write("templates/css/site.css", "a");
        _folder.Write("templates/v2/site.css", "2");
        var css = _folder.PathOf("templates/css");

        var answer = await AskAsync("css/site.css", new FolderPlace(_folder.Allowed, file =>
        {
            Directory.Move(css, css + "-kept");
            Directory.CreateSymbolicLink(css, _folder.PathOf("templates/v2"));
            return File.OpenRead(file);
        }));

        if (OperatingSystem.IsLinux())
        {
            (await TextOf(answer)).Should().Be("2");
        }
        else
        {
            answer.Value.Should().BeOfType<HtmlResourceRefused>();
        }
    }

    [Fact]
    public async Task A_file_gone_before_it_is_opened_is_missing() =>
        (await AskAsync("site.css", new FolderPlace(_folder.Allowed, static _ => throw new FileNotFoundException()))).Value.Should().BeOfType<HtmlResourceMissing>();

    [Fact]
    public async Task A_folder_gone_before_its_file_is_opened_is_missing() =>
        (await AskAsync("site.css", new FolderPlace(_folder.Allowed, static _ => throw new DirectoryNotFoundException()))).Value.Should().BeOfType<HtmlResourceMissing>();

    [Fact]
    public async Task A_file_that_may_not_be_read_is_a_failure_that_says_nothing_of_the_server()
    {
        var denied = await AskAsync("site.css", new FolderPlace(_folder.Allowed, static file => throw new UnauthorizedAccessException(file)));
        var locked = await AskAsync("site.css", new FolderPlace(_folder.Allowed, static file => throw new IOException(file)));

        denied.Value.Should().BeOfType<HtmlResourceFailed>().Which.Reason.Should().Be("The file could not be opened.");
        locked.Value.Should().BeOfType<HtmlResourceFailed>().Which.Reason.Should().Be("The file could not be opened.");
    }

    [Fact]
    public async Task A_file_that_cannot_be_checked_once_opened_is_closed()
    {
        UncheckedFile? opened = null;

        var answer = await AskAsync("site.css", new FolderPlace(_folder.Allowed, file => opened = new UncheckedFile(file)));

        answer.Value.Should().BeOfType<HtmlResourceFailed>();
        opened!.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task A_device_is_no_file()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows names no device under a folder.");

        (await AskAsync("null", new FolderPlace("/dev"))).Value.Should().BeOfType<HtmlResourceRefused>().Which.Reason.Should().Match("*not a file under*");
    }

    [Fact]
    public async Task The_root_of_a_disk_may_be_allowed()
    {
        var address = _folder.AddressOf("templates/site.css");

        (await TextOf(await AskAsync(address, new FolderPlace(Path.GetPathRoot(_folder.Allowed)!)))).Should().Be("p { color: red }");
    }

    private Task<PlaceAnswer> AskAsync(string address) => AskAsync(address, new FolderPlace(_folder.Allowed));

    private static Task<PlaceAnswer> AskAsync(string address, FolderPlace place) => AskAsync(AddressResolver.Resolve(address, ResourceAddress.Root), place);

    private static async Task<PlaceAnswer> AskAsync(ResourceAddress address, FolderPlace place)
    {
        var request = new HtmlResourceRequest((HtmlResourceAddress)"site.css", HtmlResourceKind.Stylesheet, new HtmlLocation("document", 1, 1));
        return await place.AskAsync(address, request, TestContext.Current.CancellationToken);
    }

    private sealed class UncheckedFile(string path) : FileStream(path, FileMode.Open, FileAccess.Read)
    {
        public override SafeFileHandle SafeFileHandle => throw new IOException();
    }

    private static async Task<string> TextOf(PlaceAnswer answer)
    {
        using var reader = new StreamReader(answer.Value.Should().BeOfType<HtmlResourceContent>().Subject.Stream);
        return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    }
}
