using System.Diagnostics;
using System.Text;
using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>A folder allowed gives the files under it, and no other, by the names and the links macOS alone has.</summary>
public sealed class FolderPlaceOnMacTests : FolderPlaceTestBase
{
    public FolderPlaceOnMacTests() => Assert.SkipUnless(OperatingSystem.IsMacOS(), "These names and links are those of macOS.");

    /// <summary>APFS finds a name however its accents are composed.</summary>
    [Theory]
    [InlineData(NormalizationForm.FormC, NormalizationForm.FormD)]
    [InlineData(NormalizationForm.FormD, NormalizationForm.FormC)]
    public async Task A_name_is_found_however_its_accents_are_composed(NormalizationForm written, NormalizationForm asked)
    {
        Folder.Write("modèles/é.css".Normalize(written), "1");
        var place = new FolderPlace(Folder.PathOf("modèles".Normalize(asked)));

        (await TextOf(await AskAsync("é.css".Normalize(asked), place))).Should().Be("1");
    }

    /// <summary>The disk may have no case, or have one: a folder of another case is not taken for the one allowed.</summary>
    [Fact]
    public async Task An_address_in_another_case_is_not_of_the_folder() =>
        (await AskAsync(Folder.AddressOf("TEMPLATES/site.css"))).Value.Should().BeOfType<ResourceElsewhere>();

    [Fact]
    public async Task The_resource_fork_of_a_file_is_no_file_of_the_folder()
    {
        var fork = Folder.PathOf("templates/site.css/..namedfork/rsrc");
        await File.WriteAllTextAsync(fork, "hidden", TestContext.Current.CancellationToken);

        GivesNothing(await AskAsync("site.css/..namedfork/rsrc"));
    }

    [Theory]
    [InlineData("../SECRET.css")]
    [InlineData("/System/Volumes/Data{outside}/secret.css")]
    [InlineData("/.vol/{inode}")]
    public async Task A_link_that_leads_out_gives_nothing_however_it_is_written(string target)
    {
        // Its full path, past the link /var is.
        var outside = (await RunAsync("/bin/realpath", Path.GetDirectoryName(Folder.Allowed)!)).Trim();
        var inode = (await RunAsync("/usr/bin/stat", "-f", "%d/%i", Folder.PathOf("secret.css"))).Trim();
        File.CreateSymbolicLink(Folder.PathOf("templates/link.css"), target.Replace("{outside}", outside, StringComparison.Ordinal).Replace("{inode}", inode, StringComparison.Ordinal));

        GivesNothing(await AskAsync("link.css"));
    }

    /// <summary>A link has a mode of its own on macOS, which keeps it from being read and not from being followed.</summary>
    [Fact]
    public async Task A_link_closed_to_the_application_gives_nothing()
    {
        var link = Folder.PathOf("templates/link.css");
        File.CreateSymbolicLink(link, Folder.PathOf("secret.css"));
        await RunAsync("/bin/chmod", "-h", "000", link);

        Assert.SkipUnless(new FileInfo(link).LinkTarget is null, "The link is read all the same.");
        GivesNothing(await AskAsync("link.css"));
    }

    private static async Task<string> RunAsync(string command, params string[] arguments) =>
        (await Process.RunAndCaptureTextAsync(command, arguments, TestContext.Current.CancellationToken)).StandardOutput;
}
