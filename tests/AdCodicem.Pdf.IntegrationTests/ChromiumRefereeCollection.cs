namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Shares one Chromium container across the integration suite.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit collection definitions are named after the collection they define.")]
[CollectionDefinition(Name)]
public sealed class ChromiumRefereeCollection : ICollectionFixture<ChromiumRefereeContainer>
{
    public const string Name = "chromium-referee";
}
