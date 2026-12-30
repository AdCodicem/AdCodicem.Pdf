using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>The invoices of M10's acceptance that take the code of a SEPA credit transfer: one that claims nothing, and PDF/A-3u, PDF/A-3b, and PDF/A-2a with PDF/UA-1.</summary>
public static class InvoicesToPay
{
    /// <summary>The document that claims PDF/UA-1 as well.</summary>
    public const string Accessible = "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf";

    /// <summary>The documents.</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        "documents/invoice/chromium-invoice-fr.pdf",
        "vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf",
        "vendor/docentric/aspose-d365-facturx-extended-invoice.pdf",
        Accessible,
    ];

    /// <summary>The transfer the code asks for: the payee and the account EPC069-12 prints, and a creditor reference.</summary>
    public static SepaTransfer Transfer { get; } = SepaTransfer.CreateBuilder()
        .To("Franz Mustermänn", Iban.Create("DE71110220330123456789")).Amount(12.3m).Reference(CreditorReference.Create("RF18539007547034")).Build();

    /// <summary>Opens an invoice, stamps the code on its pages, 3 cm wide, and gives it to <paramref name="save"/>.</summary>
    public static void Stamp(string file, Action<IPdfDocument> save)
    {
        ArgumentNullException.ThrowIfNull(save);
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Barcode(Transfer.ToQrCode(), 85).AtBottomRight().Build());
        save(document);
    }
}
