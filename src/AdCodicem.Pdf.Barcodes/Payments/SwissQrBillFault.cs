namespace AdCodicem.Pdf.Barcodes;

/// <summary>One thing that keeps a <see cref="SwissQrBill"/> from being one, or a line of a code from being in it.</summary>
public sealed record SwissQrBillFault
{
    internal SwissQrBillFault(SwissQrBillField field, string message, string section) => (Field, Message, Section) = (field, message, section);

    /// <summary>Gets what it is about.</summary>
    public SwissQrBillField Field { get; }

    /// <summary>
    /// Gets what is wrong and what the guidelines ask for, in sentences. Of what was given it quotes a character, or the two letters an IBAN starts with, at most.
    /// </summary>
    public string Message { get; }

    /// <summary>Gets the section of SIX's <em>Swiss Implementation Guidelines for the QR-bill</em>, version 2.4, that has the rule, such as <c>4.2.2</c>.</summary>
    public string Section { get; }
}
