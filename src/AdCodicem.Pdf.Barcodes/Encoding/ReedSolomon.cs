namespace AdCodicem.Pdf.Barcodes;

/// <summary>Works out the codewords that let a reader correct others: the remainder of a division of polynomials over a field.</summary>
internal static class ReedSolomon
{
    /// <summary>Works out the divisor: the product of x - 2ⁿ for as many n, from <see cref="GaloisField.FirstRoot"/>, as a block has codewords of correction.</summary>
    /// <param name="field">The field.</param>
    /// <param name="generator">
    /// Where the logarithms of its coefficients are written, from the second highest degree, the highest being 1. None is 0, which has no logarithm:
    /// the polynomial is itself a word of the code, whose words differ in more places than it has other coefficients.
    /// </param>
    public static void Generator(GaloisField field, Span<byte> generator)
    {
        generator.Clear();

        for (var degree = 0; degree < generator.Length; degree++)
        {
            var root = field.FirstRoot + degree;

            for (var place = degree; place > 0; place--)
            {
                generator[place] ^= field.Product((byte)root, field.Logarithms[generator[place - 1]]);
            }

            generator[0] ^= field.Powers[root];
        }

        foreach (ref var coefficient in generator)
        {
            coefficient = field.Logarithms[coefficient];
        }
    }

    /// <summary>Works out the correction of a block.</summary>
    /// <param name="field">The field.</param>
    /// <param name="generator">What <see cref="Generator"/> wrote.</param>
    /// <param name="data">The codewords of the block.</param>
    /// <param name="correction">Where its correction is written, as long as <paramref name="generator"/>.</param>
    public static void Correct(GaloisField field, ReadOnlySpan<byte> generator, ReadOnlySpan<byte> data, Span<byte> correction)
    {
        correction.Clear();

        foreach (var codeword in data)
        {
            var factor = (byte)(codeword ^ correction[0]);
            correction[1..].CopyTo(correction);
            correction[^1] = 0;

            if (factor == 0)
            {
                continue;
            }

            var logarithm = field.Logarithms[factor];

            for (var place = 0; place < correction.Length; place++)
            {
                correction[place] ^= field.Product(generator[place], logarithm);
            }
        }
    }
}
