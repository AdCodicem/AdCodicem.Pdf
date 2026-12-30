namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Shares one SwissQRBill container across the integration suite.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit collection definitions are named after the collection they define.")]
[CollectionDefinition(Name)]
public sealed class SwissQrBillRefereeCollection : ICollectionFixture<SwissQrBillRefereeContainer>
{
    public const string Name = "swissqrbill-referee";
}
