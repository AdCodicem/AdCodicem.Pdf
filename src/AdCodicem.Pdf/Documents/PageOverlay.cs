using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Brings a page of another document into a document, as a form XObject its pages then draw over or under their content (M09): a
/// letterhead, a "COPIE" sheet, an image made a page.
/// </summary>
/// <remarks>
/// <para>
/// <b>In the change set.</b> The form and what it leads to are copied as pages inserted are (<see cref="PageInsertion"/>): recorded at
/// once, once all are, so that a refusal leaves the document as it was, and written by the save in either mode. Their streams' data
/// stays in the source, which must stay open until the document is saved (<see cref="PdfChangeSet.Sources"/>).
/// </para>
/// <para>
/// <b>What comes with it.</b> What <see cref="PageForms"/> keeps of the page, and, where its document has layers, those layers, with
/// the visibility it gives them (<see cref="OptionalContentMerge"/>): a layer no catalog lists is shown, one its document hides too.
/// The page's annotations stay behind, reported; so does its logical structure, the form being drawn as an artifact.
/// </para>
/// <para>
/// <b>Written once.</b> A page brought again is the same form, and what pages of one source share — a font, an image, a layer —
/// is shared by their forms, as long as neither document's objects changed since (<see cref="Shared"/>).
/// </para>
/// </remarks>
internal static class PageOverlay
{
    /// <summary>The part of the operation the entries about the source name: the document drawn on is the first, as in an insertion.</summary>
    private const int Part = 1;

    private const string Operation = "page's import";

    /// <summary>
    /// The least and the most a page brought is wide or high, in points: a page is 3 to 14,400 units of its own, and a million of a
    /// point or three hundred thousand kilometers is no paper's. Past them, what is computed of a size may be no number a file holds.
    /// </summary>
    private const double LeastSide = 1e-6;
    private const double MostSide = 1e12;

    /// <summary>What an image is made a page with, to be drawn at a size of the caller's.</summary>
    private static readonly PdfImagePageOptions s_trueSize = new() { PageSize = PdfImagePageSize.TrueSize };

    /// <summary>Brings page <paramref name="index"/> of <paramref name="source"/> into <paramref name="document"/>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="source">The document of the page.</param>
    /// <param name="index">The page's index.</param>
    /// <param name="carried">Receives what comes with it.</param>
    /// <returns>The form, named by a reference of <paramref name="document"/>'s.</returns>
    /// <exception cref="PdfEncryptedException">Either document is encrypted.</exception>
    /// <exception cref="PdfLimitExceededException">What the page holds passes a guard, and would be brought cut.</exception>
    /// <exception cref="InvalidOperationException">
    /// Either document is being read or saved, or was edited meanwhile, from a callback; or the page's document has layers, and the
    /// document's trailer names no catalog to list them; or the page's size is no page's.
    /// </exception>
    public static PageForm Bring(PdfDocument document, PdfDocument source, int index, List<PageEdit.Carried>? carried = null) =>
        Bring(document, source, index, static cause => $"in the document of a page drawn on this one, {cause}", carried);

    /// <summary>Brings it, what makes a save raise the version it writes being said by <paramref name="said"/>, given what needs it in <paramref name="source"/>.</summary>
    private static PageForm Bring(PdfDocument document, PdfDocument source, int index, Func<string, string> said, List<PageEdit.Carried>? carried)
    {
        if (document.IsEncrypted || source.IsEncrypted)
        {
            throw new PdfEncryptedException("A document is encrypted: a page brought from one into the other needs the file key to write its strings and streams back, which the library cannot use yet.");
        }

        // Before anything a save under way, from whose callback or drawing this may come, would miss.
        document.ThrowIfBusy(Operation);
        document.SettleIndex();
        source.SettleIndex();
        var known = document.Changes?.Overlays;

        if (known?.LayersOf(source) is { } listed && !Lists(document, listed))
        {
            // The caller gave the catalog other layers since: a page brought before would show what its document hides.
            known = null;
        }

        if (known?.Of(source) is { } held && held.TryGetValue(index, out var brought))
        {
            carried?.Add(brought.Carried);
            return brought.Form;
        }

        // What a page refused half way had copied is in no change set: only one brought whole gives back what they share.
        document.Changes?.ReleaseOverlays();
        var state = document.ChangeState;
        var shared = known ?? new Shared();
        var entries = new List<PdfOperationEntry>();
        var monitor = new OperationMonitor(CancellationToken.None);
        var sink = new ChangeSetOutput(document, Math.Max(2, document.Reader.Guard.Bound(PdfLimit.NestingDepth)));
        var buffer = ArrayPool<byte>.Shared.Rent(DocumentRewriter.CopyBufferLength);
        var started = 0;
        var walked = 0;
        var reading = false;
        PageForm form;
        (int Version, string Cause) need;
        KeyValuePair<PdfObjectId, PdfObjectId>[] layers;
        (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural) sets;

        try
        {
            document.Reader.BeginOperation(monitor);
            reading = true;
            document.Reader.BeginWalk("overlay");
            PageAssemblyWriter.Begin(source, monitor, ref started, ref walked);
            need = VersionNeed.Of(source).Under(needsPdf15: false);
            sets = shared.SetsOf(source) ?? PageAssemblyWriter.Sets(source, source.Pages.Listed());
            (form, layers) = Copy(document, source, index, shared, sets, sink, entries, buffer);
            DocumentRewriter.ThrowIfCut(source.Reader, source.Reader.WalkCutsAtBegin);
        }
        finally
        {
            PageAssemblyWriter.End([source], started, walked);

            if (reading)
            {
                document.Reader.EndWalk();
                document.Reader.EndOperation();
            }

            ArrayPool<byte>.Shared.Return(buffer);
        }

        if (form.Target is not null && !(form.Width is >= LeastSide and <= MostSide && form.Height is >= LeastSide and <= MostSide))
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"The page a stamp draws is {form.Width:R} by {form.Height:R} points, as its file says: no page has such a size, and it cannot be drawn at one."));
        }

        if (document.ChangeState != state)
        {
            throw new InvalidOperationException(
                "The document changed while a page was brought into it: the edit was made while it was read, from a callback. Nothing was brought.");
        }

        var before = document.Catalog?.GetRaw(OptionalContentMerge.OCProperties);
        sink.Commit();
        document.Changes?.ListLayers(before, document.Catalog?.GetRaw(OptionalContentMerge.OCProperties));
        var with = new PageEdit.Carried(
            [.. entries],
            (need.Version, said(need.Cause)),
            [source, .. source.Changes?.Sources() ?? []],
            Array.ConvertAll(layers, static layer => layer.Value));
        document.Carry(with);
        carried?.Add(with);
        shared.Add(source, index, (form, with), layers, sets);
        document.KeepOverlay(form.Target, shared);
        return form;
    }

    /// <summary>
    /// Brings the image <paramref name="source"/> names, the first of a file of several, as a page as large as it, however small or large that is,
    /// which holds the bytes of its file (<see cref="ImageDocument"/>).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="source">The image's file.</param>
    /// <param name="sized">Whether the caller gives the size it is drawn at: one it was assumed to have is not reported.</param>
    /// <param name="opened">Receives what holds the image's file open, from which the saves read its data; nothing where it is refused.</param>
    /// <param name="judge">What judges it by what the document claims, before anything of it is brought.</param>
    /// <param name="carried">Receives what comes with it.</param>
    /// <returns>The form.</returns>
    /// <exception cref="PdfConformanceException">It breaks a claim, and the policy refuses it.</exception>
    /// <exception cref="PdfImageException">The file is no image the library makes a page of.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="PdfLimitExceededException">The image passes a guard of the document's.</exception>
    /// <exception cref="InvalidOperationException">The factory gave no stream, or one that does not read and seek; or <see cref="Bring(PdfDocument, PdfDocument, int, List{PageEdit.Carried}?)"/> throws it.</exception>
    public static PageForm BringImage(PdfDocument document, PdfImageSource source, bool sized, List<PdfDocument> opened, ClaimJudge judge, List<PageEdit.Carried>? carried = null)
    {
        document.ThrowIfBusy(Operation);

        if (document.Changes?.Overlays?.ImageOf(source) is { } known)
        {
            judge.Image(known.Document);

            // The same bytes, as a source gives each time: what was said of them is not said again.
            Report(document, known, sized, carried);
            return Bring(document, known.Document, 0, OfImage, carried);
        }

        var image = ImageDocument.Open(source, s_trueSize, document.Options.Limits, default, isDrawn: true);
        PageForm form;

        try
        {
            judge.Image(image.Document);
            form = Bring(document, image.Document, 0, OfImage, carried);
        }
        catch
        {
            image.Document.Dispose();
            throw;
        }

        opened.Add(image.Document);
        var held = new Shared.Image(image.Document, Said(image, isAssumed: false), Said(image, isAssumed: true));
        document.Changes!.Overlays!.Add(source, held);
        Report(document, held, sized, carried);
        return form;
    }

    /// <summary>Says that an image needs a version: the document it is made a page of is the library's own, and no caller knows of it.</summary>
    private static string OfImage(string cause) => "an image drawn on a page";

    /// <summary>Gives what was found in an image, but the resolution assumed for it, or that alone.</summary>
    private static PageEdit.Carried Said(ImageDocument image, bool isAssumed) => new(
        [.. image.Findings.Where(finding => finding.Code == PdfOperationCode.ImageResolutionAssumed == isAssumed).Select(static finding => new PdfOperationEntry(finding.Code, finding.Message, Part: Part))],
        null,
        [],
        []);

    /// <summary>Reports what was found in an image, once for all the stamps that draw it, but the resolution assumed for one drawn at a size of the caller's.</summary>
    private static void Report(PdfDocument document, Shared.Image image, bool sized, List<PageEdit.Carried>? carried)
    {
        foreach (var with in sized ? [image.Found] : new[] { image.Found, image.Assumed })
        {
            document.Carry(with);
            carried?.Add(with);
        }
    }

    private static (PageForm Form, KeyValuePair<PdfObjectId, PdfObjectId>[] Layers) Copy(
        PdfDocument document, PdfDocument source, int index, Shared shared, (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural) sets, ChangeSetOutput sink, List<PdfOperationEntry> entries, byte[] buffer)
    {
        var list = source.Pages.Listed();
        using var copier = new PdfObjectCopier(source, source.Reader, sink, objectStreams: false, [], sets.All, sets.Structural, shared.Index);

        // The form's content is no part of the document's structure.
        copier.UseStructureKeys(StructureMerge.NoKeys.Instance);

        if (list.Count > 1)
        {
            // A dictionary the pages share names what every page shows.
            copier.Prune(entries, Part);
        }

        // Before the page, whose content names the layers.
        var layers = shared.LayersOf(source);

        if (layers is not null)
        {
            foreach (var (from, to) in layers)
            {
                copier.Premap(from, to);
            }
        }
        else
        {
            layers = MergeLayers(document, source, copier, sink, shared.Index, entries, buffer);
        }

        var page = source.Pages[(PdfPageIndex)index];
        var form = new PageForms(copier, source.Reader.Guard, entries, Part).Write(page, buffer);
        Settle(copier, buffer);

        if (page.Dictionary.GetArray(PdfName.Annots) is { Count: > 0 and var count })
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.ImposedAnnotationsDropped,
                string.Create(CultureInfo.InvariantCulture, $"The page at index {index}, drawn on another document's, lists {count} annotations, its links included: they are no part of what it draws, and were left behind."),
                page.Index,
                Part: Part));
        }

        return (form.Target is { } target ? form with { Target = new PdfFormReference(document.ReferenceTo(target.Reference.Id)) } : form, layers);
    }

    /// <summary>Lists the source's layers in the document's catalog, beside its own, and gives the object each became.</summary>
    private static KeyValuePair<PdfObjectId, PdfObjectId>[] MergeLayers(
        PdfDocument document, PdfDocument source, PdfObjectCopier copier, ChangeSetOutput sink, Dictionary<ObjectKey, PdfObjectId> index, List<PdfOperationEntry> entries, byte[] buffer)
    {
        if (source.Catalog is not { } from || from.GetDictionary(OptionalContentMerge.OCProperties) is not { } properties
            || properties.GetArray(OptionalContentMerge.OCGs) is not { } groups || !groups.Any(static group => group.Resolve() is PdfDictionary))
        {
            return [];
        }

        if (document.Trailer.GetRaw(PdfName.Root) is not PdfReference { Id: var catalogId } || document.Catalog is not { } catalog)
        {
            throw new InvalidOperationException(
                "The trailer's /Root is no reference to a catalog dictionary: the layers of the page brought could not be listed there, and one its document hides would show.");
        }

        var merge = new OptionalContentMerge();
        var built = new CatalogOutput(sink, objectStreams: false, new PageInsertion.Pages(document.Pages.Listed(), [], 0), entries, AssemblySettings.Default);

        var onto = new CatalogSource(0, 0, IsBase: true, document, catalog, [], 0, InPlace: true);
        var brought = new CatalogSource(1, 1, IsBase: false, source, from, [], 0, Origin: 1);
        merge.Analyze(onto, built);
        merge.Analyze(brought, built);

        using (var own = new PdfObjectCopier(document, document.Reader, sink, objectStreams: false, [], [], [], index) { InPlace = true })
        {
            merge.Collect(new CatalogPart(onto, own, buffer), built);
            Settle(own, buffer);
        }

        merge.Collect(new CatalogPart(brought, copier, buffer), built);
        Settle(copier, buffer);
        merge.Write(built);

        var written = catalog.Clone();
        written.Set(OptionalContentMerge.OCProperties, built.Catalog.GetRaw(OptionalContentMerge.OCProperties)!);
        sink.WriteObject(catalogId, written, BalancedPageTree.OwnNumbers.Instance);

        var layers = new List<KeyValuePair<PdfObjectId, PdfObjectId>>();

        foreach (var group in groups)
        {
            if (group is PdfReference reference && copier.TryMap(reference, out var target))
            {
                layers.Add(new(reference.Id, target));
            }
        }

        return [.. layers];
    }

    /// <summary>Gives whether the document's catalog lists every one of <paramref name="layers"/>.</summary>
    private static bool Lists(PdfDocument document, KeyValuePair<PdfObjectId, PdfObjectId>[] layers)
    {
        if (layers.Length == 0)
        {
            return true;
        }

        var listed = new HashSet<PdfObjectId>();

        foreach (var group in document.Catalog?.GetDictionary(OptionalContentMerge.OCProperties)?.GetArray(OptionalContentMerge.OCGs) ?? [])
        {
            if (group is PdfReference reference)
            {
                _ = listed.Add(reference.Id);
            }
        }

        return Array.TrueForAll(layers, layer => listed.Contains(layer.Value));
    }

    /// <summary>Writes the streams the copy met: their data is not read, only held (<see cref="ChangeSetOutput"/>).</summary>
    private static void Settle(PdfObjectCopier copier, byte[] buffer)
    {
        var settling = copier.Settle(buffer, flush: false, default);
        Debug.Assert(settling.IsCompleted, "Nothing written into a change set waits.");
        settling.GetAwaiter().GetResult();
    }

    /// <summary>What the pages brought into a document so far have in common, for the next to share.</summary>
    /// <remarks>
    /// One belongs to one change set, which lets go of it where an edit changes an object a page brought
    /// (<see cref="PdfChangeSet.Record"/>), and where a stamp is refused half way: what is brought next is written again, whole. A source
    /// edited since is brought from anew.
    /// </remarks>
    internal sealed class Shared
    {
        /// <summary>What was brought of each document, as it was last.</summary>
        private readonly Dictionary<PdfDocument, Source> _sources = new(ReferenceEqualityComparer.Instance);

        /// <summary>The images brought of files, by the full path of each.</summary>
        private readonly Dictionary<string, Image> _files = new(StringComparer.Ordinal);

        /// <summary>
        /// The images brought of streams, by the source itself: two delegates .NET holds equal may give two files, a lambda in a loop over the
        /// variable the loop changes.
        /// </summary>
        private readonly ConditionalWeakTable<PdfStreamFactory, Image> _streams = [];

        /// <summary>Gives the image <paramref name="source"/> gave; null where none was brought.</summary>
        public Image? ImageOf(PdfImageSource source) => source switch
        {
            PdfFilePath file => _files.GetValueOrDefault(Path.GetFullPath(file.Path)),
            PdfStreamFactory streams => _streams.TryGetValue(streams, out var image) ? image : null,
            null => null,
        };

        /// <summary>Adds an image brought, in place of one its source's own factory brought meanwhile.</summary>
        public void Add(PdfImageSource source, Image image)
        {
            switch (source)
            {
                case PdfFilePath file:
                    _files[Path.GetFullPath(file.Path)] = image;
                    break;
                case PdfStreamFactory streams:
                    _streams.AddOrUpdate(streams, image);
                    break;
                case null:
                    break;
            }
        }

        /// <summary>Gets the objects brought that may be shared, by what they hold.</summary>
        public Dictionary<ObjectKey, PdfObjectId> Index { get; } = new(SeededComparer.Instance);

        /// <summary>Gives the forms <paramref name="source"/>'s pages became, with what came with each, by the page's index; null for none.</summary>
        public Dictionary<int, (PageForm Form, PageEdit.Carried Carried)>? Of(PdfDocument source) => Find(source)?.Forms;

        /// <summary>Gives the object each layer of <paramref name="source"/> became; null where no page of it was brought.</summary>
        public KeyValuePair<PdfObjectId, PdfObjectId>[]? LayersOf(PdfDocument source) => Find(source)?.Layers;

        /// <summary>Gives the pages of <paramref name="source"/> and the nodes of its tree, which each page brought would list again; null where none was.</summary>
        public (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural)? SetsOf(PdfDocument source) => Find(source)?.Sets;

        /// <summary>Adds a page brought.</summary>
        public void Add(PdfDocument source, int index, (PageForm Form, PageEdit.Carried Carried) form, KeyValuePair<PdfObjectId, PdfObjectId>[] layers, (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural) sets)
        {
            if (Find(source) is not { } held)
            {
                _sources[source] = held = new Source(source.ChangeState, layers, sets, new Dictionary<int, (PageForm Form, PageEdit.Carried Carried)>(SeededComparer.Instance));
            }

            held.Forms.Add(index, form);
        }

        private Source? Find(PdfDocument source) => _sources.TryGetValue(source, out var held) && held.State == source.ChangeState ? held : null;

        /// <summary>An image brought.</summary>
        /// <param name="Document">The document written around it, which stays open for the saves.</param>
        /// <param name="Found">What was found in it.</param>
        /// <param name="Assumed">What is said of the resolution assumed for it.</param>
        public sealed record Image(PdfDocument Document, PageEdit.Carried Found, PageEdit.Carried Assumed);

        private sealed record Source(long State, KeyValuePair<PdfObjectId, PdfObjectId>[] Layers, (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural) Sets, Dictionary<int, (PageForm Form, PageEdit.Carried Carried)> Forms);
    }
}
