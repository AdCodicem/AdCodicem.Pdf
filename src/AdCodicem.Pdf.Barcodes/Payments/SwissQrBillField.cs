namespace AdCodicem.Pdf.Barcodes;

/// <summary>What a <see cref="SwissQrBillFault"/> is about, in the order of the code.</summary>
public enum SwissQrBillField
{
    /// <summary>The code as a whole: its size, its lines, what says it is a QR-bill.</summary>
    Payload,

    /// <summary>The account paid, <see cref="SwissQrBill.Account"/>.</summary>
    Account,

    /// <summary>Who is paid, as a whole: missing, or an address of another type.</summary>
    Creditor,

    /// <summary>The name of who is paid.</summary>
    CreditorName,

    /// <summary>The street of who is paid.</summary>
    CreditorStreet,

    /// <summary>The number of the building of who is paid.</summary>
    CreditorBuildingNumber,

    /// <summary>The postal code of who is paid.</summary>
    CreditorPostalCode,

    /// <summary>The town of who is paid.</summary>
    CreditorTown,

    /// <summary>The country of who is paid.</summary>
    CreditorCountry,

    /// <summary>The ultimate creditor, whose lines the guidelines keep for later and leave empty.</summary>
    UltimateCreditor,

    /// <summary>The amount, <see cref="SwissQrBill.Amount"/>.</summary>
    Amount,

    /// <summary>The currency, <see cref="SwissQrBill.Currency"/>.</summary>
    Currency,

    /// <summary>Who pays, as a whole: an address of another type.</summary>
    Debtor,

    /// <summary>The name of who pays.</summary>
    DebtorName,

    /// <summary>The street of who pays.</summary>
    DebtorStreet,

    /// <summary>The number of the building of who pays.</summary>
    DebtorBuildingNumber,

    /// <summary>The postal code of who pays.</summary>
    DebtorPostalCode,

    /// <summary>The town of who pays.</summary>
    DebtorTown,

    /// <summary>The country of who pays.</summary>
    DebtorCountry,

    /// <summary>The reference, <see cref="SwissQrBill.Reference"/>.</summary>
    Reference,

    /// <summary>The message, <see cref="SwissQrBill.Message"/>.</summary>
    Message,

    /// <summary>The billing information, <see cref="SwissQrBill.BillingInformation"/>.</summary>
    BillingInformation,

    /// <summary>The alternative schemes, <see cref="SwissQrBill.AlternativeSchemes"/>.</summary>
    AlternativeSchemes,
}
