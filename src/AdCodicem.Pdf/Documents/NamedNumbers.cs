using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The object numbers a file names, as <see cref="ReferencedNumbers.Scan"/> found them: what new objects are numbered from,
/// and the numbers they skip (#654, #662, #667).
/// </summary>
/// <param name="Highest">The highest number counted: new numbers start above it.</param>
/// <param name="LeftOut">
/// The numbers named past the window, each once, ascending, up to <see cref="int.MaxValue"/>: every one the file names up to
/// the last of them; null for none.
/// </param>
/// <param name="SkipFrom">
/// Where the numbers left out stop being kept one by one, one above the last of <paramref name="LeftOut"/>, past
/// <see cref="ReferencedNumbers.Scan"/>'s bound on them; <see cref="long.MaxValue"/> when every one is kept.
/// </param>
/// <param name="SkipTo">The highest number named past the window, which the numbers from <paramref name="SkipFrom"/> skip to.</param>
/// <param name="CutBy">
/// The reader's guard when <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> cut a read of the scan, which then
/// could not see what the objects read as null name; null otherwise.
/// </param>
internal readonly record struct NamedNumbers(
    long Highest, int[]? LeftOut = null, long SkipFrom = long.MaxValue, long SkipTo = 0, PdfLimitGuard? CutBy = null)
{
    /// <summary>
    /// Gives the number to give for <paramref name="candidate"/>, the next one up: past each number left out it reaches, so
    /// that no number the file names is given — one by one among those kept, and to above the highest left out past them.
    /// </summary>
    /// <remarks>
    /// The numbers left out are searched once by halving, then walked one by one while they follow one another; each step
    /// passes a number given never again, as the candidates rise.
    /// </remarks>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> cut a read of the scan (<see cref="CutBy"/>): a number an
    /// object read as null names might be given, whatever <see cref="PdfReaderOptions.ThrowOnLimit"/> says.
    /// </exception>
    public long Next(long candidate)
    {
        if (CutBy is not null)
        {
            throw CutBy.Refusal(
                PdfLimit.ObjectStreamDecodes,
                "The scan for the object numbers the file names decoded again the object streams the reader let go as much as the bound allows: the objects a stream it did not decode again holds read as null, so that a number they name could be given to a new object, which their reference would then read.");
        }

        if (LeftOut is { } numbers && candidate <= int.MaxValue)
        {
            var at = Array.BinarySearch(numbers, (int)candidate);

            while (at >= 0 && at < numbers.Length && numbers[at] == candidate)
            {
                at++;
                candidate++;
            }
        }

        return candidate >= SkipFrom && candidate <= SkipTo ? SkipTo + 1L : candidate;
    }
}
