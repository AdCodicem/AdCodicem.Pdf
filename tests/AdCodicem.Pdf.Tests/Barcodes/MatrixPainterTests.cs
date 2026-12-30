using System.Buffers;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The modules of a matrix code are painted as they are, in one path and one fill, narrowed along their edges alone.</summary>
public class MatrixPainterTests
{
    /// <summary>Matrices of up to 70 columns, more than a word, mostly dark or mostly light.</summary>
    private static Gen<ModuleMatrix> Matrices =>
        from rows in Gen.Choose(1, 8)
        from columns in Gen.Elements(1, 2, 7, 63, 64, 65, 70)
        from share in Gen.Elements(20, 50, 80)
        from modules in Gen.Choose(0, 99).Select(value => value < share).ArrayOf(rows * columns)
        select Matrix(rows, columns, (row, column) => modules[(row * columns) + column]);

    [Fact]
    public void Runs_repeated_from_a_row_to_the_next_are_one_rectangle()
    {
        var modules = Matrix(
            "##.#",
            "##.#",
            "##..",
            "#.##");

        Lines(modules, quietZone: 4, rowHeight: 1, MatrixBarcodeStyle.Default).Should().Equal(
            "q",
            "2 0 0 2 10 20 cm",
            "0 g",
            "4 5 2 3 re",
            "7 6 1 2 re",
            "4 4 1 1 re",
            "6 4 2 1 re",
            "f",
            "Q");
    }

    [Fact]
    public void What_is_missing_is_refused_by_its_name_before_anything_is_drawn()
    {
        GeneratedText.Content(page =>
        {
            Refuses("code", () => page.DrawBarcode((MatrixBarcode)null!, 0, 0, 80));
            Refuses("code", () => page.DrawBarcode((MatrixBarcode)null!, 0, 0, 80, style => style.NarrowBars(0.1)));
            Refuses("style", () => page.DrawBarcode((MatrixBarcode)null!, 0, 0, 80, (Action<MatrixBarcodeStyleBuilder>)null!));
            Refuses("canvas", () => ((IPdfCanvas)null!).DrawBarcode((MatrixBarcode)null!, 0, 0, 80));
        }).Should().BeEmpty();

        static void Refuses(string name, Action draw) => draw.Should().Throw<ArgumentNullException>().WithParameterName(name);
    }

    [Fact]
    public void A_background_covers_the_quiet_zone_under_the_same_scale()
    {
        var style = MatrixBarcodeStyle.CreateBuilder().OnBackground(PdfColor.White).Colored(new PdfRgbColor(0, 0, 1)).Build();

        Lines(Matrix("#.", ".#"), quietZone: 1, rowHeight: 3, style)[2..].Should().Equal("1 g", "0 0 4 8 re", "f", "0 0 1 rg", "1 4 1 3 re", "2 1 1 3 re", "f", "Q");
        Lines(Matrix("#"), quietZone: 1, rowHeight: 1, style.ToBuilder().WithoutBackground().Build())[2..].Should().Equal("0 0 1 rg", "1 1 1 1 re", "f", "Q");
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(3, 0)]
    [InlineData(1, 0.5)]
    [InlineData(3, 0.5)]
    public void The_rectangles_cover_what_is_dark_a_margin_within_its_edges_once_and_nothing_else(int rowHeight, double narrowing)
    {
        Prop.ForAll(Matrices.Where(HasDark).ToArbitrary(), modules => Covers(modules, rowHeight, narrowing)).Check(PropertyTests.Settings.WithMaxTest(60));
    }

    [Fact]
    public void A_matrix_is_its_modules_whatever_its_buffer_held_past_them()
    {
        ReadOnlySpan<ulong> dirty = [0b1101, 0b0110, ulong.MaxValue];
        var modules = new ModuleMatrix(2, 2, dirty);
        var same = Matrix("#.", ".#");

        modules.Should().Be(same);
        modules.GetHashCode().Should().Be(same.GetHashCode());
        modules.Equals((object)"#").Should().BeFalse();
        modules.Should().NotBe(Matrix("#.", "##")).And.NotBe(Matrix("#.")).And.NotBe(Matrix("#", "."));
        modules.IsDark(0, 0).Should().BeTrue();
        modules.IsDark(0, 1).Should().BeFalse();
        (modules.IsDark(-1, 0) || modules.IsDark(0, -1) || modules.IsDark(2, 0) || modules.IsDark(0, 2)).Should().BeFalse("the quiet zone is light");
        Matrix("#.").Should().NotBe(Matrix("#", "."));
        modules.Equals(null).Should().BeFalse();
    }

    private static bool HasDark(ModuleMatrix modules) =>
        Enumerable.Range(0, modules.Rows).Any(row => modules.TryNextRun(row, row, 0, out _, out _));

    /// <summary>
    /// Compares, at the middle of each quarter of a module, how many rectangles cover it with whether every module a margin around it is dark: once
    /// or never, as a union would not tell an overlap.
    /// </summary>
    private static bool Covers(ModuleMatrix modules, int rowHeight, double narrowing)
    {
        const int Quarters = 4;
        var margin = narrowing / 2;
        var height = modules.Rows * rowHeight;
        var covered = new int[height * Quarters, modules.Columns * Quarters];

        foreach (var line in Lines(modules, 0, rowHeight, MatrixBarcodeStyle.CreateBuilder().NarrowBars(narrowing).Build()).Where(line => line.EndsWith("re", StringComparison.Ordinal)))
        {
            var edges = line.Split(' ')[..4].Select(edge => (int)(double.Parse(edge, CultureInfo.InvariantCulture) * Quarters)).ToArray();

            for (var y = edges[1]; y < edges[1] + edges[3]; y++)
            {
                for (var x = edges[0]; x < edges[0] + edges[2]; x++)
                {
                    covered[y, x]++;
                }
            }
        }

        for (var y = 0; y < height * Quarters; y++)
        {
            for (var x = 0; x < modules.Columns * Quarters; x++)
            {
                var (across, up) = ((x + 0.5) / Quarters, (y + 0.5) / Quarters);
                var dark = true;

                foreach (var (right, above) in new[] { (-margin, -margin), (-margin, margin), (margin, -margin), (margin, margin) })
                {
                    dark &= modules.IsDark((int)Math.Floor((height - up - above) / rowHeight), (int)Math.Floor(across + right));
                }

                if (covered[y, x] != (dark ? 1 : 0))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static ModuleMatrix Matrix(params string[] rows) => Matrix(rows.Length, rows[0].Length, (row, column) => rows[row][column] == '#');

    private static ModuleMatrix Matrix(int rows, int columns, Func<int, int, bool> isDark)
    {
        var stride = ModuleMatrix.WordsPerRow(columns);
        var words = new ulong[rows * stride];

        for (var place = 0; place < rows * columns; place++)
        {
            var (row, column) = Math.DivRem(place, columns);
            words[(row * stride) + (column / 64)] |= isDark(row, column) ? 1UL << (column % 64) : 0;
        }

        return new(rows, columns, words);
    }

    private static string[] Lines(ModuleMatrix modules, int quietZone, int rowHeight, MatrixBarcodeStyle style)
    {
        var output = new ArrayBufferWriter<byte>();
        MatrixPainter.Draw(new PdfContentWriter(output), modules, quietZone, rowHeight, 10, 20, 2, style);
        return Encoding.ASCII.GetString(output.WrittenSpan).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
