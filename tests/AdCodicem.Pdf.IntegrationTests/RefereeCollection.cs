namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Shares one command-line referee container across the whole integration suite.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit collection definitions are named after the collection they define.")]
[CollectionDefinition(Name)]
public sealed class RefereeCollection : ICollectionFixture<RefereeContainer>
{
    public const string Name = "referee";
}
