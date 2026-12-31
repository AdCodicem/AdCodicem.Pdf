using System.Globalization;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Reads the text of a Swiss QR code back into a <see cref="SwissQrBill"/>. The text comes from a code anyone may have drawn: its length is bounded before
/// anything is read, and what it holds goes through the checks a built bill goes through.
/// </summary>
internal static class SwissQrBillReader
{
    // The lines a code always has, and with the three that are left out where they say nothing (4.2.2).
    private const int LineCount = 31;
    private const int MaximumLineCount = LineCount + 1 + SwissQrGuidelines.MaximumAlternativeSchemes;

    // The lines of an address, its type first.
    private const int PartyLineCount = 7;

    /// <summary>Reads a bill.</summary>
    /// <param name="text">The text of the code.</param>
    /// <returns>The bill, without the additional lines that are faulty where nothing else is, or all its faults.</returns>
    public static SwissQrBillCheck Read(string text)
    {
        var rules = new SwissQrBillRules();

        if (!TrySplit(text, rules, out var lines))
        {
            return rules.Conclude();
        }

        var account = ReadAccount(lines[3], rules);
        var creditor = ReadParty(lines.AsSpan(4, PartyLineCount), SwissQrBillField.Creditor, rules);

        if (!AreEmpty(lines.AsSpan(11, PartyLineCount)))
        {
            rules.Add(SwissQrBillField.UltimateCreditor, "4.2.2", "The lines of the ultimate creditor, 12 to 18, are kept for later, and are empty.");
        }

        var message = Optional(lines[29]);
        var currency = ReadCurrency(lines[19], rules);
        var debtorLines = lines.AsSpan(20, PartyLineCount);
        var debtor = AreEmpty(debtorLines) ? null : ReadParty(debtorLines, SwissQrBillField.Debtor, rules);

        if (TryReadAmount(lines[18], rules, out var amount))
        {
            rules.CheckAmount(amount, message);
        }

        var isReference = TryReadReference(lines[27], lines[28], rules, out var reference);

        if (account is { } read)
        {
            rules.CheckCurrency(read, currency);

            if (isReference)
            {
                rules.CheckReference(read, reference);
            }
        }

        rules.CheckMessage(message);

        // What follows is what a bill may not be rejected for (4.2.1, table 7, status A): it is left out where it is faulty.
        var isPayable = !rules.HasFaults;
        var billingInformation = lines.Length > LineCount ? Optional(lines[LineCount]) : null;
        billingInformation = rules.CheckBillingInformation(billingInformation, message) ? billingInformation : null;
        var schemes = lines.Skip(LineCount + 1).Take(SwissQrGuidelines.MaximumAlternativeSchemes)
            .Where(line => line.Length > 0 && rules.CheckAlternativeScheme(line)).ToArray();

        if (lines.Length > MaximumLineCount)
        {
            rules.Add(
                SwissQrBillField.AlternativeSchemes,
                "4.2.2",
                FormattableString.Invariant($"The code of a QR-bill has {MaximumLineCount} lines at most, the last two its alternative schemes, and this text {lines.Length}."));
        }

        // What could not be read is null here and has its fault, so that no bill is made without it.
        return account is { } paid && creditor is not null && currency is { } asked && isPayable
            ? rules.Conclude(new SwissQrBill(paid, creditor, debtor, amount, asked, reference, message, billingInformation, Array.AsReadOnly(schemes)))
            : rules.Conclude();
    }

    /// <summary>
    /// Cuts the text into its lines, and checks that they are those of a QR-bill (4.1.4, 4.2.2): the first fault is the only one, for no line says what it is until then.
    /// </summary>
    private static bool TrySplit(string text, SwissQrBillRules rules, out string[] lines)
    {
        lines = [];

        // A scanner may end what it reads with a line end of its own, which no line of the code follows.
        var suffix = text switch
        {
            [.., '\r', '\n'] => 2,
            [.., '\r' or '\n'] => 1,
            _ => 0,
        };
        var length = text.Length - suffix;

        if (length > SwissQrGuidelines.MaximumPayloadLength)
        {
            return Refuse("6.2", $"The code of a QR-bill has {SwissQrGuidelines.MaximumPayloadLength} characters at most, and this text {length}.");
        }

        // The first line says how all of them end.
        text = text[..length];
        var separator = text.IndexOf('\n') is > 0 and var end && text[end - 1] == '\r' ? "\r\n" : "\n";
        lines = text.Split(separator);

        if (lines[0] != SwissQrGuidelines.Type)
        {
            return Refuse("4.2.2", $"The text is not that of a QR-bill: its first line is not {SwissQrGuidelines.Type}.");
        }

        if (Array.Exists(lines, static line => line.AsSpan().ContainsAny('\r', '\n')))
        {
            return Refuse("4.1.4", $"The lines are not all ended in the same way, by a line feed or by a carriage return and a line feed.");
        }

        if (lines.Length < LineCount)
        {
            return Refuse("4.2.2", $"The code of a QR-bill has {LineCount} to {MaximumLineCount} lines, and this text {lines.Length}.");
        }

        if (lines[1] != SwissQrGuidelines.Version)
        {
            return Refuse("4.2.2", $"The code is of another version than {SwissQrGuidelines.Version}, which is the only one: its second line says so.");
        }

        if (lines[2] != SwissQrGuidelines.Coding)
        {
            return Refuse("4.2.2", $"The code is in another coding than {SwissQrGuidelines.Coding}, which is the only one: its third line says so.");
        }

        return lines[LineCount - 1] == SwissQrGuidelines.Trailer
            || Refuse("4.2.2", $"Line {LineCount} is not {SwissQrGuidelines.Trailer}, which ends what the payment needs: a line is missing, or there is one too many.");

        bool Refuse(string section, FormattableString message)
        {
            rules.Add(SwissQrBillField.Payload, section, FormattableString.Invariant(message));
            return false;
        }
    }

    private static Iban? ReadAccount(string line, SwissQrBillRules rules)
    {
        if (Iban.TryCreate(line, out var account, out var validation) && IsAsWritten(account.Value, line))
        {
            rules.CheckAccount(account);
            return account;
        }

        rules.Add(SwissQrBillField.Account, "4.2.2", validation.ErrorMessage ?? "The account is written without spaces.");
        return null;
    }

    /// <summary>Reads an address (4.2.2, 4.3.1), of the type whose parts are apart.</summary>
    private static SwissQrParty? ReadParty(ReadOnlySpan<string> lines, SwissQrBillField party, SwissQrBillRules rules)
    {
        if (lines[0] != SwissQrGuidelines.StructuredAddress)
        {
            rules.Add(party, "4.2.2", lines[0] == "K"
                ? "The address is a combined one, K, which the guidelines withdrew: its street, postal code and town have a line each, under the type S."
                : "The type of the address is not S, which is the only one.");
            return null;
        }

        var (name, street, buildingNumber, postalCode, town) = (lines[1], Optional(lines[2]), Optional(lines[3]), lines[4], lines[5]);

        rules.CheckParty(party, name, street, buildingNumber, postalCode, town);

        if (CountryCode.TryCreate(lines[6], out var country, out _) && IsAsWritten(country.Value, lines[6]))
        {
            return new(name, postalCode, town, country, street, buildingNumber);
        }

        rules.Add(party + 6, "4.2.2", "The country is not two letters, such as CH.");
        return null;
    }

    private static SwissQrCurrency? ReadCurrency(string line, SwissQrBillRules rules)
    {
        switch (line)
        {
            case "CHF":
                return SwissQrCurrency.Francs;
            case "EUR":
                return SwissQrCurrency.Euros;
            default:
                rules.Add(SwissQrBillField.Currency, "4.2.2", "The currency is neither CHF nor EUR.");
                return null;
        }
    }

    /// <summary>Reads an amount (4.2.2): digits without a leading zero, a point and two digits, or nothing.</summary>
    private static bool TryReadAmount(string line, SwissQrBillRules rules, out decimal? amount)
    {
        amount = null;

        if (line.Length == 0)
        {
            return true;
        }

        var units = line.AsSpan(0, Math.Max(line.Length - 3, 0));

        if (line.Length > "999999999.99".Length || units.IsEmpty || (units is ['0', _, ..]) || units.ContainsAnyExceptInRange('0', '9')
            || line[^3] != '.' || !char.IsAsciiDigit(line[^2]) || !char.IsAsciiDigit(line[^1]))
        {
            rules.Add(SwissQrBillField.Amount, "4.2.2", "The amount is not written as it is in a code: up to nine digits with no leading zero, a point and two digits, such as 1949.75.");
            return false;
        }

        amount = decimal.Parse(line, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>Reads the type of the reference, then the reference (4.2.2).</summary>
    private static bool TryReadReference(string type, string line, SwissQrBillRules rules, out SwissQrBillReference? reference)
    {
        reference = null;

        switch (type)
        {
            case "NON" when line.Length == 0:
                return true;
            case "NON":
                return Refuse("The type of the reference is NON, which says that there is none, and the line after it has one.");
            case "QRR":
                var isQrReference = SwissQrReference.TryCreate(line, out var qrReference, out var validation) && IsAsWritten(qrReference.Value, line);
                reference = qrReference;
                return isQrReference || Refuse(validation.ErrorMessage ?? "The reference is written without spaces.");
            case "SCOR":
                var isCreditorReference = CreditorReference.TryCreate(line, out var creditorReference, out validation) && IsAsWritten(creditorReference.Value, line);
                reference = creditorReference;
                return isCreditorReference || Refuse(validation.ErrorMessage ?? "The reference is written without spaces.");
            default:
                return Refuse("The type of the reference is none of QRR, SCOR and NON.");
        }

        bool Refuse(string message)
        {
            rules.Add(SwissQrBillField.Reference, "4.2.2", message);
            return false;
        }
    }

    /// <summary>Tells whether a line has no spaces a value object left out; the case of its letters is not looked at, as the banks do not (4.2.2).</summary>
    private static bool IsAsWritten(string value, string line) => value.Length == line.Length;

    private static string? Optional(string line) => line.Length == 0 ? null : line;

    private static bool AreEmpty(ReadOnlySpan<string> lines) => !lines.ContainsAnyExcept(string.Empty);
}
