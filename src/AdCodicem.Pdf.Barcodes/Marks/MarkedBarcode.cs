using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>What the marks' builders draw a code with: the code from the corner of its place, on white unless its style says otherwise.</summary>
internal static class MarkedBarcode
{
    /// <summary>Gives what draws a matrix code at a width, once the width is known to be one.</summary>
    public static Action<IPdfCanvas> Drawing(MatrixBarcode code, double width, MatrixBarcodeStyle style)
    {
        ArgumentNullException.ThrowIfNull(code);
        _ = Measures.Module(width, code.WidthInModules, nameof(width));
        var marked = OnReceivedPage(style);
        return canvas => canvas.DrawBarcode(code, 0, 0, width, marked);
    }

    /// <summary>Gives what draws a linear code at a size, once the size is known to be one.</summary>
    public static Action<IPdfCanvas> Drawing(LinearBarcode code, double width, double height, LinearBarcodeStyle style)
    {
        ArgumentNullException.ThrowIfNull(code);
        _ = Measures.Module(code, width, nameof(width));
        _ = Measures.Size(height, nameof(height));
        var marked = OnReceivedPage(style);
        return canvas => canvas.DrawBarcode(code, 0, 0, width, height, marked);
    }

    /// <summary>Gives what draws the matrix code each page gives, as large as its place holds and in the middle of it.</summary>
    public static Action<IPdfCanvas, TPage> Drawing<TPage>(Func<TPage, MatrixBarcode> code, double width, double height, MatrixBarcodeStyle style)
    {
        ArgumentNullException.ThrowIfNull(code);
        _ = Measures.Size(width, nameof(width));
        _ = Measures.Size(height, nameof(height));
        var marked = OnReceivedPage(style);

        return (canvas, page) =>
        {
            var drawn = code(page) ?? throw NoCode();
            var scale = double.Min(1, height / drawn.HeightForWidth(width));
            canvas.DrawBarcode(drawn, width * (1 - scale) / 2, (height - (drawn.HeightForWidth(width) * scale)) / 2, width * scale, marked);
        };
    }

    /// <summary>Gives what draws the linear code each page gives, over the whole of its place.</summary>
    public static Action<IPdfCanvas, TPage> Drawing<TPage>(Func<TPage, LinearBarcode> code, double width, double height, LinearBarcodeStyle style)
    {
        ArgumentNullException.ThrowIfNull(code);
        _ = Measures.Size(width, nameof(width));
        _ = Measures.Size(height, nameof(height));
        var marked = OnReceivedPage(style);
        return (canvas, page) => canvas.DrawBarcode(code(page) ?? throw NoCode(), 0, 0, width, height, marked);
    }

    private static InvalidOperationException NoCode() => new("A page was given no code: each page of the mark takes one.");

    private static MatrixBarcodeStyle OnReceivedPage(MatrixBarcodeStyle style) => style with { Background = style.Background.OnReceivedPage };

    private static LinearBarcodeStyle OnReceivedPage(LinearBarcodeStyle style) => style with { Background = style.Background.OnReceivedPage };
}
