using System.Text;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Thrown where a <see cref="SwissQrBill"/> is asked for and what was given is none. Its message has every fault.</summary>
/// <remarks><see cref="SwissQrBillBuilder.Check"/> and <see cref="SwissQrBill.CheckPayload"/> give the same faults without an exception.</remarks>
public sealed class SwissQrBillException : PdfException
{
    internal SwissQrBillException(SwissQrBillFaults faults)
        : base(Describe(faults)) => Faults = faults;

    /// <summary>Gets the faults.</summary>
    public SwissQrBillFaults Faults { get; }

    private static string Describe(SwissQrBillFaults faults)
    {
        var message = new StringBuilder("This is not a Swiss QR-bill.");

        foreach (var fault in faults.Items)
        {
            message.Append(' ').Append(fault.Field).Append(": ").Append(fault.Message);
        }

        return message.ToString();
    }
}
