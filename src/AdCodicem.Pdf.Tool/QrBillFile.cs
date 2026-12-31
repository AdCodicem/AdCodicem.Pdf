using System.Text.Json;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// The bill <c>adpdf qrbill BILL.json</c> reads, as <c>adpdf-qrbill-bill-1.json</c> describes it. A member left out is left blank; one the schema does
/// not name, or of another kind of JSON value, is refused. A value the guidelines refuse, or lack, is a fault, given with all the others.
/// </summary>
internal sealed class QrBillFile
{
    /// <summary>The schema a bill follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-qrbill-bill-1.json";

    private const string SchemaName = "adpdf-qrbill-bill-1.json";

    // The section that says how the account, the reference, the currency and a country are written.
    private const string DataElements = "4.2.2";

    // Stand for what cannot be read, so that the rest is checked all the same: the guidelines' examples.
    private const string SomeAccount = "CH5204835012345671000";
    private const string SomeQrReference = "210000000003139471430009017";

    /// <summary>The members that could not be read, each with a value that stands for it.</summary>
    private readonly SortedDictionary<SwissQrBillField, QrBillFault> _unread = [];

    private string _account = string.Empty;
    private Party _creditor = Party.Blank;
    private Party? _debtor;
    private decimal? _amount;
    private string _currency = "CHF";
    private string? _reference;
    private string? _message;
    private string? _billingInformation;
    private IReadOnlyList<string> _alternativeSchemes = [];

    private QrBillFile()
    {
    }

    /// <summary>Reads the bill at <paramref name="path"/>.</summary>
    /// <exception cref="ToolInputException">The file cannot be read, or is longer than <see cref="PlanFile.MaxLength"/>.</exception>
    /// <exception cref="ToolUsageException">The file is not JSON, holds a string that is no text, or does not follow its schema.</exception>
    public static QrBillReading Read(string path) => PlanFile.Read(path, SchemaName, static (reader, root, _) => Of(reader, root).Check(), "bill");

    /// <summary>Gives the member that holds <paramref name="field"/>, as a path.</summary>
    internal static string MemberOf(SwissQrBillField field) => field switch
    {
        SwissQrBillField.Payload => "the bill",
        SwissQrBillField.Account => "account",
        SwissQrBillField.Creditor => "creditor",
        SwissQrBillField.CreditorName => "creditor.name",
        SwissQrBillField.CreditorStreet => "creditor.street",
        SwissQrBillField.CreditorBuildingNumber => "creditor.buildingNumber",
        SwissQrBillField.CreditorPostalCode => "creditor.postalCode",
        SwissQrBillField.CreditorTown => "creditor.town",
        SwissQrBillField.CreditorCountry => "creditor.country",
        SwissQrBillField.UltimateCreditor => "ultimateCreditor",
        SwissQrBillField.Amount => "amount",
        SwissQrBillField.Currency => "currency",
        SwissQrBillField.Debtor => "debtor",
        SwissQrBillField.DebtorName => "debtor.name",
        SwissQrBillField.DebtorStreet => "debtor.street",
        SwissQrBillField.DebtorBuildingNumber => "debtor.buildingNumber",
        SwissQrBillField.DebtorPostalCode => "debtor.postalCode",
        SwissQrBillField.DebtorTown => "debtor.town",
        SwissQrBillField.DebtorCountry => "debtor.country",
        SwissQrBillField.Reference => "reference",
        SwissQrBillField.Message => "message",
        SwissQrBillField.BillingInformation => "billingInformation",
        SwissQrBillField.AlternativeSchemes => "alternativeSchemes",
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    private static QrBillFile Of(PlanReader reader, JsonElement root)
    {
        const string Where = "the bill";
        reader.Expect(root, JsonValueKind.Object, Where);
        var bill = new QrBillFile();

        foreach (var member in root.EnumerateObject())
        {
            var (name, value) = (member.Name, member.Value);

            switch (name)
            {
                case "$schema":
                    if (reader.String(value, name) != SchemaUri)
                    {
                        throw reader.Invalid(name, $"names another schema than {SchemaUri}.");
                    }

                    break;
                case "account":
                    bill._account = reader.String(value, name);
                    break;
                case "creditor":
                    bill._creditor = Party.Of(reader, value, name);
                    break;
                case "debtor":
                    bill._debtor = Party.Of(reader, value, name);
                    break;
                case "amount":
                    bill._amount = reader.Money(value, name);
                    break;
                case "currency":
                    bill._currency = reader.String(value, name);
                    break;
                case "reference":
                    bill._reference = reader.String(value, name);
                    break;
                case "message":
                    bill._message = reader.String(value, name);
                    break;
                case "billingInformation":
                    bill._billingInformation = reader.String(value, name);
                    break;
                case "alternativeSchemes":
                    bill._alternativeSchemes = reader.Items(value, name, reader.String);
                    break;
                default:
                    throw reader.Unknown(name, Where);
            }
        }

        return bill;
    }

    private QrBillReading Check()
    {
        var reference = ReferenceOf();
        var builder = SwissQrBill.CreateBuilder().PaidTo(Account(), PartyOf(_creditor, SwissQrBillField.CreditorCountry));
        builder = _currency switch
        {
            "CHF" => builder.InFrancs(),
            "EUR" => builder.InEuros(),
            _ => Unread(SwissQrBillField.Currency, "The currency is neither CHF nor EUR.", builder.InFrancs()),
        };

        if (_debtor is not null)
        {
            builder.OwedBy(PartyOf(_debtor, SwissQrBillField.DebtorCountry));
        }

        if (_amount is { } amount)
        {
            builder.Amount(amount);
        }

        if (reference is { } given)
        {
            builder.Reference(given);
        }

        if (_message is not null)
        {
            builder.Message(_message);
        }

        if (_billingInformation is not null)
        {
            builder.BillingInformation(_billingInformation);
        }

        foreach (var scheme in _alternativeSchemes)
        {
            builder.AlternativeScheme(scheme);
        }

        return builder.Check() switch
        {
            SwissQrBill bill when _unread.Count == 0 => bill,
            SwissQrBill => new QrBillFaults([.. _unread.Values]),
            SwissQrBillFaults faults => new QrBillFaults(
            [
                .. _unread.Select(unread => (Field: unread.Key, Fault: unread.Value))
                    .Concat(faults.Items.Where(IsTheBills).Select(fault => (fault.Field, Fault: new QrBillFault(MemberOf(fault.Field), fault.Message, fault.Section))))
                    .OrderBy(fault => fault.Field)
                    .Select(fault => fault.Fault),
            ]),
            SwissQrBillWithFaults or null => throw new System.Diagnostics.UnreachableException(),
        };
    }

    /// <summary>Gives the reference: one that starts with a letter is a creditor reference, any other a QR reference.</summary>
    private SwissQrBillReference? ReferenceOf()
    {
        if (_reference is null)
        {
            return null;
        }

        ValidationResult validation;

        if (_reference.AsSpan().TrimStart() is [var first, ..] && char.IsAsciiLetter(first))
        {
            return CreditorReference.TryCreate(_reference, out var creditorReference, out validation)
                ? creditorReference
                : Unread<SwissQrBillReference?>(SwissQrBillField.Reference, validation.ErrorMessage, null);
        }

        // A QR reference stands for one that cannot be read, since its kind may be wrong for the account as well. A creditor reference is
        // wrong where none is, with a QR-IBAN, and none stands for it.
        return SwissQrReference.TryCreate(_reference, out var qrReference, out validation)
            ? qrReference
            : Unread<SwissQrBillReference?>(SwissQrBillField.Reference, validation.ErrorMessage, string.IsNullOrWhiteSpace(_reference) ? null : SwissQrReference.Create(SomeQrReference));
    }

    private Iban Account() => Iban.TryCreate(_account, out var account, out var validation)
        ? account
        : Unread(SwissQrBillField.Account, validation.ErrorMessage, Iban.Create(SomeAccount));

    /// <summary>
    /// Whether <paramref name="fault"/> is the bill's own: what is said of the reference is said of it with the account, so it is not where
    /// another account, one paid in either currency, stands for the bill's.
    /// </summary>
    private bool IsTheBills(SwissQrBillFault fault) =>
        !_unread.ContainsKey(SwissQrBillField.Account) || fault.Field != SwissQrBillField.Reference;

    private SwissQrParty PartyOf(Party party, SwissQrBillField country) => new(
        party.Name,
        party.PostalCode,
        party.Town,
        CountryCode.TryCreate(party.Country, out var read) ? read : Unread(country, "The country is not two letters, such as CH.", CountryCode.Switzerland),
        party.Street,
        party.BuildingNumber);

    /// <summary>Says that a member cannot be read, and gives what stands for it.</summary>
    private T Unread<T>(SwissQrBillField field, string? message, T standIn)
    {
        _unread.Add(field, new QrBillFault(MemberOf(field), message ?? "The value is refused.", DataElements));
        return standIn;
    }

    /// <summary>A name and an address, as they are written.</summary>
    private sealed record Party(string Name, string? Street, string? BuildingNumber, string PostalCode, string Town, string Country)
    {
        public static Party Blank { get; } = new(string.Empty, null, null, string.Empty, string.Empty, string.Empty);

        public static Party Of(PlanReader reader, JsonElement value, string where)
        {
            reader.Expect(value, JsonValueKind.Object, where);
            var party = Blank;

            foreach (var member in value.EnumerateObject())
            {
                var name = $"{where}.{member.Name}";

                party = member.Name switch
                {
                    "name" => party with { Name = reader.String(member.Value, name) },
                    "street" => party with { Street = reader.String(member.Value, name) },
                    "buildingNumber" => party with { BuildingNumber = reader.String(member.Value, name) },
                    "postalCode" => party with { PostalCode = reader.String(member.Value, name) },
                    "town" => party with { Town = reader.String(member.Value, name) },
                    "country" => party with { Country = reader.String(member.Value, name) },
                    _ => throw reader.Unknown(member.Name, where),
                };
            }

            return party;
        }
    }
}
