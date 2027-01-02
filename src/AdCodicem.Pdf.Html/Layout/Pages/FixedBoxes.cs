using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The boxes that stay at one place of each page (<c>position: fixed</c>), each laid out once for the pages of one sheet (CSS 2.2, section 9.6.1).</summary>
/// <remarks>
/// A page shows each of them, so that a document of many, and of many pages, asks for one times the other. The first <see cref="MostApart"/> are drawn apart, each in
/// its turn among what is positioned; those after are drawn together, with the first of them, in a few parts.
/// </remarks>
internal sealed class FixedBoxes
{
    /// <summary>How many are drawn each in its turn: documents have a header, a footer and a watermark.</summary>
    internal const int MostApart = 64;

    /// <summary>How many sheets they are kept for.</summary>
    internal const int MostSheets = 16;

    /// <summary>How many boxes, those in them counted, are laid out again for other sheets. Past it, they are where a sheet they were laid out for has them.</summary>
    internal const long MostLaidOutAgain = 1L << 20;

    private readonly List<(FixedBox Fixed, int After)> _boxes = [];

    /// <summary>Those laid out for each sheet, that of the last page first.</summary>
    private readonly List<SheetParts> _sheets = [];

    private long _again;

    /// <summary>How many of them are on the pages: they come in the order of the sections.</summary>
    private int _shown;

    /// <summary>Adds boxes, after those there are.</summary>
    /// <param name="boxes">The boxes.</param>
    /// <param name="after">How many blocks of the body are before what they come with, where it is given in sections; 0 where each page has them.</param>
    internal void Add(IReadOnlyList<FixedBox> boxes, int after)
    {
        foreach (var box in boxes)
        {
            _boxes.Add((box, after));
        }
    }

    /// <summary>Gives those that a page has.</summary>
    /// <param name="sheet">The sheet of the page.</param>
    /// <param name="isRightToLeft">Whether pages go from right to left.</param>
    /// <param name="started">How many blocks of the body are on that page and those before.</param>
    /// <param name="blocks">What lays them out.</param>
    /// <param name="onFirst">Told of each that no page before had.</param>
    /// <returns>The boxes, in their order.</returns>
    internal IReadOnlyList<FixedPart> On(PageSheet sheet, bool isRightToLeft, int started, BlockLayout blocks, Action<Box> onFirst)
    {
        for (; _shown < _boxes.Count && (_boxes[_shown].After == 0 || _boxes[_shown].After < started); _shown++)
        {
            onFirst(_boxes[_shown].Fixed.Box);
        }

        if (_shown == 0)
        {
            return [];
        }

        var parts = PartsOf(sheet);

        if (parts.Count < _shown)
        {
            var area = new ContainingBlock(LayoutUnit.Of(sheet.Content.Width), LayoutUnit.Of(sheet.Content.Height), isRightToLeft);
            var before = blocks.LaidOut;
            parts.Add(_boxes, _shown, box => blocks.LayOutFixed(box, area));
            _again += _sheets.Count > 1 ? blocks.LaidOut - before : 0;
        }

        return parts.Parts;
    }

    private SheetParts PartsOf(PageSheet sheet)
    {
        var index = _sheets.FindIndex(parts => parts.IsFor(sheet));

        if (index < 0 && _again > MostLaidOutAgain)
        {
            index = 0;
        }

        var found = index < 0 ? new SheetParts(sheet) : _sheets[index];

        if (index >= 0)
        {
            _sheets.RemoveAt(index);
        }
        else if (_sheets.Count == MostSheets)
        {
            _sheets.RemoveAt(MostSheets - 1);
        }

        _sheets.Insert(0, found);

        return found;
    }

    /// <summary>The boxes as they are on the pages of one sheet.</summary>
    private sealed class SheetParts(PageSheet sheet)
    {
        private readonly List<FixedPart> _parts = [];

        /// <summary>Gets how many boxes there are.</summary>
        public int Count { get; private set; }

        public IReadOnlyList<FixedPart> Parts => _parts;

        public bool IsFor(PageSheet other) => (sheet.Width, sheet.Height, sheet.Content) == (other.Width, other.Height, other.Content);

        /// <summary>Lays out those that are not there yet.</summary>
        public void Add(List<(FixedBox Fixed, int After)> boxes, int count, Func<Box, PlacedFragment> layOut)
        {
            for (; Count < count && Count < MostApart; Count++)
            {
                _parts.Add(new FixedPart(boxes[Count].Fixed.Level, [layOut(boxes[Count].Fixed.Box)]));
            }

            if (Count == count)
            {
                return;
            }

            var level = boxes[Count].Fixed.Level;
            List<PlacedFragment> together = [];

            for (; Count < count; Count++)
            {
                together.Add(layOut(boxes[Count].Fixed.Box));
            }

            // One that is no longer than what comes after is drawn with it: so a page has few, and each box is drawn again a few times at most.
            while (_parts.Count > MostApart && _parts[^1].Boxes.Count <= together.Count)
            {
                together.InsertRange(0, _parts[^1].Boxes);
                level = _parts[^1].Level;
                _parts.RemoveAt(_parts.Count - 1);
            }

            _parts.Add(new FixedPart(level, together));
        }
    }
}
