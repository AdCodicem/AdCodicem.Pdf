using System.Globalization;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// A Swiss QR-bill: what is to be paid, to whom and by whom, as version 2.4 of SIX's <em>Swiss Implementation Guidelines for the QR-bill</em> has it, in force
/// since 14 November 2026. Immutable, built by <see cref="CreateBuilder"/> or read from the text of a code by <see cref="FromPayload"/>.
/// </summary>
/// <remarks>
/// A bill that exists follows every rule of the guidelines: what does not is no bill, and <see cref="SwissQrBillBuilder.Check"/> and
/// <see cref="CheckPayload"/> say all that keeps it from being one. Nothing is cut or replaced to make it fit; the additional lines of a code that are
/// faulty are left out by <see cref="CheckPayload"/> alone, which says so.
/// </remarks>
/// <example>
/// <code>
/// var bill = SwissQrBill.CreateBuilder()
///     .PaidTo((Iban)"CH64 3196 1000 0044 2155 7", new SwissQrParty("Max Muster &amp; Söhne", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "123"))
///     .OwedBy(new SwissQrParty("Simon Muster", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "1"))
///     .Amount(50m)
///     .Reference((SwissQrReference)"00 00082 07791 22585 74212 86694")
///     .Build();
/// </code>
/// </example>
public sealed record SwissQrBill
{
    internal SwissQrBill(
        Iban account,
        SwissQrParty creditor,
        SwissQrParty? debtor,
        decimal? amount,
        SwissQrCurrency currency,
        SwissQrBillReference? reference,
        string? message,
        string? billingInformation,
        IReadOnlyList<string> alternativeSchemes)
    {
        Account = account;
        Creditor = creditor;
        Debtor = debtor;
        Amount = amount;
        Currency = currency;
        Reference = reference;
        Message = message;
        BillingInformation = billingInformation;
        AlternativeSchemes = alternativeSchemes;
        Payload = Write();
    }

    /// <summary>Gets the account paid, a Swiss or a Liechtenstein one, by its IBAN or its QR-IBAN.</summary>
    public Iban Account { get; }

    /// <summary>Gets who is paid.</summary>
    public SwissQrParty Creditor { get; }

    /// <summary>Gets who pays, or null where the bill leaves it to be filled in.</summary>
    public SwissQrParty? Debtor { get; }

    /// <summary>
    /// Gets the amount, from 0.01 to 999,999,999.99, or null where whoever pays fills it in. It is 0 on a bill that is not to be paid, whose
    /// <see cref="Message"/> says so.
    /// </summary>
    public decimal? Amount { get; }

    /// <summary>Gets the currency.</summary>
    public SwissQrCurrency Currency { get; }

    /// <summary>Gets the reference by which who is paid finds the invoice, or null for none.</summary>
    public SwissQrBillReference? Reference { get; }

    /// <summary>Gets what whoever is paid tells whoever pays, or null for nothing. With <see cref="BillingInformation"/> it has 140 characters at most.</summary>
    public string? Message { get; }

    /// <summary>Gets what the software of whoever pays reads to book the invoice, such as <c>//S1/10/10201409</c>, or null for nothing.</summary>
    public string? BillingInformation { get; }

    /// <summary>Gets the parameters of the other ways to pay the bill, two at most, of 1 to 100 characters each, such as <c>eBill/B/simon.muster@example.com</c>.</summary>
    public IReadOnlyList<string> AlternativeSchemes { get; }

    /// <summary>Gets the text of the code, its lines ended by line feeds. It says all that the bill does.</summary>
    internal string Payload { get; }

    /// <summary>Starts a bill, in francs, that says nothing else yet.</summary>
    /// <returns>The builder.</returns>
    public static SwissQrBillBuilder CreateBuilder() => new();

    /// <summary>Reads the bill back from the text of its code, as a scanner gives it.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The bill.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="SwissQrBillException">The text is not that of a QR-bill, or the bill breaks a rule: the exception has every fault. It is thrown too where only the
    /// billing information or the alternative schemes are faulty: <see cref="CheckPayload"/> then gives the bill without them.</exception>
    public static SwissQrBill FromPayload(string text) => Given(CheckPayload(text));

    /// <summary>Reads the bill back from the text of its code, as <see cref="FromPayload"/> does, giving its faults rather than throwing them.</summary>
    /// <param name="text">The text, its lines ended by line feeds, or by carriage returns and line feeds. One more line end after the last, as a scanner may add, is left out.</param>
    /// <returns>The bill; the bill without its faulty additional lines, and their faults; or all the faults.</returns>
    /// <remarks>
    /// <para>
    /// The rules are those of a bill that is built. Where they are broken by the billing information or the alternative schemes alone, lines 32 and after, the
    /// bill can be paid all the same, and a <see cref="SwissQrBillWithFaults"/> has it. A fault anywhere else gives no bill.
    /// </para>
    /// <para>
    /// A code written under an earlier version of the guidelines can break one: with a combined address, which
    /// version 2.3 withdrew, or in euros with a QR-IBAN, which version 2.4 did.
    /// </para>
    /// <para>The text may come from anywhere: one longer than the 997 characters a code holds is refused before it is read.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static SwissQrBillCheck CheckPayload(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return SwissQrBillReader.Read(text);
    }

    /// <summary>Starts a bill from this one, which stays as it is.</summary>
    /// <returns>A builder that holds what this bill holds.</returns>
    public SwissQrBillBuilder ToBuilder() => new(this);

    /// <summary>Tells whether another bill says the same.</summary>
    /// <param name="other">The other bill.</param>
    /// <returns><see langword="true"/> where the codes of both are the same.</returns>
    public bool Equals(SwissQrBill? other) => other is not null && Payload == other.Payload;

    /// <inheritdoc/>
    public override int GetHashCode() => Payload.GetHashCode(StringComparison.Ordinal);

    /// <summary>Gives the bill of a check, or throws its faults.</summary>
    internal static SwissQrBill Given(SwissQrBillCheck check) => check switch
    {
        SwissQrBill bill => bill,
        SwissQrBillFaults faults => throw new SwissQrBillException(faults),
        SwissQrBillWithFaults read => throw new SwissQrBillException(read.Faults),
        null => throw new System.Diagnostics.UnreachableException(),
    };

    /// <summary>Writes the lines of the code (4.2.2): each is there, empty where it says nothing, but the last three, which are left out from the last that says something.</summary>
    private string Write()
    {
        var (type, reference) = Reference switch
        {
            SwissQrReference value => ("QRR", value.Value),
            CreditorReference value => ("SCOR", value.Value),
            null => ("NON", string.Empty),
        };
        var additional = AlternativeSchemes.Count > 0
            ? $"\n{BillingInformation}\n{string.Join('\n', AlternativeSchemes)}"
            : BillingInformation is null ? string.Empty : $"\n{BillingInformation}";

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{SwissQrGuidelines.Type}\n{SwissQrGuidelines.Version}\n{SwissQrGuidelines.Coding}\n{Account.Value}\n{Write(Creditor)}\n{Write(null)}\n{Amount:0.00}\n{SwissQrGuidelines.CodeOf(Currency)}\n{Write(Debtor)}\n{type}\n{reference}\n{Message}\n{SwissQrGuidelines.Trailer}{additional}");
    }

    private static string Write(SwissQrParty? party) => party is null
        ? "\n\n\n\n\n\n"
        : $"{SwissQrGuidelines.StructuredAddress}\n{party.Name}\n{party.Street}\n{party.BuildingNumber}\n{party.PostalCode}\n{party.Town}\n{party.Country.Value}";
}
