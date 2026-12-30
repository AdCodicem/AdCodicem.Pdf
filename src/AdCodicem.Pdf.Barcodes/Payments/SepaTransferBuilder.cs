using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Builds a <see cref="SepaTransfer"/> a call at a time, from nothing (<see cref="SepaTransfer.CreateBuilder"/>) or from an instance
/// (<see cref="SepaTransfer.ToBuilder"/>).
/// </summary>
/// <remarks>
/// <para>
/// A value the guidelines forbid is refused by the call that gives it. A text holds no control character and no line separator, which would end its
/// line in the code, and its length is counted in characters, one that UTF-16 writes with two being one.
/// </para>
/// <para>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</para>
/// </remarks>
public sealed class SepaTransferBuilder
{
    private const decimal MinimumAmount = 0.01m;
    private const decimal MaximumAmount = 999_999_999.99m;

    private Beneficiary? _beneficiary;
    private Bic? _bic;
    private decimal? _amount;
    private PaymentPurpose? _purpose;
    private SepaRemittance? _remittance;
    private string? _note;

    internal SepaTransferBuilder()
    {
    }

    internal SepaTransferBuilder(SepaTransfer transfer)
    {
        _beneficiary = new(transfer.Name, transfer.Iban);
        (_bic, _amount, _purpose, _remittance, _note) = (transfer.Bic, transfer.Amount, transfer.Purpose, transfer.Remittance, transfer.Note);
    }

    /// <summary>Says who is paid: <see cref="SepaTransfer.Name"/> and <see cref="SepaTransfer.Iban"/>. Every transfer needs it.</summary>
    /// <param name="name">The name of the account's holder, of 1 to 70 characters.</param>
    /// <param name="iban">The account.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank, too long, or has a character the code cannot hold; or <paramref name="iban"/> is its type's default.</exception>
    public SepaTransferBuilder To(string name, Iban iban)
    {
        _beneficiary = new(Checked(name, 70, "The name of who is paid"), PaymentCharacters.Given(iban, iban.Value));
        return this;
    }

    /// <summary>Names the bank that has the account, <see cref="SepaTransfer.Bic"/>, which a transfer out of the European Economic Area must.</summary>
    /// <param name="bic">The bank's code.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="bic"/> is its type's default.</exception>
    public SepaTransferBuilder ThroughBank(Bic bic)
    {
        _bic = PaymentCharacters.Given(bic, bic.Value);
        return this;
    }

    /// <summary>Leaves the bank to be found from the account.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SepaTransferBuilder WithoutBank()
    {
        _bic = null;
        return this;
    }

    /// <summary>Sets <see cref="SepaTransfer.Amount"/>.</summary>
    /// <param name="euros">The amount in euros, from 0.01 to 999,999,999.99, in whole cents.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="euros"/> is out of these bounds, or has a part of a cent.</exception>
    public SepaTransferBuilder Amount(decimal euros)
    {
        _amount = euros is >= MinimumAmount and <= MaximumAmount && decimal.Round(euros, 2) == euros
            ? euros
            : throw new ArgumentOutOfRangeException(nameof(euros), euros, "The amount of a SEPA credit transfer is from 0.01 to 999,999,999.99 euros, in whole cents.");
        return this;
    }

    /// <summary>Leaves the amount for whoever pays to fill in.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SepaTransferBuilder LeaveAmountBlank()
    {
        _amount = null;
        return this;
    }

    /// <summary>Tells who is paid which payment this is by a reference, in place of what an earlier call gave: <see cref="SepaTransfer.Remittance"/>.</summary>
    /// <param name="reference">The reference.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="reference"/> is its type's default.</exception>
    public SepaTransferBuilder Reference(CreditorReference reference)
    {
        _remittance = new SepaReferenceRemittance(PaymentCharacters.Given(reference, reference.Value));
        return this;
    }

    /// <summary>Tells who is paid which payment this is by a text, in place of what an earlier call gave: <see cref="SepaTransfer.Remittance"/>.</summary>
    /// <param name="text">The text, of 1 to 140 characters.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, too long, or has a character the code cannot hold.</exception>
    public SepaTransferBuilder Message(string text)
    {
        _remittance = new SepaTextRemittance(Checked(text, 140, "The message of a transfer"));
        return this;
    }

    /// <summary>Tells who is paid nothing of which payment this is: neither a reference nor a message.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SepaTransferBuilder WithoutRemittance()
    {
        _remittance = null;
        return this;
    }

    /// <summary>Sets <see cref="SepaTransfer.Purpose"/>.</summary>
    /// <param name="purpose">Why the payment is made.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="purpose"/> is its type's default.</exception>
    public SepaTransferBuilder For(PaymentPurpose purpose)
    {
        _purpose = PaymentCharacters.Given(purpose, purpose.Value);
        return this;
    }

    /// <summary>Says nothing of why the payment is made.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SepaTransferBuilder WithoutPurpose()
    {
        _purpose = null;
        return this;
    }

    /// <summary>Sets <see cref="SepaTransfer.Note"/>, which a banking application may show to whoever pays.</summary>
    /// <param name="text">The text, of 1 to 70 characters.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, too long, or has a character the code cannot hold.</exception>
    public SepaTransferBuilder Note(string text)
    {
        _note = Checked(text, 70, "The note to whoever pays");
        return this;
    }

    /// <summary>Says nothing to whoever pays.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public SepaTransferBuilder WithoutNote()
    {
        _note = null;
        return this;
    }

    /// <summary>Gives the transfer as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    /// <exception cref="InvalidOperationException">
    /// The transfer says not who is paid; or its account is outside the European Economic Area and its bank is not named; or it takes more than
    /// 331 bytes, which texts outside ASCII can.
    /// </exception>
    public SepaTransfer Build()
    {
        if (_beneficiary is not { } beneficiary)
        {
            throw new InvalidOperationException("A transfer says who is paid: call To.");
        }

        if (_bic is null && !beneficiary.Iban.IsInEuropeanEconomicArea)
        {
            throw new InvalidOperationException(
                $"The account is outside the European Economic Area ({beneficiary.Iban.Value[..2]}), so that the transfer names its bank by its BIC: call ThroughBank.");
        }

        var transfer = new SepaTransfer(beneficiary.Name, beneficiary.Iban, _bic, _amount, _purpose, _remittance, _note);
        var length = transfer.ToPayload().Length;

        return length <= SepaTransfer.MaximumPayloadLength
            ? transfer
            : throw new InvalidOperationException(FormattableString.Invariant(
                $"The code of the transfer takes {length} bytes, and it holds {SepaTransfer.MaximumPayloadLength} at most: shorten the name, the message or the note."));
    }

    /// <summary>Gives a text, refusing one its field cannot hold.</summary>
    private static string Checked(string text, int maximum, string field, [CallerArgumentExpression(nameof(text))] string? name = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text, name);

        // The number of characters is known only once they are counted; the length first, so that a text of any size is refused at once.
        var count = text.Length <= 2 * maximum ? PaymentCharacters.Count(text) : text.Length;

        return count switch
        {
            < 0 => throw new ArgumentException($"{field} holds a lone surrogate, which no encoding writes.", name),
            _ when count > maximum => throw new ArgumentException(FormattableString.Invariant($"{field} has {maximum} characters at most."), name),
            _ when PaymentCharacters.BreaksLines(text) => throw new ArgumentException($"{field} holds a control character or a line separator, which would end its line in the code.", name),
            _ => text,
        };
    }

    /// <summary>Who is paid: a name and its account, given together.</summary>
    private readonly record struct Beneficiary(string Name, Iban Iban);
}
