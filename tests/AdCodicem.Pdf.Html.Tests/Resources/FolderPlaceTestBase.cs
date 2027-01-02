using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>A folder of templates, and what asks it for an address as a document does.</summary>
public abstract class FolderPlaceTestBase : IDisposable
{
    private protected TemplateFolder Folder { get; } = new();

    public void Dispose()
    {
        Folder.Dispose();
        GC.SuppressFinalize(this);
    }

    private protected Task<PlaceAnswer> AskAsync(string address) => AskAsync(address, new FolderPlace(Folder.Allowed));

    private protected static Task<PlaceAnswer> AskAsync(string address, FolderPlace place) => AskAsync(AddressResolver.Resolve(address, ResourceAddress.Root), place);

    private protected static async Task<PlaceAnswer> AskAsync(ResourceAddress address, FolderPlace place)
    {
        var request = new HtmlResourceRequest((HtmlResourceAddress)"site.css", HtmlResourceKind.Stylesheet, new HtmlLocation("document", 1, 1));
        return await place.AskAsync(address, request, TestContext.Current.CancellationToken);
    }

    private protected static async Task<string> TextOf(PlaceAnswer answer)
    {
        using var reader = new StreamReader(answer.Value.Should().BeOfType<HtmlResourceContent>().Subject.Stream);
        return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Holds an answer to giving nothing: which of the other answers it is may change with the version of a system.</summary>
    private protected static void GivesNothing(PlaceAnswer answer)
    {
        using var content = (answer.Value as HtmlResourceContent)?.Stream;
        content.Should().BeNull();
    }
}
