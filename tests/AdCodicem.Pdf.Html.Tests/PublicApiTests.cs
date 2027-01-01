using System.Reflection;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>
/// The public API of <c>AdCodicem.Pdf.Html</c> is held to its baseline (#35), beside those of the other packages in
/// <c>tests/AdCodicem.Pdf.Tests/PublicApi/</c>; run with <c>ADCODICEM_UPDATE_PUBLIC_API=1</c> to record a change made on purpose.
/// </summary>
public class PublicApiTests
{
    [Fact]
    public void The_public_api_of_the_package_is_its_baseline() =>
        PublicApiBaseline.Hold("AdCodicem.Pdf.Html", Assembly.Load("AdCodicem.Pdf.Html"));
}
