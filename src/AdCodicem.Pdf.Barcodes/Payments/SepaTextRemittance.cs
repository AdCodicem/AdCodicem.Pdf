namespace AdCodicem.Pdf.Barcodes;

/// <summary>A text for whoever is paid to read.</summary>
public sealed record SepaTextRemittance : SepaRemittance
{
    internal SepaTextRemittance(string text) => Text = text;

    /// <summary>Gets the text, of 1 to 140 characters.</summary>
    public string Text { get; }
}
