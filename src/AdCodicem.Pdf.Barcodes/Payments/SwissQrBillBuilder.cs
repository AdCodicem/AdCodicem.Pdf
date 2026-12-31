namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Builds a <see cref="SwissQrBill"/> a call at a time, from nothing (<see cref="SwissQrBill.CreateBuilder"/>) or from an instance
/// (<see cref="SwissQrBill.ToBuilder"/>).
/// </summary>
/// <remarks>
/// <para>
/// A call refuses only what is no value at all, a null or a type's default. What the guidelines forbid is found by <see cref="Check"/> and <see cref="Build"/>,
/// all of it at once: their rules tie the fields together, and whoever fills in a form corrects them together.
/// </para>
/// <para>
/// A text has the characters the guidelines allow: the Latin letters of Unicode's first three blocks, their digits and signs, Ș, ș, Ț, ț and €. Another is a
/// fault, and is not replaced.
/// </para>
/// <para>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</para>
/// </remarks>
public sealed class SwissQrBillBuilder
{
    private readonly List<string> _alternativeSchemes = [];
    private Creditor? _creditor;
    private SwissQrParty? _debtor;
    private decimal? _amount;
    private SwissQrCurrency _currency;
    private SwissQrBillReference? _reference;
    private string? _message;
    private string? _billingInformation;

    internal SwissQrBillBuilder()
    {
    }

    internal SwissQrBillBuilder(SwissQrBill bill)
    {
        _creditor = new(bill.Account, bill.Creditor);
        (_debtor, _amount, _currency, _reference) = (bill.Debtor, bill.Amount, bill.Currency, bill.Reference);
        (_message, _billingInformation) = (bill.Message, bill.BillingInformation);
        _alternativeSchemes.AddRange(bill.AlternativeSchemes);
    }

    /// <summary>Says who is paid, and on which account: <see cref="SwissQrBill.Creditor"/> and <see cref="SwissQrBill.Account"/>. Every bill needs it.</summary>
    /// <param name="account">The account: a QR-IBAN goes with a <see cref="SwissQrReference"/> and in francs, another IBAN with a <see cref="CreditorReference"/> or none.</param>
    /// <param name="party">The holder of the account, by the name the bank has.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="party"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="account"/> is its type's default.</exception>
    public SwissQrBillBuilder PaidTo(Iban account, SwissQrParty party)
    {
        ArgumentNullException.ThrowIfNull(party);

        _creditor = new(PaymentCharacters.Given(account, account.Value), party);
        return this;
    }

    /// <summary>Says who pays: <see cref="SwissQrBill.Debtor"/>.</summary>
    /// <param name="party">Who pays.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="party"/> is null.</exception>
    public SwissQrBillBuilder OwedBy(SwissQrParty party)
    {
        ArgumentNullException.ThrowIfNull(party);

        _debtor = party;
        return this;
    }

    /// <summary>Leaves who pays to be filled in by hand.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder LeaveDebtorBlank()
    {
        _debtor = null;
        return this;
    }

    /// <summary>Asks for Swiss francs, as a bill does unless it is told otherwise: <see cref="SwissQrBill.Currency"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder InFrancs()
    {
        _currency = SwissQrCurrency.Francs;
        return this;
    }

    /// <summary>Asks for euros, which a QR-IBAN does not take: <see cref="SwissQrBill.Currency"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder InEuros()
    {
        _currency = SwissQrCurrency.Euros;
        return this;
    }

    /// <summary>Sets <see cref="SwissQrBill.Amount"/>.</summary>
    /// <param name="amount">The amount, from 0.01 to 999,999,999.99, in whole hundredths; or 0 where the message says that the bill is not to be paid.</param>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder Amount(decimal amount)
    {
        _amount = amount;
        return this;
    }

    /// <summary>Leaves the amount for whoever pays to fill in.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder LeaveAmountBlank()
    {
        _amount = null;
        return this;
    }

    /// <summary>Sets <see cref="SwissQrBill.Reference"/>.</summary>
    /// <param name="reference">A <see cref="SwissQrReference"/> with a QR-IBAN, a <see cref="CreditorReference"/> with another IBAN.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="reference"/>, or the reference it holds, is its type's default.</exception>
    public SwissQrBillBuilder Reference(SwissQrBillReference reference)
    {
        var held = reference switch
        {
            SwissQrReference value => value.Value,
            CreditorReference value => value.Value,
            null => string.Empty,
        };

        _reference = PaymentCharacters.Given(reference, held);
        return this;
    }

    /// <summary>Gives no reference, which a QR-IBAN does not allow.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder WithoutReference()
    {
        _reference = null;
        return this;
    }

    /// <summary>Sets <see cref="SwissQrBill.Message"/>.</summary>
    /// <param name="text">The text, of 1 to 140 characters, those of the billing information counted.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public SwissQrBillBuilder Message(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        _message = text;
        return this;
    }

    /// <summary>Says nothing to whoever pays.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder WithoutMessage()
    {
        _message = null;
        return this;
    }

    /// <summary>Sets <see cref="SwissQrBill.BillingInformation"/>.</summary>
    /// <param name="text">The text, which starts with <c>//</c> and the two characters that name its syntax, such as <c>//S1</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public SwissQrBillBuilder BillingInformation(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        _billingInformation = text;
        return this;
    }

    /// <summary>Gives nothing to the software of whoever pays.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder WithoutBillingInformation()
    {
        _billingInformation = null;
        return this;
    }

    /// <summary>Adds another way to pay the bill, after those given already: <see cref="SwissQrBill.AlternativeSchemes"/>.</summary>
    /// <param name="parameters">Its parameters, of 1 to 100 characters, which start with its name, such as <c>eBill/B/simon.muster@example.com</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is null.</exception>
    public SwissQrBillBuilder AlternativeScheme(string parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        _alternativeSchemes.Add(parameters);
        return this;
    }

    /// <summary>Gives no other way to pay the bill, those given already included.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SwissQrBillBuilder WithoutAlternativeSchemes()
    {
        _alternativeSchemes.Clear();
        return this;
    }

    /// <summary>Checks the bill as this builder holds it, without an exception.</summary>
    /// <returns>The bill, which a later call on the builder does not change, or all its faults; never a <see cref="SwissQrBillWithFaults"/>, for a bill that is built leaves nothing out.</returns>
    public SwissQrBillCheck Check()
    {
        var rules = new SwissQrBillRules();

        rules.CheckAmount(_amount, _message);
        rules.CheckMessage(_message);
        rules.CheckBillingInformation(_billingInformation, _message);

        if (_alternativeSchemes.Count > SwissQrGuidelines.MaximumAlternativeSchemes)
        {
            rules.Add(
                SwissQrBillField.AlternativeSchemes,
                "4.2.2",
                FormattableString.Invariant($"A bill has two alternative schemes at most, and this one {_alternativeSchemes.Count}."));
        }

        foreach (var scheme in _alternativeSchemes)
        {
            rules.CheckAlternativeScheme(scheme);
        }

        if (_debtor is { } debtor)
        {
            Check(SwissQrBillField.Debtor, debtor);
        }

        if (_creditor is not { } creditor)
        {
            rules.Add(SwissQrBillField.Creditor, "4.2.2", "The bill does not say who is paid, and on which account: call PaidTo.");
            return rules.Conclude();
        }

        Check(SwissQrBillField.Creditor, creditor.Party);
        rules.CheckAccount(creditor.Account);
        rules.CheckCurrency(creditor.Account, _currency);
        rules.CheckReference(creditor.Account, _reference);

        return rules.HasFaults
            ? rules.Conclude()
            : rules.Conclude(new SwissQrBill(
                creditor.Account, creditor.Party, _debtor, _amount, _currency, _reference, _message, _billingInformation, Array.AsReadOnly(_alternativeSchemes.ToArray())));

        void Check(SwissQrBillField field, SwissQrParty party) =>
            rules.CheckParty(field, party.Name, party.Street, party.BuildingNumber, party.PostalCode, party.Town);
    }

    /// <summary>Gives the bill as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    /// <exception cref="SwissQrBillException">The bill breaks a rule of the guidelines: the exception has every fault, as <see cref="Check"/> gives them.</exception>
    public SwissQrBill Build() => SwissQrBill.Given(Check());

    /// <summary>Who is paid: an account and its holder, given together.</summary>
    private readonly record struct Creditor(Iban Account, SwissQrParty Party);
}
