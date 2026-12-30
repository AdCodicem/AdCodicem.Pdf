namespace AdCodicem.Pdf.Barcodes;

/// <summary>A code made of bars, read across, with its text under them.</summary>
// Ean13, Ean8, UpcA and UpcE join Code128 here, each a sealed record.
public closed record LinearBarcode : Barcode
{
    private protected LinearBarcode(string text, LinearPattern pattern)
    {
        Text = text;
        Pattern = pattern;
    }

    /// <summary>Gets the text printed under the bars, unless the style hides it. A control character in it is printed as a space.</summary>
    public string Text { get; }

    /// <summary>Gets its bars and its spaces, without the quiet zones.</summary>
    internal LinearPattern Pattern { get; }

    /// <summary>Gets the light margin its standard asks for before the first bar, in modules.</summary>
    internal abstract int LeftQuietZone { get; }

    /// <summary>Gets the light margin its standard asks for after the last bar, in modules.</summary>
    internal abstract int RightQuietZone { get; }

    internal sealed override int WidthInModules => LeftQuietZone + Pattern.Width + RightQuietZone;
}
