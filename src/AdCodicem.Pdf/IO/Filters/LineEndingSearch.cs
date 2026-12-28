using System.Buffers;

namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// Goes over the end-of-line edits of a zlib stream whose checksum disagrees, and finds those the checksum agrees with,
/// at a cost that follows the length of the data and the number of the edits, not their product (#810).
/// </summary>
/// <remarks>
/// <para>
/// Decoded with an edit, the data soon falls back in step with the decoding of the data as it is: the same codes, read
/// from the same bits, in the same block. From there on both read the same elements, and what the edited data decodes to
/// differs only by the bytes that copies carry over from before that point. Adler-32 is linear in the bytes, so that what
/// follows such a point adds to its two sums is a constant, for what the elements after it write themselves, plus each of the
/// 32 KB before it times a weight: how many times a later copy, or a copy of a copy, takes it, and at which distances from
/// the end. One walk of the elements from the last to the first gives the constant and the weights at every point.
/// An edit then costs the few elements it takes to fall back in step, and one product of the window with its weights.
/// </para>
/// <para>
/// An edit that has not fallen back in step after <see cref="StepLength"/> bytes is left <see cref="Unsettled"/>, for the caller to decode
/// whole: in data whose codes are nearly all of eight bits, as a block of the fixed codes may hold, the edited data can stay
/// eight bits apart from the data as it is to the end. One made in a stored block is decoded to its end, at the little a
/// stored byte costs.
/// </para>
/// <para>
/// The walk needs the elements in reverse, and what they decoded to. They are logged a segment at a time, so that what
/// is held does not follow the length of the data: <see cref="SegmentLength"/> bytes of output, or as many
/// elements, with the decoder's state and window kept where each segment starts, from which it is decoded again when the walk
/// reaches it. Each segment is logged a little past its end, for the edits near its end to fall back in step in.
/// </para>
/// </remarks>
internal sealed class LineEndingSearch : IDisposable
{
    /// <summary>
    /// How many bytes of output, or elements, a segment holds. It bounds the memory of the search, about 13 bytes for each of
    /// them, and no answer depends on it but that of an edit that falls back in step far past the end of its segment.
    /// </summary>
    internal const int SegmentLength = 1024 * 1024;

    /// <summary>
    /// How many bytes of output, or elements, an edit may take to fall back in step: past them it is left unsettled. It is
    /// also how far a segment is logged past its end. Most codes fall back in step within some tens of elements.
    /// </summary>
    internal const int StepLength = 8 * 1024;

    /// <summary>
    /// What trying an edit costs whatever it decodes to. This and the costs below are in one unit, the time a decoded byte takes,
    /// about half a nanosecond, as measured on the committed corpus and on data made to be slow.
    /// </summary>
    internal const int EditCost = 256;

    /// <summary>What an element costs beyond the bytes it decodes to.</summary>
    private const int ElementCost = 8;

    /// <summary>What the start of a block costs, whose codes are made.</summary>
    private const int BlockCost = 4096;

    /// <summary>How many bytes of a stored block, which are copied and added up, cost what one a code gives does.</summary>
    private const int StoredBytesPerCost = 8;

    /// <summary>How many bytes of the window are multiplied by their weights at the cost of one decoded.</summary>
    private const int WindowBytesPerCost = 4;

    /// <summary>The length of a zlib header without a preset dictionary, which no edit is made in.</summary>
    internal const int ZlibHeaderLength = 2;

    /// <summary>The length of the Adler-32 checksum that ends a zlib stream.</summary>
    private const int ChecksumLength = 4;

    private const int Window = DeflateReader.WindowLength;
    private const int RingLength = 2 * Window;
    private const uint Modulus = Adler32.Modulus;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly DeflateReader _reader = new();
    private readonly DeflateReader _editedReader = new();
    private readonly List<Checkpoint> _checkpoints = [];

    /// <summary>The window before the segment, what the segment decoded to, and what is logged past its end.</summary>
    private readonly byte[] _output;

    /// <summary>For each byte of the output, how many times what follows it takes it, modulo <see cref="Modulus"/>.</summary>
    private readonly ushort[] _taken;

    /// <summary>For each byte of the output, the sum of the distances from the end of the bytes that take it, modulo <see cref="Modulus"/>.</summary>
    private readonly ushort[] _distances;

    /// <summary>The elements of the segment and those past its end, then where they end.</summary>
    private readonly LoggedElement[] _log;

    /// <summary>What an edit decoded to.</summary>
    private readonly byte[] _ring = ArrayPool<byte>.Shared.Rent(RingLength);

    private readonly int _segmentLimit;

    /// <summary>The position in the whole output of the first byte of <see cref="_output"/>.</summary>
    private long _origin;

    /// <summary>The bit the log's positions are counted from.</summary>
    private long _firstBit;

    private int _segmentCount;
    private int _logCount;
    private DeflatePosition _start;

    /// <summary>What the data decodes to as it is: its length, its checksum, and where its deflate data ends.</summary>
    private long _decoded;
    private uint _adler = Adler32.Initial;
    private int _end;

    /// <summary>What the elements from the walk's on add to the two sums themselves.</summary>
    private long _written;
    private long _writtenDistances;

    /// <summary>The checksum of what the data decodes to before byte <see cref="_summedTo"/> of the output, at or after the walk's element.</summary>
    private uint _adlerBefore;
    private int _summedTo;

    /// <summary>The first byte an edit can be made at.</summary>
    private int _firstEdit;

    /// <summary>The first element of the block <see cref="_reader"/> holds the codes of, and that block's position there.</summary>
    private int _blockStart;
    private DeflatePosition _block;

    private long _spent;

    /// <summary>Prepares the search of zlib data <paramref name="data"/>, which decodes to <paramref name="decoded"/> bytes as it is.</summary>
    /// <param name="data">The zlib data, its header included.</param>
    /// <param name="decoded">What the data decodes to.</param>
    /// <param name="budget">The most the search may spend.</param>
    /// <param name="segmentLimit">How many bytes of output, or elements, a segment holds.</param>
    public LineEndingSearch(ReadOnlyMemory<byte> data, long decoded, long budget, int segmentLimit = SegmentLength)
    {
        _data = data;
        Budget = budget;
        _segmentLimit = segmentLimit;

        // An element decodes to a byte at least, but for the start and the end of a block, which takes ten bits at least.
        var output = (int)Math.Min(decoded, segmentLimit + Window + StepLength + (2L * DeflateReader.MaxElementLength));
        var elements = (int)Math.Min(decoded + (2L * data.Length) + 2, segmentLimit + StepLength + 2L);
        _output = ArrayPool<byte>.Shared.Rent(Math.Max(1, output));
        _taken = ArrayPool<ushort>.Shared.Rent(Math.Max(1, output));
        _distances = ArrayPool<ushort>.Shared.Rent(Math.Max(1, output));
        _log = ArrayPool<LoggedElement>.Shared.Rent(elements);
    }

    /// <summary>What an edit led to.</summary>
    private enum Outcome
    {
        /// <summary>The checksum does not agree, or the data faults.</summary>
        Disagrees,

        /// <summary>The checksum agrees with what the edited data decodes to.</summary>
        Agrees,

        /// <summary>The edited data did not fall back in step.</summary>
        Unsettled,

        /// <summary>The search spent its budget.</summary>
        Exhausted,
    }

    /// <summary>Gets the most the edits may cost.</summary>
    public long Budget { get; }

    /// <summary>Gets what the edits cost so far.</summary>
    public long Spent => _spent;

    /// <summary>
    /// Gets the edits that did not fall back in step, whose checksum the search does not know, from the last to the first: each
    /// cost decoding <see cref="StepLength"/> bytes, so that the budget bounds them.
    /// </summary>
    public List<(int Index, LineEndingEdit Edit)> Unsettled { get; } = [];

    /// <summary>Gets the byte before which no edit was tried, the budget being spent there; 0 when every edit was.</summary>
    public int StoppedAt { get; private set; }

    /// <summary>Gets how many bytes of the data were read to log it, those of a segment logged again included.</summary>
    public long BytesRead { get; private set; }

    /// <summary>Gets how many bytes were decoded to log the data, those of a segment logged again included.</summary>
    public long BytesDecoded { get; private set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var checkpoint in _checkpoints)
        {
            ArrayPool<byte>.Shared.Return(checkpoint.Window);
        }

        _checkpoints.Clear();
        ArrayPool<byte>.Shared.Return(_output);
        ArrayPool<ushort>.Shared.Return(_taken);
        ArrayPool<ushort>.Shared.Return(_distances);
        ArrayPool<LoggedElement>.Shared.Return(_log);
        ArrayPool<byte>.Shared.Return(_ring);
    }

    /// <summary>
    /// Finds the edits whose checksum agrees with what the edited data decodes to, from the last to the first, until one is
    /// <paramref name="confirm"/>ed or the budget is spent.
    /// </summary>
    /// <param name="confirm">Decodes the data with an edit found, says whether it is the repair, and what that cost.</param>
    /// <param name="index">Where in the data the byte the edit is made at lies; -1 when none was found.</param>
    /// <param name="edit">The edit found, or <see cref="LineEndingEdit.None"/>.</param>
    public bool TryFind(ConfirmEdit confirm, out int index, out LineEndingEdit edit)
    {
        index = -1;
        edit = LineEndingEdit.None;

        _firstEdit = ZlibHeaderLength + _data.Span[ZlibHeaderLength..].IndexOfAny((byte)'\n', (byte)'\r');

        if (_firstEdit < ZlibHeaderLength || !TryLogForward())
        {
            return false;
        }

        _adlerBefore = _adler;
        _taken.AsSpan(0, OutputLength).Clear();
        _distances.AsSpan(0, OutputLength).Clear();

        // The edits of the checksum itself change nothing of what the data decodes to.
        for (var at = Math.Min(_end + ChecksumLength - 1, _data.Length); at >= _end; at--)
        {
            if (TryEditsAt(at, logged: -1, 0, confirm, ref index, ref edit) is { } found)
            {
                return found;
            }
        }

        for (var segment = _checkpoints.Count - 1; ; segment--)
        {
            if (WalkSegment(confirm, ref index, ref edit) is { } found)
            {
                return found;
            }

            // Before the first line ending there is nothing to try.
            if (segment == 0 || 8L * _firstEdit >= _firstBit)
            {
                return false;
            }

            LogBefore(segment - 1);
        }
    }

    /// <summary>Gets how many bytes of the output are held.</summary>
    private int OutputLength { get; set; }

    /// <summary>Gets how many bytes of the output lie before the end of the segment.</summary>
    private int SegmentEnd { get; set; }

    /// <summary>Decodes the data as it is, a checkpoint kept where each segment starts, the last one left logged.</summary>
    private bool TryLogForward()
    {
        var position = new DeflatePosition(8L * ZlibHeaderLength);
        AddCheckpoint(position, 0);

        for (var segment = 0; ; segment++)
        {
            if (!TryLog(_checkpoints[segment], out var next))
            {
                return false;
            }

            var history = _checkpoints[segment].WindowLength;
            _adler = Adler32.Update(_adler, _output.AsSpan(history, SegmentEnd - history));
            var end = _origin + SegmentEnd;

            if (next.Ended)
            {
                _decoded = end;
                _end = (int)((next.Bit + 7) >> 3);
                return true;
            }

            AddCheckpoint(next, end);
        }
    }

    private void AddCheckpoint(DeflatePosition position, long decoded)
    {
        var length = (int)Math.Min(decoded, Window);
        var window = ArrayPool<byte>.Shared.Rent(Math.Max(1, length));
        _output.AsSpan(SegmentEnd - length, length).CopyTo(window);
        _checkpoints.Add(new Checkpoint(position, decoded, window, length));
    }

    /// <summary>Logs the segment that starts at <paramref name="checkpoint"/>, and what follows it up to <see cref="StepLength"/>.</summary>
    /// <param name="checkpoint">Where the segment starts.</param>
    /// <param name="next">Where it ends.</param>
    /// <returns>Whether the data decodes as the framework's inflater said it does.</returns>
    private bool TryLog(Checkpoint checkpoint, out DeflatePosition next)
    {
        var data = new DeflateData(_data.Span);
        var position = checkpoint.Position;
        _start = position;
        _firstBit = position.Bit;
        _origin = checkpoint.Decoded - checkpoint.WindowLength;
        _reader.Resume(data, position);
        checkpoint.Window.AsSpan(0, checkpoint.WindowLength).CopyTo(_output);
        var written = checkpoint.WindowLength;
        var count = 0;
        var outputLimit = written + _segmentLimit;
        var countLimit = _segmentLimit;
        var inSegment = true;
        next = default;

        while (true)
        {
            if (position.Ended || written >= outputLimit || count >= countLimit)
            {
                if (inSegment)
                {
                    inSegment = false;
                    next = position;
                    SegmentEnd = written;
                    _segmentCount = count;
                    outputLimit = written + StepLength;
                    countLimit = count + StepLength;
                }
                else
                {
                    break;
                }

                if (position.Ended)
                {
                    break;
                }
            }

            var bit = position.Bit;
            var element = _reader.Read(data, ref position, out var length, out var value);

            // The framework's inflater read this data to its end, and to this length, which the arrays were sized by.
            if (element == DeflateElement.Fault || length > _output.Length - written || count >= _log.Length - 1 ||
                (element == DeflateElement.Copy && value > written))
            {
                return false;
            }

            Write(data, element, value, _output.AsSpan(0, written + length), written);
            _log[count++] = new LoggedElement((uint)(bit - _firstBit), element, (ushort)length, element == DeflateElement.Copy ? (ushort)value : (ushort)0);
            written += length;
        }

        _log[count] = new LoggedElement((uint)(position.Bit - _firstBit), DeflateElement.Fault, 0, 0);
        _logCount = count;
        OutputLength = written;
        _blockStart = int.MaxValue;
        BytesRead += (position.Bit - _firstBit) >> 3;
        BytesDecoded += written - checkpoint.WindowLength;
        return true;
    }

    /// <summary>
    /// Logs segment <paramref name="segment"/>, the one before the segment the walk ended, the weights carried over of the
    /// window that ends it and of what is logged past its end.
    /// </summary>
    private void LogBefore(int segment)
    {
        var origin = _origin;
        var held = OutputLength;
        _adlerBefore = AdlerBefore(_checkpoints[segment + 1].WindowLength);
        TryLog(_checkpoints[segment], out _);
        var shift = (int)(origin - _origin);
        Move(_taken);
        Move(_distances);

        void Move(ushort[] weights)
        {
            var kept = Math.Min(held, OutputLength - shift);
            weights.AsSpan(0, kept).CopyTo(weights.AsSpan(shift));
            weights.AsSpan(0, shift).Clear();
        }
    }

    /// <summary>Walks the logged segment from its last element to its first, trying the edits made in each.</summary>
    /// <returns>Whether an edit was found, when the search ends in this segment; null when it goes on.</returns>
    private bool? WalkSegment(ConfirmEdit confirm, ref int index, ref LineEndingEdit edit)
    {
        var start = SegmentEnd;
        _summedTo = start;

        for (var i = _segmentCount - 1; i >= 0 && _firstBit + _log[i + 1].Bit > 8L * _firstEdit; i--)
        {
            var element = _log[i];
            start -= element.Length;
            StepBack(element, start);

            // An edit is made in the last element that starts at or before its byte: those before it read the same bits.
            var first = (int)((_firstBit + element.Bit + 7) >> 3);

            for (var at = (int)((_firstBit + _log[i + 1].Bit + 7) >> 3) - 1; at >= first; at--)
            {
                if (TryEditsAt(at, i, start, confirm, ref index, ref edit) is { } found)
                {
                    return found;
                }
            }
        }

        return null;
    }

    /// <summary>Takes <paramref name="element"/>, which writes at <paramref name="start"/>, into the weights.</summary>
    private void StepBack(in LoggedElement element, int start)
    {
        var copied = element.Element == DeflateElement.Copy;
        var fromEnd = (uint)((_decoded - _origin - start - element.Length) % Modulus);

        for (var i = start + element.Length - 1; i >= start; i--)
        {
            uint value = _output[i];
            fromEnd = Add(fromEnd, 1);
            var taken = Add(_taken[i], 1);
            var distances = Add(_distances[i], fromEnd);

            if (copied)
            {
                var source = i - element.Distance;
                _taken[source] = (ushort)Add(_taken[source], taken);
                _distances[source] = (ushort)Add(_distances[source], distances);
            }
            else
            {
                // Below 2^24 each, over at most 2^31 bytes: the sums stay exact.
                _written += taken * value;
                _writtenDistances += distances * value;
            }
        }
    }

    /// <summary>
    /// Gives the checksum of what the data decodes to before byte <paramref name="start"/> of the output: the checksum of
    /// what comes before a later byte, what the bytes between add to its two sums taken out.
    /// </summary>
    private uint AdlerBefore(int start)
    {
        var length = _summedTo - start;
        var between = Adler32.Update(0, _output.AsSpan(start, length));
        var sum = Reduce((long)(_adlerBefore & 0xFFFF) - (between & 0xFFFF));
        var sumOfSums = Reduce((_adlerBefore >> 16) - (long)(between >> 16) - ((long)length * sum));
        _summedTo = start;
        _adlerBefore = (sumOfSums << 16) | sum;
        return _adlerBefore;
    }

    /// <summary>Tries the edits made at byte <paramref name="at"/>: those of the byte there, and a line feed after the carriage return before it.</summary>
    /// <returns>Whether an edit was found, when the search ends; null when it goes on.</returns>
    private bool? TryEditsAt(int at, int logged, int start, ConfirmEdit confirm, ref int index, ref LineEndingEdit edit)
    {
        var data = _data.Span;

        if (at < data.Length)
        {
            if (data[at] == (byte)'\n')
            {
                if ((Try(at, LineEndingEdit.LineFeedReplaced, logged, start, confirm, ref index, ref edit) ??
                    Try(at, LineEndingEdit.CarriageReturnInserted, logged, start, confirm, ref index, ref edit)) is { } found)
                {
                    return found;
                }
            }
            else if (data[at] == (byte)'\r' && at + 1 < data.Length && data[at + 1] == (byte)'\n' &&
                Try(at, LineEndingEdit.CarriageReturnDropped, logged, start, confirm, ref index, ref edit) is { } found)
            {
                return found;
            }
        }

        return at > ZlibHeaderLength && data[at - 1] == (byte)'\r'
            ? Try(at - 1, LineEndingEdit.LineFeedInserted, logged, start, confirm, ref index, ref edit)
            : null;
    }

    private bool? Try(int at, LineEndingEdit tried, int logged, int start, ConfirmEdit confirm, ref int index, ref LineEndingEdit edit)
    {
        _spent += EditCost;
        var data = new DeflateData(_data.Span, at, tried);
        var outcome = logged < 0 ? (IsChecksum(data, _end, _adler) ? Outcome.Agrees : Outcome.Disagrees) : Decode(data, logged, start);

        if (outcome == Outcome.Agrees && _spent <= Budget)
        {
            var confirmed = confirm(at, tried, Budget - _spent, out var cost);
            _spent += cost;

            if (confirmed)
            {
                index = at;
                edit = tried;
                return true;
            }
        }

        if (_spent > Budget)
        {
            // The edits of this byte are tried again with those before it.
            StoppedAt = at + 1;

            if (Unsettled is [.., var last] && last.Index == at)
            {
                Unsettled.RemoveAt(Unsettled.Count - 1);
            }

            return false;
        }

        if (outcome == Outcome.Unsettled)
        {
            Unsettled.Add((at, tried));
        }

        return null;
    }

    /// <summary>
    /// Decodes edited data from the logged element the edit is made in until it falls back in step with the log, faults,
    /// ends or has gone too far, and says whether its checksum agrees with what it decodes to.
    /// </summary>
    private Outcome Decode(in DeflateData data, int logged, int start)
    {
        var position = PositionAt(logged, out var reader);
        var shiftedBits = 8L * data.Shift;
        var resumedBit = 8L * data.Resumed;
        var made = 0L;
        var coded = 0L;
        var summed = 0L;
        var adler = AdlerBefore(start);
        long cost = 0;
        var next = logged;
        var nextStart = start;

        // Whether the log is still followed, and whether it, and the edited data, are still in the block the edit is made in.
        var following = true;
        var logInBlock = true;
        var inBlock = position.InBlock;
        Outcome? outcome = null;

        while (outcome is null)
        {
            var starts = !position.InBlock;

            if (starts)
            {
                reader = _editedReader;
                inBlock = false;
            }

            var element = reader.Read(data, ref position, out var length, out var value);

            if (element == DeflateElement.Fault || (element == DeflateElement.Copy && value > _origin + start + made))
            {
                // A block refused past its first bits may have had all its codes read, which most of its cost is.
                cost += starts && position.StoredLeft < 0 && position.Bit > position.BlockBit + DeflateReader.CodeCountBits ? BlockCost : ElementCost;
                outcome = Outcome.Disagrees;
                break;
            }

            if (made + length - summed > RingLength - Window)
            {
                adler = SumRing(adler, summed, made);
                summed = made;
            }

            WriteEdited(data, element, length, value, start, made);
            made += length;
            coded += element == DeflateElement.Stored ? 0 : length;
            cost += element switch
            {
                DeflateElement.BlockStart => BlockCost,
                DeflateElement.Stored => ElementCost + (length / StoredBytesPerCost),
                _ => ElementCost + length,
            };

            if (_spent + cost > Budget)
            {
                outcome = Outcome.Exhausted;
                break;
            }

            if (position.Ended)
            {
                outcome = IsChecksum(data, (int)((position.Bit + 7) >> 3), SumRing(adler, summed, made)) ? Outcome.Agrees : Outcome.Disagrees;
                break;
            }

            if (coded > StepLength)
            {
                outcome = Outcome.Unsettled;
                break;
            }

            if (!following || position.Bit < resumedBit)
            {
                continue;
            }

            var bit = position.Bit - shiftedBits - _firstBit;

            // Counted as it is read: one edited element may pass over thousands logged, each of a bit.
            while (next < _logCount && _log[next].Bit < bit)
            {
                cost++;
                nextStart += _log[next].Length;
                next++;
                logInBlock &= _log[next].Element != DeflateElement.BlockStart;
            }

            following = next < _logCount && made <= StepLength;

            if (following && _log[next].Bit == bit && IsInStep(position, inBlock, logInBlock, _log[next].Element))
            {
                // What the log decodes to up to there is weighed again, and may be a thousand times what the edited data does.
                cost += ((long)(next - logged) * ElementCost) + (nextStart - start);
                outcome = AgreesFrom(data, SumRing(adler, summed, made), logged, start, next, nextStart, (int)made);
            }
        }

        _spent += cost;
        return outcome.Value;
    }

    /// <summary>
    /// Determines whether edited data at a bit an element of the log starts at reads on as the log does: both between two
    /// blocks, or both in the block the edit is made in. In a stored one they are only where the edit moves no byte: read
    /// from the same element, as many bytes at a time, what is a byte further never ends where the log's does.
    /// </summary>
    private static bool IsInStep(in DeflatePosition position, bool inBlock, bool logInBlock, DeflateElement next) =>
        position.InBlock
            ? inBlock && logInBlock
            : next == DeflateElement.BlockStart;

    /// <summary>
    /// Computes the checksum of edited data that reads on as the log does from element <paramref name="next"/>, and determines
    /// whether the data's agrees with it.
    /// </summary>
    /// <param name="data">The edited data.</param>
    /// <param name="adler">The checksum of what it decoded to so far.</param>
    /// <param name="logged">The element the edit is made in, which the walk is at.</param>
    /// <param name="start">Where that element writes in the output.</param>
    /// <param name="next">The element both read next.</param>
    /// <param name="nextStart">Where that element writes in the output.</param>
    /// <param name="made">How many bytes the edited data decoded to since <paramref name="start"/>.</param>
    private Outcome AgreesFrom(in DeflateData data, uint adler, int logged, int start, int next, int nextStart, int made)
    {
        if (_end + data.Shift > data.Length - ChecksumLength)
        {
            return Outcome.Disagrees;
        }

        var shift = start + made - nextStart;

        // Before the first byte decoded there is nothing for a copy to take: an edit that shortens the output may have one
        // reach there, which the decoding that confirms it refuses.
        var first = Math.Max(0, nextStart - Window);

        if (_origin == 0)
        {
            first = Math.Max(first, -shift);
        }

        _spent += (nextStart - first) / WindowBytesPerCost;

        // The weights are those at the walk's element: what the elements from there to the next add to them is taken out.
        var written = _written;
        var writtenDistances = _writtenDistances;
        var at = start;

        for (var i = logged; i < next; i++)
        {
            var element = _log[i];
            var copied = element.Element == DeflateElement.Copy;

            for (var end = at + element.Length; at < end; at++)
            {
                var source = at - element.Distance;

                if (copied && source < first)
                {
                    continue;
                }

                long value = copied ? Edited(source + shift, start) : _output[at];
                written -= Add(_taken[at], 1) * value;
                writtenDistances -= Add(_distances[at], (uint)((_decoded - _origin - at) % Modulus)) * value;
            }
        }

        written += Multiply(_taken, first, nextStart, shift, start);
        var expected = (uint)((data[_end + data.Shift] << 24) | (data[_end + data.Shift + 1] << 16) | (data[_end + data.Shift + 2] << 8) | data[_end + data.Shift + 3]);
        var sum = adler & 0xFFFF;

        if (Reduce(sum + written) != (expected & 0xFFFF))
        {
            return Outcome.Disagrees;
        }

        writtenDistances += Multiply(_distances, first, nextStart, shift, start);
        var left = (_decoded - _origin - nextStart) % Modulus;
        return Reduce((adler >> 16) + (left * sum) + writtenDistances) == expected >> 16 ? Outcome.Agrees : Outcome.Disagrees;
    }

    /// <summary>
    /// Adds up what the edited data decoded to at the places of the bytes from <paramref name="first"/> to
    /// <paramref name="end"/> of the output, <paramref name="shift"/> further, each times its weight.
    /// </summary>
    private long Multiply(ushort[] weights, int first, int end, int shift, int start)
    {
        // Those before the edit are in the output, those after it in the ring: either may be none.
        var parted = Math.Clamp(start - shift, first, end);
        var sum = parted > first ? WeightedSum.Of(_output.AsSpan(first + shift, parted - first), weights.AsSpan(first, parted - first)) : 0;
        return parted < end
            ? sum + WeightedSum.Of(_ring.AsSpan(parted + shift - start, end - parted), weights.AsSpan(parted, end - parted))
            : sum;
    }

    /// <summary>Gives the byte the edited data decoded to at <paramref name="at"/>: the data's own before the edit.</summary>
    private byte Edited(int at, int start) => at < start ? _output[at] : _ring[at - start];

    /// <summary>Gives the reader's position at a logged element, and a reader that holds the codes of its block.</summary>
    private DeflatePosition PositionAt(int logged, out DeflateReader reader)
    {
        var data = new DeflateData(_data.Span);
        var element = _log[logged];
        reader = _reader;

        if (element.Element == DeflateElement.BlockStart)
        {
            return new DeflatePosition(_firstBit + element.Bit);
        }

        if (_blockStart > logged)
        {
            // The walk entered this block from its end: where it starts is looked for once.
            _blockStart = logged;

            while (_blockStart > 0 && _log[_blockStart].Element != DeflateElement.BlockStart)
            {
                _blockStart--;
            }

            _block = _start;

            if (_log[_blockStart].Element == DeflateElement.BlockStart)
            {
                _block = new DeflatePosition(_firstBit + _log[_blockStart].Bit);
                _reader.Read(data, ref _block, out _, out _);
            }
            else
            {
                _reader.Resume(data, _block);
            }
        }

        var position = _block;
        position.Bit = _firstBit + element.Bit;

        if (position.StoredLeft >= 0)
        {
            position.StoredLeft -= (int)((position.Bit - _block.Bit) >> 3);
        }

        return position;
    }

    /// <summary>Goes on computing a checksum over what the ring holds of the edited data's output from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private uint SumRing(uint adler, long from, long to)
    {
        var at = (int)(from & (RingLength - 1));
        var length = (int)(to - from);
        var before = Math.Min(length, RingLength - at);
        adler = Adler32.Update(adler, _ring.AsSpan(at, before));
        return Adler32.Update(adler, _ring.AsSpan(0, length - before));
    }

    private void WriteEdited(in DeflateData data, DeflateElement element, int length, int value, int start, long made)
    {
        var ring = _ring.AsSpan(0, RingLength);
        var at = (int)(made & (RingLength - 1));

        switch (element)
        {
            case DeflateElement.Literal:
                ring[at] = (byte)value;
                break;

            case DeflateElement.Stored when length <= RingLength - at:
                data.CopyTo(value, ring.Slice(at, length));
                break;

            case DeflateElement.Stored:
                for (var i = 0; i < length; i++)
                {
                    ring[(at + i) & (RingLength - 1)] = data[value + i];
                }

                break;

            case DeflateElement.Copy:
                for (var i = 0; i < length; i++)
                {
                    var source = made + i - value;
                    ring[(at + i) & (RingLength - 1)] = source < 0 ? _output[start + (int)source] : ring[(int)source & (RingLength - 1)];
                }

                break;
        }
    }

    /// <summary>Writes what an element decodes to at the end of <paramref name="output"/>, from <paramref name="at"/> on.</summary>
    private static void Write(in DeflateData data, DeflateElement element, int value, Span<byte> output, int at)
    {
        switch (element)
        {
            case DeflateElement.Literal:
                output[at] = (byte)value;
                break;

            case DeflateElement.Stored:
                data.CopyTo(value, output[at..]);
                break;

            case DeflateElement.Copy:
                // A copy that reaches into what it writes repeats it: each turn copies what the turns before wrote.
                for (int start = at - value, copied = value; at < output.Length; at += copied, copied *= 2)
                {
                    copied = Math.Min(copied, output.Length - at);
                    output.Slice(start, copied).CopyTo(output[at..]);
                }

                break;
        }
    }

    /// <summary>Determines whether the four bytes of <paramref name="data"/> at <paramref name="at"/> are <paramref name="adler"/>, most significant first.</summary>
    private static bool IsChecksum(in DeflateData data, int at, uint adler) =>
        at <= data.Length - ChecksumLength &&
        data[at] == (byte)(adler >> 24) && data[at + 1] == (byte)(adler >> 16) && data[at + 2] == (byte)(adler >> 8) && data[at + 3] == (byte)adler;

    private static uint Add(uint a, uint b)
    {
        var sum = a + b;
        return sum >= Modulus ? sum - Modulus : sum;
    }

    /// <summary>Reduces <paramref name="value"/>, which may be negative.</summary>
    private static uint Reduce(long value)
    {
        var rest = value % Modulus;
        return (uint)(rest < 0 ? rest + Modulus : rest);
    }

    /// <summary>Decodes the data with an edit whose checksum should agree, and says whether it does, and what that cost.</summary>
    /// <param name="index">The byte the edit is made at.</param>
    /// <param name="edit">The edit.</param>
    /// <param name="budget">The most the decoding may cost.</param>
    /// <param name="cost">What it cost.</param>
    internal delegate bool ConfirmEdit(int index, LineEndingEdit edit, long budget, out long cost);

    /// <summary>An element of the data as it is, eight bytes: where it starts, how many bytes it writes and how far back it reads them.</summary>
    private readonly struct LoggedElement(uint bit, DeflateElement element, ushort length, ushort distance)
    {
        private readonly ushort _lengthAndElement = (ushort)((length << 3) | (int)element);

        /// <summary>The bit it starts at, counted from the segment's first.</summary>
        public readonly uint Bit = bit;

        /// <summary>How far back a copy reads; 0 for any other.</summary>
        public readonly ushort Distance = distance;

        /// <summary>Gets how many bytes it writes.</summary>
        public int Length => _lengthAndElement >> 3;

        /// <summary>Gets what it is.</summary>
        public DeflateElement Element => (DeflateElement)(_lengthAndElement & 7);
    }

    /// <summary>Where a segment starts: the decoder's position, how much was decoded before it, and the end of that.</summary>
    private readonly record struct Checkpoint(DeflatePosition Position, long Decoded, byte[] Window, int WindowLength);
}
