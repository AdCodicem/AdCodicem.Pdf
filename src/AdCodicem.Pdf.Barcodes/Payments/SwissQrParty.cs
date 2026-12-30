namespace AdCodicem.Pdf.Barcodes;

/// <summary>Who is paid by a <see cref="SwissQrBill"/>, or who pays it: a name and an address, each of its parts apart. Immutable.</summary>
/// <remarks>
/// What the guidelines ask of each part is checked with the bill, so that <see cref="SwissQrBillBuilder.Check"/> gives every fault of both parties at once.
/// </remarks>
/// <example>
/// <code>
/// var party = new SwissQrParty("Max Muster &amp; Söhne", "8000", "Seldwyla", CountryCode.Switzerland, street: "Musterstrasse", buildingNumber: "123");
/// </code>
/// </example>
public sealed record SwissQrParty
{
    /// <summary>Initializes a party.</summary>
    /// <param name="name">Its name, of 1 to 70 characters: a first and a last name, or a company's. That of who is paid is its account's.</param>
    /// <param name="postalCode">Its postal code, of 1 to 16 characters, without the country before it.</param>
    /// <param name="town">Its town, of 1 to 35 characters.</param>
    /// <param name="country">Its country.</param>
    /// <param name="street">Its street or its P.O. box, of 1 to 70 characters, or null where its address has none.</param>
    /// <param name="buildingNumber">The number of its building, of 1 to 16 characters, or null where its address has none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/>, <paramref name="postalCode"/> or <paramref name="town"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="country"/> is its type's default.</exception>
    public SwissQrParty(string name, string postalCode, string town, CountryCode country, string? street = null, string? buildingNumber = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(postalCode);
        ArgumentNullException.ThrowIfNull(town);

        Name = name;
        PostalCode = postalCode;
        Town = town;
        Country = PaymentCharacters.Given(country, country.Value);
        Street = street;
        BuildingNumber = buildingNumber;
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; }

    /// <summary>Gets the street or the P.O. box, or null where the address has none.</summary>
    public string? Street { get; }

    /// <summary>Gets the number of the building, or null where the address has none.</summary>
    public string? BuildingNumber { get; }

    /// <summary>Gets the postal code.</summary>
    public string PostalCode { get; }

    /// <summary>Gets the town.</summary>
    public string Town { get; }

    /// <summary>Gets the country.</summary>
    public CountryCode Country { get; }
}
