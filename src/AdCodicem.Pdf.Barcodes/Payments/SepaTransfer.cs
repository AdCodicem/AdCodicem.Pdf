using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// A SEPA credit transfer to be made, whose code a banking application reads to fill the transfer in, as version 3.1 of the European Payments
/// Council's guidelines has it, in version 002 of its data (EPC069-12, <em>Quick Response Code: Guidelines to Enable the Data Capture for the Initiation of a SEPA Credit
/// Transfer</em>). Immutable, and built by <see cref="CreateBuilder"/>.
/// </summary>
/// <remarks>
/// <para>
/// A transfer that exists has a code: each value was checked by the call that gave it, and what ties them together by
/// <see cref="SepaTransferBuilder.Build"/>. Nothing is cut or replaced to make it fit.
/// </para>
/// <para>
/// The guidelines ask that the invoice say in plain text what its code does, so that whoever pays can compare them.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var transfer = SepaTransfer.CreateBuilder()
///     .To("Franz Mustermänn", (Iban)"DE71 1102 2033 0123 4567 89")
///     .Amount(12.30m)
///     .Reference((CreditorReference)"RF18 5390 0754 7034")
///     .Build();
///
/// canvas.DrawBarcode(transfer.ToQrCode(), x: 40, y: 40, width: 80);
/// </code>
/// </example>
public sealed record SepaTransfer
{
    /// <summary>How many bytes a code holds at most, in UTF-8: what version 13 of a QR code holds at the level the guidelines ask for.</summary>
    internal const int MaximumPayloadLength = 331;

    internal SepaTransfer(string name, Iban iban, Bic? bic, decimal? amount, PaymentPurpose? purpose, SepaRemittance? remittance, string? note)
    {
        Name = name;
        Iban = iban;
        Bic = bic;
        Amount = amount;
        Purpose = purpose;
        Remittance = remittance;
        Note = note;
    }

    /// <summary>Gets the name of who is paid, of 1 to 70 characters.</summary>
    public string Name { get; }

    /// <summary>Gets the account paid.</summary>
    public Iban Iban { get; }

    /// <summary>Gets the bank that has the account, or null where the transfer does not name it, its account being in the European Economic Area.</summary>
    public Bic? Bic { get; }

    /// <summary>Gets the amount in euros, from 0.01 to 999,999,999.99, or null where whoever pays fills it in.</summary>
    public decimal? Amount { get; }

    /// <summary>Gets why the payment is made, or null where the transfer does not say.</summary>
    public PaymentPurpose? Purpose { get; }

    /// <summary>Gets what tells who is paid which payment this is, or null where nothing does.</summary>
    public SepaRemittance? Remittance { get; }

    /// <summary>Gets what whoever is paid tells whoever pays, of 1 to 70 characters, or null for nothing.</summary>
    public string? Note { get; }

    /// <summary>Starts a transfer that says nothing yet.</summary>
    /// <returns>The builder.</returns>
    public static SepaTransferBuilder CreateBuilder() => new();

    /// <summary>Starts a transfer from this one, which stays as it is.</summary>
    /// <returns>A builder that holds what this transfer holds.</returns>
    public SepaTransferBuilder ToBuilder() => new(this);

    /// <summary>Gives the code of the transfer: at the level of correction the guidelines ask for, medium, and of version 13 at most.</summary>
    /// <returns>The code, whose text says no encoding of its own: the fields do.</returns>
    public QrCode ToQrCode() => QrCode.Create(ToPayload(), new QrCodeOptions { InBytesAlone = true });

    /// <summary>Writes what the code holds: a line for each field, in the guidelines' order, up to the last one filled in, with nothing after it.</summary>
    internal byte[] ToPayload()
    {
        var (reference, text) = Remittance switch
        {
            SepaReferenceRemittance remittance => (remittance.Reference.Value, string.Empty),
            SepaTextRemittance remittance => (string.Empty, remittance.Text),
            null => (string.Empty, string.Empty),
        };

        // The amount is written as the guidelines' own examples are, EUR12.3: no zero that says nothing.
        var payload = string.Create(
            CultureInfo.InvariantCulture,
            $"BCD\n002\n1\nSCT\n{Bic?.Value}\n{Name}\n{Iban.Value}\n{(Amount is null ? string.Empty : "EUR")}{Amount:0.##}\n{Purpose?.Value}\n{reference}\n{text}\n{Note}");
        return Encoding.UTF8.GetBytes(payload.TrimEnd('\n'));
    }
}
