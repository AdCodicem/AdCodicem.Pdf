using System.Buffers;
using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Checks what a <see cref="SwissQrBill"/> is made of against <see cref="SwissQrGuidelines"/>, and keeps every fault. The builder and the reader of a payload
/// call the same checks, and add the faults only one of them can find.
/// </summary>
internal sealed class SwissQrBillRules
{
    private static readonly SearchValues<char> Letters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    private readonly List<SwissQrBillFault> _faults = [];

    /// <summary>Gets a value indicating whether a fault was found so far.</summary>
    public bool HasFaults => _faults.Count > 0;

    /// <summary>Keeps a fault.</summary>
    public void Add(SwissQrBillField field, string section, string message) => _faults.Add(new(field, message, section));

    /// <summary>Checks the account by itself (4.2.2).</summary>
    public void CheckAccount(Iban account)
    {
        if (!IsSwiss(account))
        {
            Add(SwissQrBillField.Account, "4.2.2", "The account is a Swiss or a Liechtenstein one: its IBAN starts with CH or LI.");
        }
    }

    /// <summary>Checks the texts of an address (4.2.2, 4.3.1).</summary>
    /// <param name="party">The field of the party as a whole, which those of its parts follow in order.</param>
    /// <param name="name">Its name.</param>
    /// <param name="street">Its street, or null.</param>
    /// <param name="buildingNumber">The number of its building, or null.</param>
    /// <param name="postalCode">Its postal code.</param>
    /// <param name="town">Its town.</param>
    public void CheckParty(SwissQrBillField party, string name, string? street, string? buildingNumber, string postalCode, string town)
    {
        CheckText(party + 1, name, SwissQrGuidelines.MaximumName, "name");
        CheckText(party + 2, street, SwissQrGuidelines.MaximumStreet, "street");
        CheckText(party + 3, buildingNumber, SwissQrGuidelines.MaximumBuildingNumber, "building number");
        CheckText(party + 4, postalCode, SwissQrGuidelines.MaximumPostalCode, "postal code");
        CheckText(party + 5, town, SwissQrGuidelines.MaximumTown, "town");

        // DE-78462, D-78462 or FL-9490: no country has letters alone before a hyphen but for its own.
        if (postalCode.IndexOf('-') is > 0 and var hyphen && !postalCode.AsSpan(0, hyphen).ContainsAnyExcept(Letters))
        {
            Add(party + 4, "4.2.2", "The postal code is written without the country: leave the letters before the hyphen out, and the hyphen.");
        }
    }

    /// <summary>Checks an amount (4.2.2), and that of a bill that is not to be paid (4.4).</summary>
    /// <param name="amount">The amount, or null where it is left blank.</param>
    /// <param name="message">The message, or null.</param>
    public void CheckAmount(decimal? amount, string? message)
    {
        if (SwissQrGuidelines.ForbidsPayment(message))
        {
            if (amount is not 0)
            {
                Add(SwissQrBillField.Amount, "4.4", "The message says that the bill is not to be paid, and the amount of such a bill is 0.00.");
            }
        }
        else if (amount is 0)
        {
            Add(
                SwissQrBillField.Amount,
                "4.4",
                "An amount of 0.00 is that of a bill not to be paid, whose message is then exactly the guidelines' own, such as DO NOT USE FOR PAYMENT.");
        }
        else if (amount is { } value && (value is < SwissQrGuidelines.MinimumAmount or > SwissQrGuidelines.MaximumAmount || decimal.Round(value, 2) != value))
        {
            Add(SwissQrBillField.Amount, "4.2.2", "The amount is from 0.01 to 999,999,999.99, in whole hundredths.");
        }
    }

    /// <summary>Checks that the account is paid in the currency (2.10).</summary>
    /// <param name="account">The account.</param>
    /// <param name="currency">The currency, or null where it is not known.</param>
    public void CheckCurrency(Iban account, SwissQrCurrency? currency)
    {
        if (currency is SwissQrCurrency.Euros && IsSwiss(account) && SwissQrGuidelines.IsQrIban(account))
        {
            Add(SwissQrBillField.Currency, "2.10", "The account is a QR-IBAN, which is paid in francs alone: a bill in euros has the account's other IBAN.");
        }
    }

    /// <summary>Checks that the reference is one the account goes with (2.10, 2.12, 4.3.2).</summary>
    /// <param name="account">The account.</param>
    /// <param name="reference">The reference, or null for none.</param>
    public void CheckReference(Iban account, SwissQrBillReference? reference)
    {
        if (!IsSwiss(account))
        {
            return;
        }

        var hasQrReference = reference is { } given && given is SwissQrReference;

        if (!SwissQrGuidelines.IsQrIban(account))
        {
            if (hasQrReference)
            {
                Add(SwissQrBillField.Reference, "4.3.2", "A QR reference goes with a QR-IBAN, and the account is another IBAN: give the QR-IBAN, or a creditor reference.");
            }

            return;
        }

        if (!hasQrReference)
        {
            Add(SwissQrBillField.Reference, "4.3.2", "The account is a QR-IBAN, which goes with a QR reference: give one, or the account's other IBAN.");
        }
    }

    /// <summary>Checks the message by itself (4.3.3).</summary>
    public void CheckMessage(string? message) =>
        CheckText(SwissQrBillField.Message, message, SwissQrGuidelines.MaximumAdditionalInformation, "message", "4.3.3");

    /// <summary>Checks the billing information, and the length it shares with the message (4.3.3).</summary>
    /// <returns><see langword="true"/> where nothing is wrong with it.</returns>
    public bool CheckBillingInformation(string? billingInformation, string? message)
    {
        const int Maximum = SwissQrGuidelines.MaximumAdditionalInformation;
        var before = _faults.Count;

        CheckText(SwissQrBillField.BillingInformation, billingInformation, Maximum, "billing information", "4.3.3");

        if (billingInformation is not null && !(billingInformation.Length >= 4 && billingInformation.StartsWith("//", StringComparison.Ordinal)))
        {
            Add(SwissQrBillField.BillingInformation, "4.3.3", "The billing information starts with // and the two characters that name its syntax, such as //S1.");
        }

        if (message is { Length: <= Maximum } && billingInformation is { Length: <= Maximum } && message.Length + billingInformation.Length > Maximum)
        {
            Add(
                SwissQrBillField.Message,
                "4.3.3",
                Invariant($"The message and the billing information have {Maximum} characters at most together, and these have {message.Length + billingInformation.Length}."));
        }

        return _faults.Count == before;
    }

    /// <summary>Checks an alternative scheme (4.2.2).</summary>
    /// <returns><see langword="true"/> where nothing is wrong with it.</returns>
    public bool CheckAlternativeScheme(string scheme)
    {
        var before = _faults.Count;
        CheckText(SwissQrBillField.AlternativeSchemes, scheme, SwissQrGuidelines.MaximumAlternativeScheme, "alternative scheme");
        return _faults.Count == before;
    }

    /// <summary>Gives a bill made without what is faulty, with the faults found if any, provided its code can hold it (6.2); the faults alone otherwise.</summary>
    public SwissQrBillCheck Conclude(SwissQrBill bill)
    {
        var length = Encoding.UTF8.GetByteCount(bill.Payload);

        if (length > SwissQrGuidelines.MaximumPayloadLength)
        {
            Add(
                SwissQrBillField.Payload,
                "6.2",
                Invariant($"The bill takes {length} bytes, its letters outside ASCII two or three each, and its code holds {SwissQrGuidelines.MaximumPayloadLength}: shorten its texts."));
            return Conclude();
        }

        return HasFaults ? new SwissQrBillWithFaults(bill, Conclude()) : bill;
    }

    /// <summary>Gives the faults found, one at least.</summary>
    public SwissQrBillFaults Conclude() => new([.. _faults.OrderBy(static fault => fault.Field)]);

    /// <summary>Tells whether an account is one a bill may have (4.2.2).</summary>
    private static bool IsSwiss(Iban account) => account.Value.StartsWith("CH", StringComparison.Ordinal) || account.Value.StartsWith("LI", StringComparison.Ordinal);

    /// <summary>Checks a text of a line: neither blank, nor too long, nor with a character a code may not hold (4.1.1). Null is an optional one left out.</summary>
    private void CheckText(SwissQrBillField field, string? text, int maximum, string name, string section = "4.2.2")
    {
        if (text is null)
        {
            return;
        }

        // A soft hyphen is permitted, and prints as nothing.
        if (string.IsNullOrWhiteSpace(text.Replace("\u00AD", string.Empty, StringComparison.Ordinal)))
        {
            Add(field, section, $"The {name} is blank.");
            return;
        }

        if (text.Length > maximum)
        {
            Add(field, section, Invariant($"The {name} has {maximum} characters at most, and this one {text.Length}."));
        }

        if (SwissQrGuidelines.FindForbidden(text) is >= 0 and var place)
        {
            Add(field, "4.1.1", $"The {name} has a character a QR-bill may not hold, {Describe(text, place)}: it takes Latin letters, with or without accents, digits and common signs.");
        }
    }

    /// <summary>Names a character by its code, and shows it where it can be shown.</summary>
    private static string Describe(string text, int place)
    {
        var known = Rune.TryGetRuneAt(text, place, out var rune);
        var code = Invariant($"U+{(known ? rune.Value : text[place]):X4}");

        return known && Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.SpaceSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
            ? $"\"{rune}\" ({code})"
            : code;
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
