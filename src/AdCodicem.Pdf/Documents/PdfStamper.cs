using System.ComponentModel;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Documents;

/// <summary>Puts marks on the pages of existing documents, under the options it was built with (<see cref="IPdfStamper"/>).</summary>
/// <remarks>
/// A stamper holds its options and the registry of its fonts, which do not change, so one instance serves any number of threads and
/// can be registered as a singleton. A document it marks belongs to one thread at a time.
/// </remarks>
/// <example>
/// <code>
/// using var document = new PdfReader().Open("report.pdf");
/// new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Build());
/// document.Save("report-stamped.pdf");
/// </code>
/// </example>
public sealed class PdfStamper : IPdfStamper
{
    private readonly Lazy<PdfFontRegistry> _fonts;

    /// <summary>Initializes a stamper.</summary>
    /// <param name="fonts">The fonts marks are drawn with, beside the 14 standard ones; those of <see cref="PdfFontRegistryOptions.Default"/> when null.</param>
    /// <param name="options">How marks are put on documents; <see cref="PdfStampOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfStamper(IPdfFontRegistry? fonts = null, PdfStampOptions? options = null)
    {
        Options = options ?? PdfStampOptions.Default;
        _fonts = fonts switch
        {
            null => new Lazy<PdfFontRegistry>(static () => new PdfFontRegistry()),
            PdfFontRegistry registry => new Lazy<PdfFontRegistry>(registry),
            _ => throw new ArgumentException("The registry is not one the library made: a mark embeds the fonts of a PdfFontRegistry.", nameof(fonts)),
        };
    }

    /// <summary>Initializes a stamper with the options <paramref name="configure"/> builds, whose marks are drawn with the fonts of <see cref="PdfFontRegistryOptions.Default"/>.</summary>
    /// <param name="configure">Sets how marks are put on documents, from <see cref="PdfStampOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfStamper(Action<PdfStampOptionsBuilder> configure)
        : this(options: PdfStampOptionsBuilder.Apply(PdfStampOptions.Default, configure))
    {
    }

    /// <summary>Initializes a stamper with the options <paramref name="configure"/> builds.</summary>
    /// <param name="fonts">The fonts marks are drawn with, beside the 14 standard ones.</param>
    /// <param name="configure">Sets how marks are put on documents, from <see cref="PdfStampOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry.</exception>
    public PdfStamper(IPdfFontRegistry fonts, Action<PdfStampOptionsBuilder> configure)
        : this(fonts ?? throw new ArgumentNullException(nameof(fonts)), PdfStampOptionsBuilder.Apply(PdfStampOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfStampOptions Options { get; }

    /// <inheritdoc/>
    public void Stamp(IPdfDocument document, PdfStamp stamp)
    {
        var marked = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(stamp);
        StampForms.Check(marked, stamp);
        Put(marked, stamp, stamp.Pages, judge => StampForms.Bring(marked, stamp, judge));
    }

    /// <inheritdoc/>
    public void Draw(IPdfDocument document, PdfPageIndex page, Action<IPdfCanvas> draw, PdfMarkDepth depth = PdfMarkDepth.Over)
    {
        var marked = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(draw);

        if (!Enum.IsDefined(depth))
        {
            throw new ArgumentOutOfRangeException(nameof(depth), depth, "The value is not a depth.");
        }

        var fonts = _fonts.Value;
        marked.Pages.Mark([page.Value], static _ => MarkForm.Content, _ =>
        {
            marked.Claims.Settle(marked.Claims.JudgeOf(Options.Conformance), draws: true);
            return before => new PageEdit.PlacedDrawing(before, draw, depth, fonts, Options.Conformance);
        });
    }

    /// <inheritdoc/>
    // Here as well as on the interface: a caller that holds the class would otherwise compile an async lambda as an Action.
    [Obsolete("A page is drawn at once: await the data before the call, then draw.", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Draw(IPdfDocument document, PdfPageIndex page, Func<IPdfCanvas, Task> draw, PdfMarkDepth depth = PdfMarkDepth.Over) =>
        throw new NotSupportedException("A page is drawn at once: await the data before the call, then draw.");

    /// <inheritdoc/>
    public void Stamp(IPdfDocument document, PdfHeaderFooter headerFooter)
    {
        var marked = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(headerFooter);
        Put(marked, headerFooter, headerFooter.Pages, static _ => PageEdit.BroughtForms.None, headerFooter.SkipFirstPage);
    }

    /// <inheritdoc/>
    public IReadOnlyList<PdfStampedPiece> Stamp(IPdfDocument document, PdfExhibitStamp exhibit, IReadOnlyList<PdfPiece> pieces)
    {
        var marked = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(exhibit);
        ArgumentNullException.ThrowIfNull(pieces);
        var given = pieces.ToArray();

        return Array.IndexOf(given, null) < 0
            ? marked.Pages.Stamp(exhibit, given, _fonts.Value, Options)
            : throw new ArgumentException("A piece is null.", nameof(pieces));
    }

    /// <summary>Puts <paramref name="mark"/> on the pages <paramref name="pages"/> names, with what <paramref name="bring"/> brings of other files.</summary>
    private void Put(PdfDocument marked, PdfMark mark, PdfPageSelection pages, Func<ClaimJudge, PageEdit.BroughtForms> bring, bool skipFirst = false)
    {
        var fonts = _fonts.Value;
        var judge = ClaimJudge.None;
        var form = MarkForm.Content;
        marked.Pages.Mark(
            pages,
            named =>
            {
                // Before anything is changed or brought: a mark refused leaves nothing in the document.
                marked.ThrowIfMarkedAs(mark.Id, named.Span);
                judge = marked.Claims.JudgeOf(Options.Conformance);
                judge.Judge(mark);
                return form = MarkLayers.Judge(marked, mark, judge);
            },
            named =>
            {
                var forms = MarkLayers.Bring(marked, mark, form, bring(judge));

                // Before the annotations: what they are in the structure follows the claims that are left.
                marked.Claims.Settle(judge, draws: judge.Removes && PageEdit.Draws(mark));
                var annotations = MarkAnnotations.Put(marked, mark, form, forms.Groups, named.Span);
                return before => new PageEdit.PlacedMark(before, mark, forms, fonts, Options.Conformance, PageNumbers.None, PiecePages.None, annotations);
            },
            mark,
            Options.ReplacesMarks,
            skipFirst);
    }

    /// <inheritdoc/>
    public PdfBatesRange Number(IPdfDocument document, PdfBatesNumbering numbering, PdfBatesNumber first)
    {
        var marked = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(numbering);
        return marked.Pages.Number(numbering, first, _fonts.Value, Options.Conformance, Options.ReplacesMarks);
    }

    /// <inheritdoc/>
    public IReadOnlyList<PdfPlacedMark> Find(IPdfDocument document) => PdfDocument.Of(document).Pages.FindMarks();

    /// <inheritdoc/>
    public int Remove(IPdfDocument document, PdfMarkId mark) => PdfDocument.Of(document).Pages.Unmark(mark);
}
