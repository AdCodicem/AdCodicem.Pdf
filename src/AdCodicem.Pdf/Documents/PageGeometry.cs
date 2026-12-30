using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Changes the geometry of pages: every change is worked out before the first is written, so that a refusal leaves the document as it was.
/// </summary>
internal sealed class PageGeometry : IPdfPageGeometry
{
    /// <summary>The longest side a page without a user unit has, in points (ISO 32000-1, Annex C).</summary>
    private const double LongestSide = 14_400;

    /// <summary>Below what a coordinate counts as the same, in points: what the four decimals written round to.</summary>
    internal const double Tolerance = 0.001;

    private readonly PdfDocument _document;
    private readonly ChangedPages _pages;

    /// <summary>Initializes what changes the pages <paramref name="pages"/> names, each time in the document as it then is.</summary>
    public PageGeometry(PdfDocument document, ChangedPages pages)
    {
        _document = document;
        _pages = pages;
    }

    /// <inheritdoc/>
    public void FitTo(PdfPageSize size, PdfPageFitOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(size);
        var fit = options ?? PdfPageFitOptions.Default;

        if (Math.Min(size.Width, size.Height) <= 2 * fit.Margin)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Margins of {fit.Margin} points leave nothing of a size of {size}."), nameof(options));
        }

        Change((page, _) => Fitted(page, size, fit));
    }

    /// <inheritdoc/>
    public void Crop(PdfCropArea area)
    {
        ArgumentNullException.ThrowIfNull(area);
        Change((page, _) => Cropped(page, area));
    }

    /// <inheritdoc/>
    public void SetBoxes(PdfPageBoxChanges boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        Change((page, inherits) => WithBoxes(page, inherits, boxes));
    }

    /// <inheritdoc/>
    public void MoveOriginToZero() => Change((page, _) =>
    {
        var matrix = PageMatrix.Translation(-page.MediaBox.Left, -page.MediaBox.Bottom);
        return page.MediaBox is { Left: 0, Bottom: 0 } && IsUpright(page) ? new PageGeometryChange() : Followed(page, matrix, dropsUserUnit: false);
    });

    /// <inheritdoc/>
    public void FoldUserUnit() => Change((page, _) =>
    {
        if (page.UserUnit == 1)
        {
            return new PageGeometryChange { DropsUserUnit = page.Dictionary.ContainsKey(PdfName.UserUnit) };
        }

        if (Math.Max(page.MediaBox.Width, page.MediaBox.Height) * page.UserUnit > LongestSide)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"The page at index {page.Index} would be longer than {LongestSide} points, the most a page without a user unit has: leave it out with Pages.Only."));
        }

        return Followed(page, PageMatrix.Scaling(page.UserUnit), dropsUserUnit: true);
    });

    /// <inheritdoc/>
    public void FlattenRotation() => Change((page, _) => page.Rotate == PdfPageRotation.None
        ? new PageGeometryChange()
        : Followed(page, PageMatrix.ToDisplay(page.MediaBox, page.Rotate, 1), dropsUserUnit: false) with { Unrotates = true });

    // ---- What becomes of a page ----

    /// <summary>Gives what becomes of <paramref name="page"/> fitted to <paramref name="size"/>.</summary>
    private static PageGeometryChange Fitted(PdfPage page, PdfPageSize size, PdfPageFitOptions fit)
    {
        var visible = page.CropBox;
        var display = Display(page);
        var shown = display.Apply(visible);

        // The size follows the page as its reader sees it; a square page takes the size as it is given.
        var turned = (shown.Width - shown.Height) * (size.Width - size.Height) < 0;
        var (width, height) = turned ? (size.Height, size.Width) : (size.Width, size.Height);
        var (roomWidth, roomHeight) = (width - (2 * fit.Margin), height - (2 * fit.Margin));
        var (across, up) = (roomWidth / shown.Width, roomHeight / shown.Height);
        var scale = fit.Scale switch
        {
            PdfPageFitScale.FillPage => Math.Max(across, up),
            PdfPageFitScale.OnlyShrink => Math.Min(1, Math.Min(across, up)),
            _ => Math.Min(across, up),
        };
        var left = fit.Margin + ((roomWidth - (scale * shown.Width)) * fit.HorizontalAlignment switch
        {
            PdfHorizontalAlignment.Left => 0,
            PdfHorizontalAlignment.Right => 1,
            _ => 0.5,
        });
        var bottom = fit.Margin + ((roomHeight - (scale * shown.Height)) * fit.VerticalAlignment switch
        {
            PdfVerticalAlignment.Bottom => 0,
            PdfVerticalAlignment.Top => 1,
            _ => 0.5,
        });

        // The page keeps its rotation: its media box is the size as the page's own coordinates have it, before a viewer turns it.
        var media = page.Rotate.Value is 90 or 270 ? new PdfRectangle(0, 0, height, width) : new PdfRectangle(0, 0, width, height);
        var undisplay = PageMatrix.ToDisplay(media, page.Rotate, 1).Inverse();
        var matrix = display.Then(PageMatrix.Scaling(scale)).Then(PageMatrix.Translation(left, bottom)).Then(undisplay);
        Check(page, matrix);

        // What the page did not show stays hidden, in the margins too: those of a page that fills the size cut it.
        var room = undisplay.Apply(new PdfRectangle(fit.Margin, fit.Margin, width - fit.Margin, height - fit.Margin));
        var drawn = matrix.Apply(visible).IntersectionWith(room) ?? room;
        var isWhole = Covers(drawn, media);
        var clipped = new List<string>();
        return new PageGeometryChange
        {
            Media = PdfBoxChange.Set(media),
            Crop = PdfBoxChange.Set(media),
            Bleed = Moved(page, PdfName.BleedBox, matrix, media, clipped),
            Trim = Moved(page, PdfName.TrimBox, matrix, media, clipped),
            Art = Moved(page, PdfName.ArtBox, matrix, media, clipped),
            DropsUserUnit = page.Dictionary.ContainsKey(PdfName.UserUnit),
            Matrix = matrix,
            Clip = isWhole ? null : matrix.Inverse().Apply(drawn),
            Seen = isWhole ? null : visible,
            Clipped = string.Join(", ", clipped),
        };
    }

    private static PageGeometryChange Cropped(PdfPage page, PdfCropArea area)
    {
        var box = area switch
        {
            PdfCropRectangle { Box: var rectangle } => rectangle,
            PdfCropMargins margins => WithoutMargins(page, margins),
        };

        if (box?.IntersectionWith(page.MediaBox) is not { } crop)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The area leaves nothing of the page at index {page.Index}."), nameof(area));
        }

        return new PageGeometryChange
        {
            Media = Explicit(page),
            Crop = PdfBoxChange.Set(crop),
            Clipped = Covers(crop, box.Value) ? "" : "/CropBox",
        };
    }

    /// <summary>Gives what is left of the visible page once its margins are taken as its reader sees them; null for nothing.</summary>
    private static PdfRectangle? WithoutMargins(PdfPage page, PdfCropMargins margins)
    {
        var display = Display(page);
        var shown = display.Apply(page.CropBox);
        var (left, bottom, right, top) = (margins.Left, margins.Bottom, shown.Right - margins.Right, shown.Top - margins.Top);

        // Compared before a rectangle is made of them, which would put its corners in order.
        return left < right && bottom < top ? display.Inverse().Apply(new PdfRectangle(left, bottom, right, top)) : null;
    }

    private static PageGeometryChange WithBoxes(PdfPage page, bool inheritsCrop, PdfPageBoxChanges boxes)
    {
        var (media, written) = boxes.Media switch
        {
            PdfGivenBox { Box: var given } => (given, boxes.Media),
            PdfKeptBox or PdfRemovedBox => (page.MediaBox, Explicit(page)),
        };
        var clipped = new List<string>();
        var crop = Set(boxes.Crop, PdfName.CropBox, page.Values.CropBox);
        return new PageGeometryChange
        {
            Media = written,

            // A crop box taken away from the page alone would leave it the one its node gives it: the media box says there is none.
            Crop = crop is PdfRemovedBox && inheritsCrop ? PdfBoxChange.Set(media) : crop,
            Bleed = Set(boxes.Bleed, PdfName.BleedBox, page.Dictionary.GetRaw(PdfName.BleedBox)),
            Trim = Set(boxes.Trim, PdfName.TrimBox, page.Dictionary.GetRaw(PdfName.TrimBox)),
            Art = Set(boxes.Art, PdfName.ArtBox, page.Dictionary.GetRaw(PdfName.ArtBox)),
            Clipped = string.Join(", ", clipped),
        };

        PdfBoxChange Set(PdfBoxChange change, PdfName key, PdfObject? raw) => change switch
        {
            PdfRemovedBox => PdfBoxChange.Remove,
            PdfGivenBox { Box: var given } => PdfBoxChange.Set(Within(given, key, media, clipped) ?? throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The /{key.Value} given has nothing in common with the media box of the page at index {page.Index}."),
                nameof(boxes))),

            // Kept as it is written where the media box holds it.
            PdfKeptBox => PdfPage.Box(raw) is not { } kept || Covers(media, kept) ? change : Written(Within(kept, key, media, clipped)),
        };
    }

    /// <summary>Gives a page whose every box, and whose content, follow <paramref name="matrix"/>, looking the same.</summary>
    private static PageGeometryChange Followed(PdfPage page, PageMatrix matrix, bool dropsUserUnit)
    {
        Check(page, matrix);
        var media = matrix.Apply(page.MediaBox);

        if (media.IsEmpty)
        {
            // Scaled below what a double holds: a page has a media box that covers an area.
            throw TooFar(page);
        }

        var clipped = new List<string>();
        return new PageGeometryChange
        {
            Media = PdfBoxChange.Set(media),
            Crop = PdfPage.Box(page.Values.CropBox) is null ? PdfBoxChange.Keep : Written(matrix.Apply(page.CropBox)),
            Bleed = Moved(page, PdfName.BleedBox, matrix, media, clipped),
            Trim = Moved(page, PdfName.TrimBox, matrix, media, clipped),
            Art = Moved(page, PdfName.ArtBox, matrix, media, clipped),
            DropsUserUnit = dropsUserUnit,
            Matrix = matrix,
            Clipped = string.Join(", ", clipped),
        };
    }

    /// <summary>Gives the change to a box worked out: taken away where nothing is left of it.</summary>
    private static PdfBoxChange Written(PdfRectangle? box) => box is { IsEmpty: false } left ? PdfBoxChange.Set(left) : PdfBoxChange.Remove;

    /// <summary>Gives a box the page does not inherit once moved, within the media box; nothing where the page has none.</summary>
    private static PdfBoxChange Moved(PdfPage page, PdfName key, PageMatrix matrix, PdfRectangle media, List<string> clipped) =>
        PdfPage.Box(page.Dictionary.GetRaw(key)) is { } box ? Written(Within(matrix.Apply(box), key, media, clipped)) : PdfBoxChange.Keep;

    /// <summary>Gives <paramref name="box"/> within <paramref name="media"/>, null for nothing, and notes its key when it was cut.</summary>
    private static PdfRectangle? Within(PdfRectangle box, PdfName key, PdfRectangle media, List<string> clipped)
    {
        if (Covers(media, box))
        {
            return box;
        }

        clipped.Add("/" + key.Value);
        return box.IntersectionWith(media);
    }

    /// <summary>Gives the media box readers assume, written, for a page that has none.</summary>
    private static PdfBoxChange Explicit(PdfPage page) => PdfPage.Box(page.Values.MediaBox) is null ? PdfBoxChange.Set(page.MediaBox) : PdfBoxChange.Keep;

    private static bool Covers(PdfRectangle outer, PdfRectangle inner) =>
        inner.Left >= outer.Left - Tolerance && inner.Bottom >= outer.Bottom - Tolerance &&
        inner.Right <= outer.Right + Tolerance && inner.Top <= outer.Top + Tolerance;

    /// <summary>Determines whether the file gives each of the page's boxes from its lower left corner to its upper right one.</summary>
    private static bool IsUpright(PdfPage page) =>
        Upright(page.Values.MediaBox) && Upright(page.Values.CropBox) && Upright(page.Dictionary.GetRaw(PdfName.BleedBox)) &&
        Upright(page.Dictionary.GetRaw(PdfName.TrimBox)) && Upright(page.Dictionary.GetRaw(PdfName.ArtBox));

    private static bool Upright(PdfObject? raw) =>
        PdfPage.Box(raw) is not { } box || (raw.AsArray() is { } array && array[0].AsNumber() == box.Left && array[1].AsNumber() == box.Bottom);

    /// <summary>Gives the transformation from a page's own units to what its reader sees; refused where it lies past what can be written.</summary>
    private static PageMatrix Display(PdfPage page)
    {
        var visible = page.CropBox;
        var farthest = Math.Max(Math.Max(Math.Abs(visible.Left), Math.Abs(visible.Right)), Math.Max(Math.Abs(visible.Bottom), Math.Abs(visible.Top)));

        // The corners too: the matrix of a page at the origin says nothing of them, and they would be held to the largest number.
        return ContentNumber.IsWritable(farthest * page.UserUnit) ? PageMatrix.ToDisplay(visible, page.Rotate, page.UserUnit) : throw TooFar(page);
    }

    /// <summary>Refuses a matrix whose numbers cannot be written, or would be written as 0.</summary>
    private static void Check(PdfPage page, PageMatrix matrix)
    {
        // Ten decimals are written of what multiplies a coordinate: six of them at least are left of a scale this small.
        const double Smallest = 1e-4;

        if (!(matrix.Scale is >= Smallest and <= 1 / Smallest && IsWritable(matrix)))
        {
            throw TooFar(page);
        }
    }

    private static bool IsWritable(PageMatrix matrix) => ContentNumber.IsWritable(matrix.E) && ContentNumber.IsWritable(matrix.F);

    private static InvalidOperationException TooFar(PdfPage page) => new(string.Create(
        CultureInfo.InvariantCulture, $"The page at index {page.Index}, of {page.MediaBox}, is too large or too small for this change: leave it out with Pages.Only."));

    // ---- The document ----

    /// <summary>Works out what becomes of each page, given with whether a node above it has a crop box, then writes them.</summary>
    private void Change(Func<PdfPage, bool, PageGeometryChange> plan)
    {
        _document.SettleIndex();
        var pages = _document.Pages;
        var list = pages.Listed();
        var changes = new Dictionary<PdfObjectId, (int Index, PageGeometryChange Change)>();
        var transforms = new Dictionary<int, (PageTransform Transform, PdfRectangle? Seen)>(SeededComparer.Instance);
        var catalog = (_document.Trailer.GetRaw(PdfName.Root) as PdfReference)?.Id.Number;

        foreach (var index in Indexes(list))
        {
            var page = pages[PdfPageIndex.Create(index)];

            if (page.Id is not { } id || id.Number == catalog || _document.GetObject(id) is not PdfDictionary)
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The page at index {index} is no page object of its own, and cannot be changed alone: repair the document's page tree first, or leave it out with Pages.Only."));
            }

            // A page the tree lists twice, which no valid file writes, changes once.
            if (!changes.ContainsKey(id) && plan(page, list[index].Node >= 0 && list.NodeAt(list[index].Node).CropBox >= 0) is { Changes: true } change)
            {
                changes.Add(id, (index, change));

                if (change.Draws)
                {
                    // One with the changes before it: whatever their number, one matrix goes before the content.
                    var before = _document.Changes?.PageEdits.GetValueOrDefault(id.Number) ?? PageEdit.None;
                    var transform = before.Transform.Then(change.Matrix, change.Clip);
                    Check(page, transform.Matrix);
                    transforms.Add(id.Number, (transform, before.Transform.Within(before.Seen, change.Seen)));
                }
            }
        }

        if (changes.Count == 0)
        {
            return;
        }

        var moves = new Dictionary<PdfObjectId, PageMove>();

        foreach (var (id, (index, change)) in changes)
        {
            if (change.Matrix != PageMatrix.Identity)
            {
                moves.Add(id, new PageMove(index, change.Matrix, pages.InheritedResources(list, index)));
            }
        }

        // One edit, however many objects: undone whole when a limit, or the numbers of objects, stop it half-way.
        var mark = _document.MarkChanges();

        try
        {
            foreach (var (id, (index, change)) in changes)
            {
                Write(id, index, change);
            }

            _document.Changes!.Note(PageChanges.Geometry);

            foreach (var (page, (transform, seen)) in transforms)
            {
                _document.Transform(page, transform, seen);
            }

            if (moves.Count > 0)
            {
                new PageCoordinateMover(_document, list, moves).Move();
            }
        }
        catch
        {
            _document.RestoreChanges(mark);
            throw;
        }
    }

    private IEnumerable<int> Indexes(PageList list) => _pages switch
    {
        ChangedPages.Every => Enumerable.Range(0, list.Count),
        ChangedPages.Named { Ids: var ids } => Named(list, ids),
    };

    private static List<int> Named(PageList list, PdfObjectId[] ids)
    {
        var named = new HashSet<PdfObjectId>(ids);
        var indexes = new List<int>(ids.Length);

        for (var index = 0; index < list.Count; index++)
        {
            if (named.Remove(list[index].Id))
            {
                indexes.Add(index);
            }
        }

        return named.Count == 0
            ? indexes
            : throw new InvalidOperationException("A page named was removed from the document since: name the pages again.");
    }

    private void Write(PdfObjectId id, int index, PageGeometryChange change)
    {
        var page = ((PdfDictionary)_document.GetObject(id)!).Clone();
        Write(page, PdfName.MediaBox, change.Media);
        Write(page, PdfName.CropBox, change.Crop);
        Write(page, PdfName.BleedBox, change.Bleed);
        Write(page, PdfName.TrimBox, change.Trim);
        Write(page, PdfName.ArtBox, change.Art);

        if (change.DropsUserUnit)
        {
            _ = page.Remove(PdfName.UserUnit);
        }

        if (change.Unrotates)
        {
            // Written, rather than taken away: the page would have its node's.
            page.Set(PdfName.Rotate, PdfInteger.Create(0));
        }

        _document.SetObject(id, page);

        if (change.Clipped.Length > 0)
        {
            _document.Report(new PdfOperationEntry(
                PdfOperationCode.BoxClipped, $"{change.Clipped} passed the media box: cut to it, or taken away where nothing was left.", PdfPageIndex.Create(index), id));
        }
    }

    private static void Write(PdfDictionary page, PdfName key, PdfBoxChange change)
    {
        switch (change)
        {
            case PdfKeptBox:
                break;

            case PdfRemovedBox:
                _ = page.Remove(key);
                break;

            case PdfGivenBox { Box: var box }:
                page.Set(key, new PdfArray([
                    PageCoordinateMover.Coordinate(box.Left),
                    PageCoordinateMover.Coordinate(box.Bottom),
                    PageCoordinateMover.Coordinate(box.Right),
                    PageCoordinateMover.Coordinate(box.Top)]));
                break;
        }
    }
}
