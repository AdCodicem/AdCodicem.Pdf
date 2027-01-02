using System.Diagnostics;
using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>A folder allowed gives the files under it, and no other, by the names and the links Windows alone has.</summary>
public sealed class FolderPlaceOnWindowsTests : FolderPlaceTestBase
{
    public FolderPlaceOnWindowsTests() => Assert.SkipUnless(OperatingSystem.IsWindows(), "These names and links are those of Windows.");

    /// <summary>Windows drops the period and the space a name ends with, and has no case: another name of the file, and no other file.</summary>
    [Theory]
    [InlineData("site.css.")]
    [InlineData("site.css%20")]
    [InlineData("SITE.css")]
    [InlineData("gone/../site.css")]
    public async Task Another_name_of_a_file_gives_it(string address) =>
        (await TextOf(await AskAsync(address))).Should().Be("p { color: red }");

    [Theory]
    [InlineData("secret.css")]
    [InlineData("site.css::$DATA")]
    [InlineData("site.css%3A%3A$DATA")]
    [InlineData("site.css:hidden")]
    [InlineData("C:site.css")]
    [InlineData("file:///C:site.css")]
    [InlineData("file:///C%3A/Windows/win.ini")]
    [InlineData("file:///C|/Windows/win.ini")]
    [InlineData("//?/C:/Windows/win.ini")]
    [InlineData(@"\\?\C:\Windows\win.ini")]
    [InlineData(@"\\.\C:\Windows\win.ini")]
    [InlineData("file://localhost//?/C:/Windows/win.ini")]
    [InlineData("nul.css")]
    [InlineData("css /.. /secret.css")]
    [InlineData("...%5C..%5Csecret.css")]
    [InlineData("site.cs%3F")]
    [InlineData("site.%3E%3E%3E")]
    public async Task A_name_that_Windows_reads_otherwise_gives_nothing(string address)
    {
        await File.WriteAllTextAsync(Folder.PathOf("templates/site.css") + ":hidden", "hidden", TestContext.Current.CancellationToken);

        GivesNothing(await AskAsync(address));
    }

    [Fact]
    public async Task The_folder_may_be_written_as_Windows_lets_it_be()
    {
        var allowed = Folder.Allowed;
        var share = $@"\\localhost\{allowed[0]}$\{allowed[3..]}";

        foreach (var root in new[] { allowed.ToUpperInvariant(), allowed.Replace('\\', '/'), allowed + ".", $@"\\?\{allowed}", $@"\\.\{allowed}" })
        {
            (await TextOf(await AskAsync("site.css", new FolderPlace(root)))).Should().Be("p { color: red }", root);
            GivesNothing(await AskAsync(new PlacedAddress("../secret.css", string.Empty), new FolderPlace(root)));
        }

        Assert.SkipUnless(Directory.Exists(share), "The disk is not shared with its administrators.");
        (await TextOf(await AskAsync("site.css", new FolderPlace(share)))).Should().Be("p { color: red }");
        GivesNothing(await AskAsync(new PlacedAddress("../secret.css", string.Empty), new FolderPlace(share)));
    }

    [Fact]
    public async Task A_short_name_is_the_name_it_stands_for()
    {
        Folder.Write("a folder with a long name/site.css", "1");
        Folder.Write("a folder with a long name of others/site.css", "secret");
        var (one, two) = (await ShortNameOf("a folder with a long name"), await ShortNameOf("a folder with a long name of others"));
        Assert.SkipUnless(one.Contains('~', StringComparison.Ordinal) && two.Contains('~', StringComparison.Ordinal), "The disk gives no short names.");
        var place = new FolderPlace(one);

        (await TextOf(await AskAsync("site.css", place))).Should().Be("1");
        (await TextOf(await AskAsync(new Uri(Path.Combine(one, "site.css")).AbsoluteUri, place))).Should().Be("1");
        GivesNothing(await AskAsync(new Uri(Path.Combine(two, "site.css")).AbsoluteUri, place));

        File.CreateSymbolicLink(Folder.PathOf("a folder with a long name/in.css"), Path.Combine(one, "site.css"));
        File.CreateSymbolicLink(Folder.PathOf("a folder with a long name/out.css"), Path.Combine(two, "site.css"));
        (await TextOf(await AskAsync("in.css", place))).Should().Be("1");
        GivesNothing(await AskAsync("out.css", place));
    }

    [Theory]
    [InlineData(@"..\secret.css")]
    [InlineData(@"..\SECRET.css")]
    [InlineData(@"..\secret.css.")]
    [InlineData(@"..\secret.css::$DATA")]
    [InlineData(@"..\templates.\..\secret.css")]
    [InlineData(@"css\..\..\secret.css")]
    [InlineData("../secret.css")]
    [InlineData(@"{root}\secret.css")]
    [InlineData(@"\\?\{root}\secret.css")]
    [InlineData(@"\\.\{root}\secret.css")]
    [InlineData(@"\{rest}\secret.css")]
    [InlineData(@"\\localhost\{drive}$\{rest}\secret.css")]
    public async Task A_link_that_leads_out_gives_nothing_however_it_is_written(string target)
    {
        var outside = Path.GetDirectoryName(Folder.Allowed)!;
        target = target.Replace("{root}", outside, StringComparison.Ordinal).Replace("{rest}", outside[3..], StringComparison.Ordinal)
            .Replace("{drive}", outside[..1], StringComparison.Ordinal);
        File.CreateSymbolicLink(Folder.PathOf("templates/link.css"), target);

        GivesNothing(await AskAsync("link.css"));
    }

    [Fact]
    public async Task A_link_may_write_the_folder_in_another_case()
    {
        Folder.Write("templates/v2/site.css", "2");
        File.CreateSymbolicLink(Folder.PathOf("templates/link.css"), Folder.PathOf("templates/v2/site.css").ToUpperInvariant());

        (await TextOf(await AskAsync("link.css"))).Should().Be("2");
    }

    [Fact]
    public async Task A_junction_is_followed_as_a_link_is()
    {
        Folder.Write("templates/v2/site.css", "2");
        Folder.Write("others/site.css", "secret");
        await Junction(Folder.PathOf("templates/current"), Folder.PathOf("templates/v2"));
        await Junction(Folder.PathOf("templates/out"), Folder.PathOf("others"));
        await Junction(Folder.PathOf("alias"), Folder.Allowed);

        (await TextOf(await AskAsync("current/site.css"))).Should().Be("2");
        (await TextOf(await AskAsync("current/site.css", new FolderPlace(Folder.PathOf("alias"))))).Should().Be("2");
        (await AskAsync("out/site.css")).Value.Should().BeOfType<HtmlResourceRefused>().Which.Reason.Should().Match("*link leads out*");
    }

    /// <summary>A disk mounted in a folder is a junction to a volume, whose target the runtime gives without its prefix.</summary>
    [Fact]
    public async Task A_folder_of_a_disk_mounted_in_another_may_be_allowed()
    {
        var drive = Path.GetPathRoot(Folder.Allowed)!;
        var volume = (await RunAsync("mountvol", drive, "/L")).Trim();
        Assert.SkipUnless(volume.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase), "The disk says no volume.");
        var disk = Folder.PathOf("disk");
        await RunAsync("cmd", "/d", "/c", "mklink", "/J", disk, volume);
        Assert.SkipUnless(Directory.Exists(disk), "No junction leads to a volume here.");

        try
        {
            var place = new FolderPlace(Path.Combine(disk, Folder.Allowed[drive.Length..]));

            (await TextOf(await AskAsync("site.css", place))).Should().Be("p { color: red }");
            File.CreateSymbolicLink(Folder.PathOf("templates/link.css"), @"..\secret.css");
            GivesNothing(await AskAsync("link.css", place));
        }
        finally
        {
            // The junction alone, never what it leads to.
            Directory.Delete(disk);
        }
    }

    /// <summary>Windows follows a link it does not let be read.</summary>
    [Fact]
    public async Task A_link_closed_to_the_application_gives_nothing()
    {
        var link = Folder.PathOf("templates/link.css");
        File.CreateSymbolicLink(link, Folder.PathOf("secret.css"));
        await RunAsync("icacls", link, "/deny", "*S-1-1-0:(S,RA,RD)", "/L");

        try
        {
            Assert.SkipUnless(new FileInfo(link).LinkTarget is null, "The link is read all the same.");
            GivesNothing(await AskAsync("link.css"));
        }
        finally
        {
            await RunAsync("icacls", link, "/remove:d", "*S-1-1-0", "/L");
        }
    }

    /// <summary>Windows drops the space and the period a name ends with when it is asked what the name is, and not when it goes through it.</summary>
    [Theory]
    [InlineData("others ")]
    [InlineData("others.")]
    public async Task A_link_whose_name_Windows_reads_as_another_gives_nothing(string name)
    {
        var link = $@"\\?\{Folder.PathOf("templates")}\{name}";
        Folder.Write("others/site.css", "secret");
        Directory.CreateDirectory(Folder.PathOf("templates/others"));
        Directory.CreateSymbolicLink(link, Folder.PathOf("others"));

        try
        {
            // A root written so keeps the period, which is dropped from a path otherwise.
            foreach (var root in new[] { Folder.Allowed, $@"\\?\{Folder.Allowed}" })
            {
                GivesNothing(await AskAsync($"{Uri.EscapeDataString(name)}/site.css", new FolderPlace(root)));
            }
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    /// <summary>A service often has rights on the folder of its templates alone, and none on those it is in.</summary>
    [Fact]
    public async Task A_folder_may_be_allowed_under_others_that_are_closed_to_the_application()
    {
        Folder.Write("closed/closed/templates/site.css", "1");
        Directory.CreateSymbolicLink(Folder.PathOf("alias"), Folder.PathOf("closed/closed/templates"));
        File.CreateSymbolicLink(Folder.PathOf("closed/closed/templates/link.css"), Folder.PathOf("closed/closed/templates/site.css"));
        File.CreateSymbolicLink(Folder.PathOf("closed/closed/templates/alias.css"), Folder.PathOf("alias/site.css"));
        string[] closed = [Folder.PathOf("closed/closed"), Folder.PathOf("closed")];

        foreach (var folder in closed)
        {
            await RunAsync("icacls", folder, "/deny", "*S-1-1-0:(S,RA,RD)");
        }

        try
        {
            foreach (var root in new[] { "alias", "closed/closed/templates" })
            {
                var place = new FolderPlace(Folder.PathOf(root));

                (await TextOf(await AskAsync("site.css", place))).Should().Be("1");
                (await TextOf(await AskAsync("link.css", place))).Should().Be("1");
                (await TextOf(await AskAsync("alias.css", place))).Should().Be("1");
            }
        }
        finally
        {
            foreach (var folder in closed.Reverse())
            {
                await RunAsync("icacls", folder, "/remove:d", "*S-1-1-0");
            }
        }
    }

    /// <summary>The folder that holds them tells their names apart, as the Linux subsystem has it do.</summary>
    [Fact]
    public async Task A_folder_beside_that_differs_by_its_case_alone_is_not_the_one_allowed()
    {
        var parent = Folder.PathOf("cases");
        Directory.CreateDirectory(parent);
        await RunAsync("fsutil", "file", "setCaseSensitiveInfo", parent, "enable");
        Folder.Write("cases/allowed/site.css", "1");
        Folder.Write("cases/ALLOWED/site.css", "secret");
        Folder.Write("cases/ALLOWED/secret.css", "secret");
        Assert.SkipUnless(Directory.GetDirectories(parent).Length == 2, "The disk takes no case into account here.");
        var place = new FolderPlace(Folder.PathOf("cases/allowed"));

        (await TextOf(await AskAsync(Folder.AddressOf("cases/ALLOWED/site.css"), place))).Should().Be("1");
        GivesNothing(await AskAsync(Folder.AddressOf("cases/ALLOWED/secret.css"), place));

        File.CreateSymbolicLink(Folder.PathOf("cases/allowed/one.css"), @"..\ALLOWED\site.css");
        File.CreateSymbolicLink(Folder.PathOf("cases/allowed/two.css"), @"..\ALLOWED\secret.css");
        File.CreateSymbolicLink(Folder.PathOf("cases/allowed/secret.css"), @"..\ALLOWED\secret.css");
        (await TextOf(await AskAsync("one.css", place))).Should().Be("1");
        GivesNothing(await AskAsync("two.css", place));
    }

    private async Task<string> ShortNameOf(string name)
    {
        // cmd has quotes of its own, which a list of arguments does not write.
        var command = new ProcessStartInfo("cmd", $"/d /c for %I in (\"{Folder.PathOf(name)}\") do @echo %~sI") { RedirectStandardOutput = true, RedirectStandardError = true };
        return (await Process.RunAndCaptureTextAsync(command, TestContext.Current.CancellationToken)).StandardOutput.Trim();
    }

    private static async Task Junction(string path, string target)
    {
        await RunAsync("cmd", "/d", "/c", "mklink", "/J", path, target);
        Directory.Exists(path).Should().BeTrue();
    }

    private static async Task<string> RunAsync(string command, params string[] arguments) =>
        (await Process.RunAndCaptureTextAsync(command, arguments, TestContext.Current.CancellationToken)).StandardOutput;
}
