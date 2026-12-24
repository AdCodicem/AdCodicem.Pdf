namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a member of a portfolio gives for a field (<see cref="PdfPortfolioMember.Values"/>): one of
/// <see cref="PdfPortfolioText"/>, <see cref="PdfPortfolioNumber"/> and <see cref="PdfPortfolioDate"/>.
/// </summary>
/// <remarks>
/// The case follows what the file holds, not what the field's type announces: a date that does not read as one is given as its
/// text.
/// </remarks>
public closed record PdfPortfolioValue
{
    private protected PdfPortfolioValue()
    {
    }

    /// <summary>
    /// Gets the text a viewer shows before the value, which its sort ignores, such as a currency; null where the member gives
    /// none.
    /// </summary>
    public string? Prefix { get; init; }
}
