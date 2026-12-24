namespace AdCodicem.Pdf.Documents;

/// <summary>A field of a portfolio's schema, a column of the table a viewer shows its members in (ISO 32000-1, 7.11.6).</summary>
/// <param name="Key">The key that names the field in the schema and in each member's values.</param>
/// <param name="Name">The name a viewer heads the column with; the key where the schema gives none.</param>
/// <param name="Type">What the field holds.</param>
public sealed record PdfPortfolioField(string Key, string Name, PdfPortfolioFieldType Type)
{
    /// <summary>Gets the field's place among the columns, the lowest first; null where the schema gives none.</summary>
    public int? Order { get; init; }

    /// <summary>Gets a value indicating whether a viewer shows the column; true unless the schema says otherwise.</summary>
    public bool IsVisible { get; init; } = true;

    /// <summary>Gets a value indicating whether a viewer lets its reader change the values; false unless the schema says otherwise.</summary>
    public bool IsEditable { get; init; }
}
