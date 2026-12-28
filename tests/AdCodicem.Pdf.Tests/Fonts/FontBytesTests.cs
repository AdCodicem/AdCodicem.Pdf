using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>Numbers read where a font says, which may be anywhere.</summary>
public class FontBytesTests
{
    [Theory]
    [InlineData(-1, 0, 0, 0u)]
    [InlineData(0, 0x8102, 0x810203, 0x81020304u)]
    [InlineData(1, 0x0203, 0x020304, 0u)]
    [InlineData(2, 0x0304, 0, 0u)]
    [InlineData(3, 0, 0, 0u)]
    [InlineData(4, 0, 0, 0u)]
    [InlineData(long.MaxValue, 0, 0, 0u)]
    public void A_number_the_table_does_not_hold_whole_reads_as_0(long offset, int two, int three, uint four)
    {
        ReadOnlySpan<byte> table = [0x81, 2, 3, 4];

        (table.UInt16At(offset), table.UInt24At(offset), table.UInt32At(offset)).Should().Be((two, three, four));
        table.Int16At(offset).Should().Be((short)two);
    }
}
