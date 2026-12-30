using System.Runtime.CompilerServices;
using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Draws the slip of a Swiss QR-bill on what a canvas draws on: a page, a form or a stamp.</summary>
public static class SwissQrBillCanvasExtensions
{
    /// <summary>
    /// Draws the slip of a bill: its receipt, and on the right its payment part with the code, 210 by 105 millimeters together. The room it takes is
    /// for the slip alone: the guidelines have nothing printed on it or behind it.
    /// </summary>
    /// <param name="canvas">The page, the form or the stamp.</param>
    /// <param name="bill">The bill.</param>
    /// <param name="language">The language of the headings: the guidelines ask for that of the rest of the invoice.</param>
    /// <param name="layout">Where the slip lies, and what separates it; <see cref="SwissQrBillLayout.Default"/> when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/> or <paramref name="bill"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="language"/> is not one of <see cref="SwissQrLanguage"/>'s.</exception>
    /// <exception cref="ArgumentException">
    /// The texts of <paramref name="bill"/> do not fit at the smallest size the guidelines permit, or hold a character no font given has. Nothing is
    /// drawn where they do not fit.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The canvas has no Liberation Sans, Arial, Helvetica or Frutiger in both a regular and a bold face; or it is finished, or its content was left in a
    /// path or a text object.
    /// </exception>
    /// <exception cref="IOException">The file of a registered font can no longer be read.</exception>
    [OverloadResolutionPriority(1)]
    public static void DrawSwissQrBill(this IPdfCanvas canvas, SwissQrBill bill, SwissQrLanguage language, SwissQrBillLayout? layout = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(bill);
        var code = QrCode.Create(Encoding.UTF8.GetBytes(bill.Payload), new QrCodeOptions { InBytesAlone = true });
        SwissQrSlip.Draw(canvas, bill, language, layout ?? SwissQrBillLayout.Default, code.Modules);
    }

    /// <summary>Draws the slip of a bill as <see cref="DrawSwissQrBill(IPdfCanvas, SwissQrBill, SwissQrLanguage, SwissQrBillLayout?)"/> does.</summary>
    /// <param name="canvas">The page, the form or the stamp.</param>
    /// <param name="bill">The bill.</param>
    /// <param name="language">The language of the headings.</param>
    /// <param name="layout">Sets where the slip lies, and what separates it, from <see cref="SwissQrBillLayout.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/>, <paramref name="bill"/> or <paramref name="layout"/> is null.</exception>
    public static void DrawSwissQrBill(this IPdfCanvas canvas, SwissQrBill bill, SwissQrLanguage language, Action<SwissQrBillLayoutBuilder> layout) =>
        canvas.DrawSwissQrBill(bill, language, SwissQrBillLayoutBuilder.Apply(layout));
}
