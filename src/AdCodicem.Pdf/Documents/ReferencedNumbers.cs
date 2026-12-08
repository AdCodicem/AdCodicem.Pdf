using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The highest object number a file names anywhere: what a new object is numbered above, so that no reference the file
/// already holds — one that dangles, naming an object the file lacks — resolves to it (#654).
/// </summary>
/// <remarks>
/// <para>
/// The file names a number by defining it — an entry of the index, free ones included —, by a trailer — a reference it holds
/// but where an offset belongs, <c>/Prev</c> and <c>/XRefStm</c>, in a trailer or a cross-reference stream's dictionary, or
/// its <c>/Size</c>, one above the numbers it claims —, by a compressed entry's object stream, or by a reference inside an
/// object the index defines, compressed ones included. qpdf's <c>fixDanglingReferences</c> takes the same view: a reference to a number the file lacks reads as
/// null, and stays so only while nothing takes its number.
/// </para>
/// <para>
/// Every object the index places is read once, through the reader as any read is — its cache bounded, its guards and
/// depth bounds in force, a damaged object read as far as the reader reads it, with the diagnostics it gives —, and let
/// go once its values are walked: what the scan keeps is the highest number and one pooled array of the containers still to
/// walk in the object being read, which holds at most as many as that object holds, reused from one object to the next
/// and returned to the pool at the end. The reader keeps what any read of an object keeps — its cache, bounded, and the
/// generation each object carries, which the index bounds. References are not followed: a value read from a file nests no reference inside itself, and the walk ends
/// with the object's values. The scan is one of the reader's walks, so that the object streams it decodes again count
/// against <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which the objects a stream holds read as null
/// for it. What such an object names the scan cannot see, though a save refuses at the same cut and an update keeps the
/// bytes a laxer reader resolves: a scan so cut gives no number (<see cref="NamedNumbers.CutBy"/>), whatever
/// <see cref="PdfReaderOptions.ThrowOnLimit"/> says, as a save refuses (#667). What another guard cuts from an object every
/// read of the document cuts alike.
/// </para>
/// <para>
/// A number the file names past a window above the highest number its index defines (<see cref="Ceiling"/>) does not raise
/// where new numbers start: it is left out, and reported once (<see cref="PdfDiagnosticCodes.ObjectNumberPastIndex"/>), so
/// that a damaged or hostile file — a trailer's <c>/Size 2147483647</c>, a stray <c>2147483647 0 R</c> — leaves numbers to
/// give (#662). It is not forgotten: new numbers skip each number left out (<see cref="NamedNumbers.Next"/>), so that no
/// number the file names is ever given, whatever the window, and the numbers between are given (#667). The numbers left out
/// are kept each once, 4 bytes each, up to <see cref="PdfReaderLimits.MaxIndexEntries"/> of them, the least; past it, new
/// numbers skip from above the last kept to above the highest left out, as they skipped every number left out before.
/// </para>
/// </remarks>
internal static class ReferencedNumbers
{
    /// <summary>The containers the walk's array has room for at first: a dictionary nests a few levels deep at most.</summary>
    private const int InitialRoom = 16;

    /// <summary>The numbers left out the scan's array has room for at first, grown when full.</summary>
    private const int InitialLeftOutRoom = 16;

    /// <summary>
    /// Gives the object numbers <paramref name="reader"/>'s file names — defined, named by a trailer or by a reference inside
    /// an object it defines —: the highest within the window <see cref="Ceiling"/> gives, 0 for none, the numbers past it,
    /// and whether the walk's guard cut a read (<see cref="NamedNumbers.CutBy"/>). The index is read as it stands: the caller
    /// settles it first.
    /// </summary>
    /// <param name="reader">
    /// The file's reader, whose monitor — a save's token, when a save scans; none for <see cref="PdfDocument.AddObject"/> — is
    /// checked before each object is read.
    /// </param>
    /// <param name="diagnostics">
    /// The document's record, which takes the report of a number left out (<see cref="PdfDiagnosticCodes.ObjectNumberPastIndex"/>)
    /// once the scan is whole.
    /// </param>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A read reached one of the reader's guards, and the document was opened to throw on one.
    /// </exception>
    public static NamedNumbers Scan(PdfFileReader reader, PdfDiagnostics diagnostics)
    {
        var index = reader.Index;
        long defined = 0;

        foreach (var number in index.Numbers)
        {
            defined = Math.Max(defined, number);
        }

        var limit = reader.Guard.Bound(PdfLimit.IndexEntries);
        var scan = new Count(defined, Ceiling(defined, limit, reader.Source.Length), limit);
        var pending = ArrayPool<PdfObject>.Shared.Rent(InitialRoom);
        var cuts = reader.WalkCuts;
        reader.BeginWalk("scan for the numbers the file names");

        try
        {
            Walk(reader.Trailer, owner: Count.Trailer, ref scan, ref pending);
            var sections = reader.Structure.Sections;

            for (var i = 0; i < sections.Count; i++)
            {
                if (sections[i].Trailer is { } trailer)
                {
                    Walk(trailer, owner: Count.Trailer, ref scan, ref pending);
                }
            }

            foreach (var number in index.Numbers)
            {
                if (index.TryGet(number, out var entry) && entry.Kind != XRefEntryKind.Free)
                {
                    // A compressed entry names the object stream that holds it, which a damaged index may not define.
                    if (entry.Kind == XRefEntryKind.Compressed)
                    {
                        scan.Add(entry.ObjectStreamNumber, Count.StreamOf(number));
                    }

                    reader.Monitor.Check();
                    Walk(reader.GetIndexedObject(number), owner: number, ref scan, ref pending);
                }
            }

            // An object the walk's guard read as null names numbers the scan did not see (#667).
            var named = scan.Result(reader.WalkCuts != cuts ? reader.Guard : null);

            // Reported once the scan is whole: a scan a guard or a token stopped, or the walks' guard cut, keeps nothing, and the
            // next one reports.
            if (scan.LeftOut && named.CutBy is null)
            {
                diagnostics.RecordWarning(PdfDiagnosticCodes.ObjectNumberPastIndex, scan.Message(limit, reader.Source.Length));
            }

            return named;
        }
        finally
        {
            reader.EndWalk();
            ArrayPool<PdfObject>.Shared.Return(pending, clearArray: true);
            scan.Release();
        }
    }

    /// <summary>
    /// The highest number the file may name and have it raise where new numbers start: the tighter of
    /// <paramref name="limit"/>, the document's <see cref="PdfReaderLimits.MaxIndexEntries"/>, above
    /// <paramref name="defined"/>, the highest number its index defines, and a third of <paramref name="length"/>, the file's.
    /// </summary>
    /// <remarks>
    /// An internal bound drawn from a guard, and no guard of its own (ADR 34): it bounds nothing read, and only chooses where
    /// new numbers start, each number left out past it being skipped when it comes (<see cref="NamedNumbers.Next"/>). A new
    /// number above it would be one the readers of the output refuse: our own, reopening the file under the same limits, once
    /// the index takes more numbers than <paramref name="limit"/>; and qpdf, which ignores an object number of a third of the
    /// output's length or more (<c>QPDF::Objects</c>, "impossibly large" ids: no object takes fewer than three bytes). An update
    /// only lengthens the file, by more than three bytes a new object, so a new number above one within a third of the input's
    /// length is still below a third of the output's (#662).
    /// </remarks>
    internal static long Ceiling(long defined, int limit, long length) => Math.Min(defined + limit, length / 3);

    /// <summary>
    /// Counts each number a reference inside <paramref name="value"/> names — and, of a trailer, its <c>/Size</c> less one —
    /// into <paramref name="scan"/>: its containers walked from an array, <paramref name="pending"/>, grown when full, never
    /// from the stack. The owner is the object <paramref name="value"/> is, or <see cref="Count.Trailer"/> for a trailer.
    /// </summary>
    private static void Walk(PdfObject value, int owner, ref Count scan, ref PdfObject[] pending)
    {
        var count = 0;

        // A trailer's /Prev and /XRefStm, and those of a cross-reference stream's dictionary — the section's trailer, walked
        // again as the object the index defines —, hold offsets. A reference there is a producer's offset written as a
        // reference, which the reader follows to an integer object's value; one that names a defined object is counted as
        // defined, and one that dangles is not counted: its number is a byte offset, which would raise where new numbers
        // start to that offset, or be reported as past the window, for what is a producer's quirk and no object. The gap
        // left — a new object taking its number would be read as the offset — is in the threat model.
        if ((owner == Count.Trailer ? value as PdfDictionary : CrossReferenceStreamDictionary(value)) is { } sectionTrailer)
        {
            foreach (var (key, entry) in sectionTrailer)
            {
                if (key != PdfName.Prev && key != PdfName.XRefStm)
                {
                    Push(entry, owner, ref scan, ref pending, ref count);
                }
            }
        }
        else
        {
            pending[count++] = value;
        }

        while (count > 0)
        {
            var item = pending[--count];
            pending[count] = null!;

            switch (item)
            {
                case PdfReference reference:
                    scan.Add(reference.Id.Number, owner);
                    break;
                case PdfArray array:
                    foreach (var element in array)
                    {
                        Push(element, owner, ref scan, ref pending, ref count);
                    }

                    break;
                case PdfDictionary dictionary:
                    foreach (var (_, entry) in dictionary)
                    {
                        Push(entry, owner, ref scan, ref pending, ref count);
                    }

                    break;
                case PdfStream stream:
                    Push(stream.Dictionary, owner, ref scan, ref pending, ref count);
                    break;
                default:
                    break;
            }
        }

        // A trailer's /Size claims the numbers below it: one past every object number leaves none to give. A size that is not
        // positive claims none, and less one would wrap past the least long.
        if (owner == Count.Trailer && value is PdfDictionary dictionaryValue && dictionaryValue[PdfName.Size] is PdfInteger { Value: > 0 } size)
        {
            scan.Add(size.Value - 1, Count.Size);
        }
    }

    /// <summary>Gives the dictionary of <paramref name="value"/> when it is a cross-reference stream, whose dictionary is its section's trailer; null otherwise.</summary>
    private static PdfDictionary? CrossReferenceStreamDictionary(PdfObject value) =>
        value is PdfStream stream && stream.Dictionary[PdfName.Type] is PdfName type && type == PdfName.XRef ? stream.Dictionary : null;

    /// <summary>
    /// Counts <paramref name="value"/> when it is a reference, and keeps it to walk when it is a container: a scalar holds no
    /// number.
    /// </summary>
    private static void Push(PdfObject value, int owner, ref Count scan, ref PdfObject[] pending, ref int count)
    {
        switch (value)
        {
            case PdfReference reference:
                scan.Add(reference.Id.Number, owner);
                return;
            case PdfArray or PdfDictionary or PdfStream:
                if (count == pending.Length)
                {
                    var larger = ArrayPool<PdfObject>.Shared.Rent(Math.Min(2 * pending.Length, Array.MaxLength));
                    pending.AsSpan(0, count).CopyTo(larger);
                    ArrayPool<PdfObject>.Shared.Return(pending, clearArray: true);
                    pending = larger;
                }

                pending[count++] = value;
                return;
            default:
                return;
        }
    }

    /// <summary>
    /// What the scan has counted: the highest number within its window, the numbers past it, and the least and the highest
    /// of those, with where the least was named.
    /// </summary>
    /// <param name="defined">The highest number the index defines, which counts whatever the window.</param>
    /// <param name="ceiling">The highest number that counts (<see cref="Ceiling"/>).</param>
    /// <param name="kept">
    /// How many numbers left out are kept one by one, the least: the document's <see cref="PdfReaderLimits.MaxIndexEntries"/>.
    /// An internal bound drawn from that guard, and no guard of its own (ADR 34): a valid file can name more numbers past the
    /// window, dangling references being valid, but reaching it refuses no read and serves no object wrongly — it bounds
    /// the memory kept, 4 bytes a number, and past it the numbers between the last kept and the highest left out are not
    /// given, which the report of <see cref="PdfDiagnosticCodes.ObjectNumberPastIndex"/> says, naming the property that
    /// lifts it.
    /// </param>
    private struct Count(long defined, long ceiling, int kept)
    {
        /// <summary>The owner of a value a trailer holds.</summary>
        public const int Trailer = -1;

        /// <summary>The owner of a trailer's <c>/Size</c> less one.</summary>
        public const int Size = -2;

        /// <summary>The highest number defined.</summary>
        private readonly long _defined = defined;

        /// <summary>Where the least number left out was named: an owner, or one of <see cref="StreamOf"/>'s.</summary>
        private long _leastOwner;

        /// <summary>Gets the highest number counted.</summary>
        public long Highest { get; private set; } = defined;

        /// <summary>Gets whether a number past the window was left out.</summary>
        public bool LeftOut { get; private set; }

        /// <summary>Gets the least number left out.</summary>
        public long LeastLeftOut { get; private set; } = long.MaxValue;

        /// <summary>Gets the highest number left out.</summary>
        public long HighestLeftOut { get; private set; }

        /// <summary>
        /// The numbers left out up to <see cref="int.MaxValue"/>, rented from the pool, the first <see cref="_count"/> taken:
        /// unsorted, with repeats, until <see cref="Compact"/> sorts them; null until one is.
        /// </summary>
        private int[]? _leftOut;

        /// <summary>How many of <see cref="_leftOut"/> are taken.</summary>
        private int _count;

        /// <summary>
        /// The highest number left out that may still be kept one by one: past <see cref="Count(long, long, int)"/>'s
        /// <c>kept</c> least, a number is not.
        /// </summary>
        private long _keptThrough = int.MaxValue;

        /// <summary>The owner that stands for the compressed entry of object <paramref name="number"/>, naming its object stream.</summary>
        public static long StreamOf(int number) => -3L - number;

        /// <summary>Counts <paramref name="number"/>, which <paramref name="owner"/> names, or leaves it out past the window.</summary>
        public void Add(long number, long owner)
        {
            // A number at or below one counted takes nothing: the window may lie below the numbers defined.
            if (number <= Highest)
            {
                return;
            }

            if (number <= ceiling)
            {
                Highest = number;
                return;
            }

            LeftOut = true;
            HighestLeftOut = Math.Max(HighestLeftOut, number);

            if (number < LeastLeftOut)
            {
                LeastLeftOut = number;
                _leastOwner = owner;
            }

            if (number <= _keptThrough)
            {
                Keep((int)number);
            }
        }

        /// <summary>
        /// Gives what was counted: the highest number, and the numbers left out, sorted, each once, the
        /// <see cref="Count(long, long, int)"/>'s <c>kept</c> least, with the range past them to skip whole.
        /// </summary>
        /// <param name="cutBy">The reader's guard when it cut a read of the scan; null otherwise.</param>
        public NamedNumbers Result(PdfLimitGuard? cutBy)
        {
            if (!LeftOut)
            {
                return new NamedNumbers(Highest, CutBy: cutBy);
            }

            Compact();
            var numbers = _count == 0 ? null : _leftOut.AsSpan(0, _count).ToArray();

            // Past the bound, every number left out above the last kept is skipped whole; a number past the highest int is
            // never given, and needs no skipping.
            var skipFrom = _keptThrough == int.MaxValue ? long.MaxValue : _keptThrough + 1L;
            return new NamedNumbers(Highest, numbers, skipFrom, HighestLeftOut, cutBy);
        }

        /// <summary>Returns the array of the numbers left out to the pool.</summary>
        public void Release()
        {
            if (_leftOut is { } leftOut)
            {
                ArrayPool<int>.Shared.Return(leftOut);
                _leftOut = null;
            }
        }

        /// <summary>
        /// Keeps <paramref name="number"/> among the numbers left out: in the array, sorted and rid of repeats when full,
        /// then grown while it holds more than half its room, up to twice the numbers kept, past which only the least kept
        /// stay.
        /// </summary>
        private void Keep(int number)
        {
            _leftOut ??= ArrayPool<int>.Shared.Rent(InitialLeftOutRoom);

            if (_count == _leftOut.Length)
            {
                Compact();
                var most = (int)Math.Min(2L * kept, Array.MaxLength);

                if (_count > _leftOut.Length / 2 && _leftOut.Length < most)
                {
                    var larger = ArrayPool<int>.Shared.Rent((int)Math.Min(2L * _leftOut.Length, most));
                    _leftOut.AsSpan(0, _count).CopyTo(larger);
                    ArrayPool<int>.Shared.Return(_leftOut);
                    _leftOut = larger;
                }

                if (_count == _leftOut.Length || number > _keptThrough)
                {
                    // The room is spent: what Compact kept is the least, and a number above them is not kept.
                    return;
                }
            }

            _leftOut[_count++] = number;
        }

        /// <summary>
        /// Sorts the numbers left out and drops repeats, then keeps the <see cref="Count(long, long, int)"/>'s <c>kept</c> least
        /// when there are more, keeping none above them from then on.
        /// </summary>
        private void Compact()
        {
            if (_leftOut is null)
            {
                return;
            }

            var taken = _leftOut.AsSpan(0, _count);
            taken.Sort();
            var distinct = 0;

            for (var i = 0; i < taken.Length; i++)
            {
                if (distinct == 0 || taken[i] != taken[distinct - 1])
                {
                    taken[distinct++] = taken[i];
                }
            }

            _count = distinct;

            if (_count > kept)
            {
                _count = kept;
                _keptThrough = taken[kept - 1];
            }
        }

        /// <summary>Gives the report's message: the least number left out, where it was named, and the highest left out.</summary>
        public readonly string Message(int limit, long length)
        {
            var where = _leastOwner switch
            {
                Trailer => "by a reference in a trailer",
                Size => "by a trailer's /Size",
                >= 0 => string.Create(CultureInfo.InvariantCulture, $"by a reference inside object {_leastOwner}"),
                _ => string.Create(CultureInfo.InvariantCulture, $"as the object stream of compressed object {-3L - _leastOwner}"),
            };
            var more = HighestLeftOut == LeastLeftOut ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" (the highest left out is {HighestLeftOut})");
            var beyond = _keptThrough == int.MaxValue
                ? string.Empty
                : string.Create(CultureInfo.InvariantCulture, $"; more than {limit} numbers are left out, and past the last kept, {_keptThrough}, new objects skip to above the highest");
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Object number {LeastLeftOut}, named {where}{more}, lies more than PdfReaderLimits.MaxIndexEntries, {limit}, above the highest number the index defines, {_defined}, or past a third of the file's length, {length}: new objects are numbered from below it, and skip each number left out when they reach it{beyond}.");
        }
    }
}
