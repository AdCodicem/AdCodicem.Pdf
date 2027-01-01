using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>What a folder and the files of an assembly answer for an address that is not one of theirs, whatever it is.</summary>
public sealed class ResourcePlaceTests : IDisposable
{
    private readonly TemplateFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task An_address_of_elsewhere_is_left_to_the_other_places()
    {
        IResourcePlace[] places = [new FolderPlace(_folder.Allowed), new EmbeddedPlace(typeof(ResourcePlaceTests).Assembly, "AdCodicem.Pdf.Html.Tests.")];
        ResourceAddress[] addresses =
        [
            new OtherAddress(new Uri("https://example.com/site.css")), new DataAddress("data:,p"), new RefusedAddress("../site.css", "It leads out."), new UnreadableAddress("https://"),
        ];

        foreach (var place in places)
        {
            foreach (var address in addresses)
            {
                (await AskAsync(place, address)).Value.Should().BeOfType<ResourceElsewhere>();
            }
        }

        (await AskAsync(places[1], new FileAddress(string.Empty, "site.css"))).Value.Should().BeOfType<ResourceElsewhere>();
    }

    private static async Task<PlaceAnswer> AskAsync(IResourcePlace place, ResourceAddress address)
    {
        var request = new HtmlResourceRequest((HtmlResourceAddress)"site.css", HtmlResourceKind.Stylesheet, new HtmlLocation("document", 1, 1));
        return await place.AskAsync(address, request, TestContext.Current.CancellationToken);
    }
}
