using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The arithmetic the matrix codes share, worked out again another way.</summary>
public class BarcodeEncodingTests
{
    [Theory]
    [InlineData(false, 0b1_0001_1101, 0)]
    [InlineData(true, 0b1_0010_1101, 1)]
    public void The_tables_of_a_field_are_its_powers_and_their_logarithms(bool dataMatrix, int polynomial, int firstRoot)
    {
        var field = dataMatrix ? GaloisField.DataMatrix : GaloisField.QrCode;
        var power = 1;

        field.FirstRoot.Should().Be(firstRoot);
        field.Powers.Length.Should().Be(255);
        field.Logarithms.Length.Should().Be(256);

        for (var exponent = 0; exponent < 255; exponent++)
        {
            field.Powers[exponent].Should().Be((byte)power);
            field.Logarithms[power].Should().Be((byte)exponent);
            power = (power << 1) ^ (power >= 128 ? polynomial : 0);
        }
    }

    /// <summary>The worked example of Thonky's tutorial (thonky.com/qr-code-tutorial/error-correction-coding, read on 2026-12-30): HELLO WORLD at 1-M.</summary>
    [Fact]
    public void A_block_is_corrected_as_published()
    {
        // What the buffers held before counts for nothing.
        byte[] generator = [.. Enumerable.Repeat((byte)0xA5, 10)];
        byte[] correction = [.. generator];

        ReedSolomon.Generator(GaloisField.QrCode, generator);
        ReedSolomon.Correct(GaloisField.QrCode, generator, [32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236, 17, 236, 17], correction);

        generator.Should().Equal(251, 67, 46, 61, 118, 70, 64, 94, 32, 45);
        correction.Should().Equal(196, 35, 39, 119, 235, 215, 231, 226, 93, 23);
    }

    /// <summary>The example of Wikipedia's article on Data Matrix (en.wikipedia.org/wiki/Data_Matrix, read on 2026-12-30): "Wikipedia" at 16 by 16.</summary>
    [Fact]
    public void A_block_of_data_matrix_is_corrected_as_published()
    {
        byte[] generator = [.. Enumerable.Repeat((byte)0xA5, 12)];
        byte[] correction = [.. generator];

        ReedSolomon.Generator(GaloisField.DataMatrix, generator);
        ReedSolomon.Correct(GaloisField.DataMatrix, generator, [88, 106, 108, 106, 113, 102, 101, 106, 98, 129, 251, 147], correction);

        correction.Should().Equal(104, 216, 88, 39, 233, 202, 71, 217, 26, 92, 25, 232);
    }
}
