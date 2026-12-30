namespace AdCodicem.Pdf.Barcodes;

/// <summary>The headings of a slip in one language, as version 2.4 of the guidelines words them (annex C).</summary>
internal sealed record SwissQrHeadings(
    string PaymentPart,
    string Receipt,
    string Account,
    string Reference,
    string AdditionalInformation,
    string PayableBy,
    string PayableByBlank,
    string Currency,
    string Amount,
    string AcceptancePoint)
{
    // In the order of SwissQrLanguage.
    private static readonly SwissQrHeadings[] All =
    [
        new("Zahlteil", "Empfangsschein", "Konto / Zahlbar an", "Referenz", "Zusätzliche Informationen", "Zahlbar durch", "Zahlbar durch (Name/Adresse)", "Währung", "Betrag", "Annahmestelle"),
        new("Section paiement", "Récépissé", "Compte / Payable à", "Référence", "Informations supplémentaires", "Payable par", "Payable par (nom/adresse)", "Monnaie", "Montant", "Point de dépôt"),
        new("Sezione pagamento", "Ricevuta", "Conto / Pagabile a", "Riferimento", "Informazioni supplementari", "Pagabile da", "Pagabile da (nome/indirizzo)", "Valuta", "Importo", "Punto di accettazione"),
        new("Part da pajament", "Quittanza", "Conto / Da pajar a", "Referenza", "Infurmaziuns supplementaras", "Da pajar da", "Da pajar da (num/adressa)", "Valuta", "Import", "Post da recepziun"),
        new("Payment part", "Receipt", "Account / Payable to", "Reference", "Additional information", "Payable by", "Payable by (name/address)", "Currency", "Amount", "Acceptance point"),
    ];

    /// <summary>Gives the headings in a language.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="language"/> is none of the five.</exception>
    public static SwissQrHeadings In(SwissQrLanguage language) => (uint)language < (uint)All.Length
        ? All[(int)language]
        : throw new ArgumentOutOfRangeException(nameof(language), language, "The value is not one of the five languages.");
}
