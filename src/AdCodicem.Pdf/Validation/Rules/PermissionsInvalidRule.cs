using System.Globalization;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SecurityPermissionsInvalid"/>: the standard security handler's <c>/P</c> sets its
/// reserved bits as Table 22 of ISO 32000-1 writes them.
/// </summary>
/// <remarks>
/// <para>
/// <c>/P</c> is "an unsigned 32-bit quantity" (7.6.3.2), which files write as a signed integer, <c>-4</c>, or as an
/// unsigned one, <c>4294967292</c>: either is read by its low 32 bits, and an integer that neither form holds — below
/// -2,147,483,648 or above 4,294,967,295 — is reported. Of its bits, numbered from 1, the low-order one, Table 22 says
/// bits 1 and 2 are reserved and must be 0, bits 7 and 8 reserved and must be 1, and bits 13 to 32 reserved and must be 1:
/// judged as written, for every revision. A writer of 16-bit integers, which leaves bits 17 to 32 clear, breaks it.
/// </para>
/// <para>
/// A reader reads the permissions the other bits give all the same, and the document is decrypted with the value as
/// written, which enters the key the standard security handler computes (Algorithm 2): a warning (ADR 45). Another
/// handler's permissions are not in a <c>/P</c> (<see cref="PdfValidationRuleId.SecurityHandlerUnknown"/>); a <c>/P</c>
/// absent, or not an integer, is the Arlington model's (<c>object.key-missing</c>, <c>object.value-type-wrong</c>).
/// </para>
/// </remarks>
internal sealed class PermissionsInvalidRule : IValidationRule
{
    /// <summary>Bits 1 and 2, which must be 0.</summary>
    private const uint MustBeClear = 0x3;

    /// <summary>Bits 7 and 8, which must be 1.</summary>
    private const uint SevenAndEight = 0xC0;

    /// <summary>Bits 13 to 32, which must be 1.</summary>
    private const uint ThirteenOn = 0xFFFFF000;

    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SecurityPermissionsInvalid;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        if (EncryptionDictionary.Find(context) is not { IsStandard: true } encryption || encryption.Integer(EncryptionDictionary.P) is not { } written)
        {
            return;
        }

        string fault;

        if (written is < int.MinValue or > uint.MaxValue)
        {
            fault = ", which no 32-bit quantity holds (7.6.3.2)";
        }
        else
        {
            var bits = unchecked((uint)written);
            var faults = new List<string>(3);

            if ((bits & MustBeClear) != 0)
            {
                faults.Add("sets bit 1 or 2, reserved as 0");
            }

            if ((bits & SevenAndEight) != SevenAndEight)
            {
                faults.Add("clears bit 7 or 8, reserved as 1");
            }

            if ((bits & ThirteenOn) != ThirteenOn)
            {
                faults.Add("clears some of bits 13 to 32, reserved as 1");
            }

            if (faults.Count == 0)
            {
                return;
            }

            fault = ": it " + string.Join(", and ", faults) + " (Table 22)";
        }

        context.Report(
            this,
            encryption.Location,
            string.Create(CultureInfo.InvariantCulture, $"{encryption.Subject} gives /P {written}{fault}."),
            "Write /P with its reserved bits as Table 22 gives them, which only its writer can: the document's key is computed with it.");
    }
}
