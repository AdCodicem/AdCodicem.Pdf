namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Shares one WeasyPrint container across the integration suite.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit collection definitions are named after the collection they define.")]
[CollectionDefinition(Name)]
public sealed class WeasyPrintRefereeCollection : ICollectionFixture<WeasyPrintRefereeContainer>
{
    public const string Name = "weasyprint-referee";
}
