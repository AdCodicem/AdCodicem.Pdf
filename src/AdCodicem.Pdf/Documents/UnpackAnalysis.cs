using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The analysis of one unpacking (<see cref="PdfUnpacker.Analyze"/>): each member told apart by its first bytes, a PDF opened
/// and made a part, a portfolio nested in it walked in turn, any other file attached.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a file cannot make grow.</b> The nested portfolios are walked with a stack of their own, to
/// <see cref="PdfUnpackOptions.MaxNestingDepth"/>; the PDF members opened are counted against
/// <see cref="PdfUnpackOptions.MaxMembers"/>, and the bytes decoded against <see cref="PdfUnpackOptions.MaxScratchLength"/>. An
/// embedded file many members name is told apart, decoded, and refused, once.
/// </para>
/// <para>
/// <b>No member is lost.</b> One that gives no page, whatever the reason, is attached to the volume as its portfolio holds it.
/// </para>
/// </remarks>
internal sealed class UnpackAnalysis : IDisposable
{
    /// <summary>How far into a file its <c>%PDF-</c> is looked for, as Acrobat does.</summary>
    private const int HeadLength = 1024;

    /// <summary>
    /// The longest path a member is found by, in characters: what Linux opens, and more than Windows extracts files under unless
    /// it is told otherwise. No link that opened a file of an extracted portfolio wrote a longer one.
    /// </summary>
    private const int MaxPath = 4_096;

    /// <summary>How many characters of a title, or of a nested portfolio, count for a member against <see cref="PdfUnpackOptions.MaxMembers"/>.</summary>
    private const int CharactersPerMember = 4096;

    /// <summary>How many objects of the index of a nested portfolio, or of a file unpacked again, count for a member against <see cref="PdfUnpackOptions.MaxMembers"/>.</summary>
    private const int ObjectsPerMember = 512;

    /// <summary>
    /// How many entries of a file unpacked again count for a member against <see cref="PdfUnpackOptions.MaxMembers"/>: about
    /// what an ordinary page has, so that an ordinary file counts for its pages.
    /// </summary>
    private const int EntriesPerMember = 128;

    /// <summary>
    /// How many bytes of an image named again count for a member: its data is written once more for each page made of it, and its
    /// headers, which are most of a file made to have them, are walked once more.
    /// </summary>
    private const int ImageBytesPerMember = 64 * 1024;

    /// <summary>
    /// How many bytes decoded of an image count for a member, each time it is named: a file of a hundred bytes can state an
    /// image of 64 MB, which the volume then holds.
    /// </summary>
    private const int DecodedBytesPerMember = 1024 * 1024;

    /// <summary>
    /// How many pages of an image, and findings on them, count for a member, each time it is named: a frame takes some sixty bytes
    /// of a file, and a page with what is reported of it kilobytes of memory. An ordinary fax counts for one or two members more.
    /// </summary>
    private const int FramesPerMember = 32;

    private readonly PdfUnpackOptions _options;
    private readonly PdfReader _reader;

    /// <summary>Opens a file to count what it holds: a limit reached there is no failure of the unpacking.</summary>
    private readonly PdfReader _weigher;
    private readonly PdfAssembler.Analysis _parts;
    private readonly ScratchSpace _scratch;
    private readonly CancellationToken _cancellationToken;
    private readonly List<PdfDocument> _nested = [];
    private readonly List<PdfOperationEntry> _entries = [];
    private readonly List<OutlineGroup?> _groups = [];
    private readonly List<string> _names = [];
    private readonly HashSet<int> _covers = new(SeededComparer.Instance);
    private readonly List<Frame> _frames = [];

    /// <summary>What each embedded file is, by the object that holds it in its document.</summary>
    private readonly Dictionary<(PdfDocument Document, PdfObjectId Id), Content> _contents = [];

    private readonly AssemblySettings _signing;
    private OperationMonitor _monitor;
    private long _opened;
    private readonly bool _comparesPaths;
    private readonly List<(OutlineGroup? Group, PdfPortfolioMember Member)> _left = [];
    private long _listed;
    private int _pastCount;

    private UnpackAnalysis(PdfUnpackOptions options, PdfAssembler assembler, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
    {
        _options = options;
        _reader = new PdfReader(assembler.Options.ReaderOptions);
        _weigher = new PdfReader(assembler.Options.ReaderOptions with { ThrowOnLimit = false });
        _parts = new PdfAssembler.Analysis(assembler, new OperationMonitor(progress, cancellationToken), several: true, "document");
        _scratch = new ScratchSpace(options.ScratchStorage, options.MaxScratchLength);
        _monitor = new OperationMonitor(cancellationToken);
        _signing = AssemblySettings.Default with { SignedParts = assembler.Options.SignedParts, CertifiedParts = assembler.Options.CertifiedParts };
        _cancellationToken = cancellationToken;
        _comparesPaths = assembler.Options.PieceLinks is PdfInternalPieceLinks { Matching: PdfPieceLinkMatching.RelativePath };
    }

    /// <summary>What a file's first bytes say it is, or why it gives none.</summary>
    private enum Kind
    {
        Pdf,
        Image,
        Other,
        Unreadable,
        PastScratch,
    }

    /// <summary>Plans the volume of the portfolio <paramref name="document"/> is.</summary>
    public static PdfUnpackPlan Run(
        PdfDocument document, PdfUnpackOptions options, PdfAssembler assembler, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
    {
        document.ThrowIfDisposed();

        if (document.IsEncrypted)
        {
            throw new PdfEncryptedException("The portfolio is encrypted: unpacking it needs the file key to read its members, which the library cannot use yet.");
        }

        var from = (document.Diagnostics.Count, document.Diagnostics.SuppressedCount);

        // Before the members are listed: a rebuild a later read set off would find files the listing had none for (#1210).
        Settle(document, new OperationMonitor(cancellationToken));
        var portfolio = document.Portfolio
            ?? throw new ArgumentException("The document is no portfolio: its catalog has no /Collection. Its attachments are IPdfDocument.Attachments.", nameof(document));
        var analysis = new UnpackAnalysis(options, assembler, progress, cancellationToken);

        try
        {
            var members = analysis.Unpack(document, portfolio);

            if (analysis._parts.Count == 0)
            {
                throw new ArgumentException("The portfolio has no page to make a volume of, neither its members' nor its own.", nameof(document));
            }

            var files = new List<UnpackSettings.File>();

            foreach (var frame in analysis._frames)
            {
                files.AddRange(frame.Files);
            }

            return new PdfUnpackPlan(
                document,
                from,
                members,
                assembler,
                analysis._parts.End(),
                new UnpackSettings(analysis._groups, analysis._names, analysis._covers, files, analysis._left),
                analysis._entries,
                analysis._nested,
                analysis._scratch);
        }
        catch
        {
            analysis.Dispose();
            throw;
        }
    }

    /// <summary>Settles the index of <paramref name="document"/> under the operation's token, as a save does before it reads.</summary>
    private static void Settle(PdfDocument document, OperationMonitor monitor)
    {
        var (started, walked) = (0, 0);

        try
        {
            PageAssemblyWriter.Begin(document, monitor, ref started, ref walked);
        }
        finally
        {
            PageAssemblyWriter.End([document], started, walked);
        }
    }

    /// <summary>Closes what an analysis that gave no plan opened: a plan owns it otherwise.</summary>
    public void Dispose() => PdfUnpackPlan.Close(_nested, _scratch);

    /// <summary>Unpacks every portfolio, the outermost first, a nested one where its own holds it; gives the outermost's members.</summary>
    private PdfUnpackedMember[] Unpack(PdfDocument document, PdfPortfolio portfolio)
    {
        var pending = new Stack<Frame>();
        pending.Push(Enter(document, portfolio));

        while (true)
        {
            var frame = pending.Peek();

            if (frame.Next < frame.Portfolio.Members.Count)
            {
                if (Take(frame, frame.Portfolio.Members[frame.Next++], pending.Count) is { } nested)
                {
                    pending.Push(nested);
                }

                continue;
            }

            Leave(frame);
            _ = pending.Pop();

            if (!pending.TryPeek(out var holder))
            {
                if (_pastCount > 0)
                {
                    Report(
                        PdfOperationCode.LimitPortfolioMembers,
                        string.Create(CultureInfo.InvariantCulture, $"The members to unpack, with what counts for more than one, pass {_options.MaxMembers}: {CountText.Of(_pastCount, "member stays", "members stay")} attached. Raise PdfUnpackOptions.MaxMembers to unpack past it."));
                }

                return [.. frame.Unpacked];
            }

            holder.Unpacked.Add(new PdfUnpackedMember(frame.Member!, frame.Title, new PdfUnpackedPortfolio(frame.Unpacked.AsReadOnly())));
        }
    }

    /// <summary>Begins the portfolio <paramref name="document"/> is, its bookmark <paramref name="group"/>: what it alone reports, and its pages where they are kept.</summary>
    private Frame Enter(PdfDocument document, PdfPortfolio portfolio, PdfPortfolioMember? member = null, string title = "", OutlineGroup? group = null, PartSignatures? signatures = null)
    {
        var frame = new Frame(document, portfolio, member, title, group, _parts.Count) { Signatures = signatures };
        _frames.Add(frame);

        if (portfolio.View == PdfPortfolioView.Navigator)
        {
            Report(PdfOperationCode.PortfolioNavigatorIgnored, $"{frame.Where} is shown by a navigator, which the volume does not carry.");
        }

        // A folder's group is made after the one above it.
        var folders = new Stack<(PdfPortfolioFolder Folder, OutlineGroup? Above)>();

        foreach (var folder in portfolio.Folders)
        {
            folders.Push((folder, group));
        }

        while (folders.TryPop(out var next))
        {
            // One without a name has nothing to be titled with: its members go under the folder above it.
            var own = string.IsNullOrWhiteSpace(next.Folder.Name) ? next.Above : new OutlineGroup(next.Folder.Name, next.Above);
            frame.Groups.Add(next.Folder, own);

            foreach (var below in next.Folder.Folders)
            {
                folders.Push((below, own));
            }
        }

        // A file associated with the portfolio that is no member of it stays associated with the volume.
        foreach (var attachment in document.Attachments)
        {
            if (attachment is { Level: PdfAttachmentLevel.Document, Key: null })
            {
                frame.Files.Add(new UnpackSettings.File(document, attachment, attachment.FileName.Length > 0 ? attachment.FileName : "attachment"));
            }
        }

        if (_options.CoverPages == PdfCoverPagePolicy.Keep)
        {
            _ = Cover(frame);
        }

        return frame;
    }

    /// <summary>Ends a portfolio: its pages, not kept, are left out where a member of it gives some.</summary>
    private void Leave(Frame frame)
    {
        if (_options.CoverPages == PdfCoverPagePolicy.Keep)
        {
            return;
        }

        if (_parts.Count > frame.FirstPart)
        {
            if (frame.Document.Pages.Count is > 0 and var count)
            {
                Report(
                    PdfOperationCode.PortfolioCoverDropped,
                    string.Create(CultureInfo.InvariantCulture, $"{frame.Where} has {CountText.Of(count, "page", "pages")} of its own, left out with what its catalog holds beside its members and the files attached to the document. PdfCoverPagePolicy.Keep keeps them."));
            }

            Drop(frame);
        }
        else if (Cover(frame))
        {
            Report(PdfOperationCode.PortfolioCoverKept, $"No member of {frame.Named} gives a page: its own pages are kept.");
        }
    }

    /// <summary>
    /// Leaves out a portfolio's own pages: a file attached to one is attached to the volume, and each signature that goes with
    /// them is reported.
    /// </summary>
    private void Drop(Frame frame)
    {
        if (frame.Member is { } own)
        {
            _left.Add((frame.GroupOutside, own));
        }

        var listed = new HashSet<PdfObjectId>();

        foreach (var attachment in frame.Document.Attachments)
        {
            // Listed by the document first: a page's or an annotation's that is one of these is attached already.
            var known = attachment.Id is { } id && !listed.Add(id);

            if (attachment.Level != PdfAttachmentLevel.Document && !known)
            {
                frame.Files.Add(new UnpackSettings.File(frame.Document, attachment, attachment.FileName.Length > 0 ? attachment.FileName : "attachment"));
            }
        }

        var signatures = frame.Signatures ?? Signatures(frame.Document, _signing with { SignedParts = PdfSignedPartPolicy.CarryUnsigned, CertifiedParts = PdfCertifiedPartPolicy.Insist });
        var original = frame.Member is null ? string.Empty : "; its original file, which the signature covers, is attached to the volume";

        if (signatures.Certification is { } certification)
        {
            Report(PdfOperationCode.CertificationVoided, $"{frame.Where} was certified by {certification.Where}: the certification does not survive its unpacking{original}.");
        }

        foreach (var field in signatures.Fields)
        {
            if (field.Signed)
            {
                Report(PdfOperationCode.SignatureNotCarried, $"{frame.Where} was signed, by {field.Where}{(field.Name is { } name ? $" ({name})" : string.Empty)}: the volume does not carry the signature{original}.");
            }
        }
    }

    /// <summary>Finds the signatures of a portfolio's document, refused where <paramref name="settings"/> refuse them.</summary>
    private PartSignatures Signatures(PdfDocument document, AssemblySettings settings) =>
        PageAssemblyWriter.Inspect(document, [.. Enumerable.Range(0, document.Pages.Count)], new PartSignatures.Reads(), 0, several: false, settings, _monitor).Signatures;

    /// <summary>Makes a portfolio's own pages a part, one its tree lists again kept once; false for one that has none, and for a nested one whose pages cannot be, which is reported.</summary>
    private bool Cover(Frame frame)
    {
        if (frame.Document.Pages.Count == 0)
        {
            Drop(frame);
            return false;
        }

        var once = RepeatedPages.Once(frame.Document.Pages.Listed());
        var part = PdfAssemblyPart.FromDocument(frame.Document, PdfAssemblyPartOptions.Default with
        {
            Pages = once is null ? null : [.. once],

            // A nested one is a file of the portfolio around it, and stands beside its own members, which its pages link to.
            Names = frame.Member is { } member ? [.. NamesOf(frame.GroupOutside, member), .. NamesOf(frame.Group, member)] : [],
        });

        try
        {
            Add(part, frame.Document, owned: false, frame.Group, frame.Member?.Name ?? "portfolio.pdf");
            _ = _covers.Add(_parts.Count - 1);

            if (once is not null)
            {
                Report(
                    PdfOperationCode.PageRepeated,
                    string.Create(CultureInfo.InvariantCulture, $"The page tree of {frame.Named} lists again {CountText.Of(frame.Document.Pages.Count - once.Count, "page", "pages")} of its own: each is kept once, where it comes first."));
            }

            return true;
        }
        catch (PdfSignatureInvalidationException exception)
        {
            throw Refused($"The pages of {frame.Named} are", exception);
        }
        catch (Exception exception) when (frame.Member is not null && Refusal(exception) is not null)
        {
            Report(PdfOperationCode.PortfolioCoverDropped, $"The pages of {frame.Named} cannot be copied, and are left out: {Why(exception)}.");
            Drop(frame);
            return false;
        }
    }

    /// <summary>
    /// Makes of <paramref name="member"/> what it is to be, and adds it to its portfolio's; gives the portfolio it is, to be
    /// unpacked before the next.
    /// </summary>
    private Frame? Take(Frame frame, PdfPortfolioMember member, int depth)
    {
        _monitor.Check();
        var title = Title(frame, member);

        if (member.FolderMissing)
        {
            Report(PdfOperationCode.PortfolioFolderUnresolved, $"The key of the member {Quoted(member)} names a folder the portfolio does not have: it is in none.");
        }

        var content = ContentOf(frame.Document, member.Attachment);

        switch (content.Kind)
        {
            case Kind.Pdf:
            case Kind.Image when content.MakesPages:
                return Open(frame, member, title, content, depth);

            case Kind.Image:
                Keep(
                    frame,
                    member,
                    title,
                    PdfKeptAttachmentReason.Image,
                    PdfOperationCode.PortfolioMemberAttached,
                    _options.ImageMembers == PdfImageMemberPolicy.MakePages ? "is an image of a format no page is made of" : "is an image");
                return null;

            case Kind.Other:
                Keep(frame, member, title, PdfKeptAttachmentReason.NotPdf, PdfOperationCode.PortfolioMemberAttached, "is no PDF");
                return null;

            case Kind.PastScratch:
                Keep(
                    frame,
                    member,
                    title,
                    PdfKeptAttachmentReason.PastLimit,
                    PdfOperationCode.LimitPortfolioScratch,
                    string.Create(CultureInfo.InvariantCulture, $"would take the scratch storage past {CountText.Bytes(_options.MaxScratchLength)}"),
                    " Raise PdfUnpackOptions.MaxScratchLength to unpack it.");
                return null;

            default:
                Keep(frame, member, title, content.PastLimit ? PdfKeptAttachmentReason.PastLimit : PdfKeptAttachmentReason.Unreadable, PdfOperationCode.PortfolioMemberUnreadable, content.Fault);
                return null;
        }
    }

    /// <summary>Opens a member that is a PDF, or an image to make pages of: a part of the volume, or the portfolio to unpack next.</summary>
    private Frame? Open(Frame frame, PdfPortfolioMember member, string title, Content content, int depth)
    {
        if (content.Refused is { } refused)
        {
            Keep(frame, member, title, refused.Reason, refused.Code, refused.What, refused.Advice);
            return null;
        }

        // What the volume holds for it is counted before it is unpacked: a file already unpacked adds all it holds again.
        if (content is { Used: true, CountAgain: null })
        {
            content.CountAgain = CountOf(content.Source!);
        }

        var count = Math.Max(1 + (title.Length / CharactersPerMember), content.CountAgain ?? 0);

        if (content.PastMembers || _opened + count > _options.MaxMembers)
        {
            _pastCount++;
            Attach(frame, member, title, PdfKeptAttachmentReason.PastLimit);
            return null;
        }

        _opened += count;
        PdfDocument? opened = null;
        var cost = new ImageCost();

        try
        {
            if (content.MakesPages)
            {
                var pages = PdfAssemblyPart.FromImage(content.File.Open, options: OptionsOf(frame, member, title));
                var image = ImageDocument.Open(PdfImageSource.FromStream(content.File.Open), PdfImagePageOptions.Default, _reader.Options.Limits, _cancellationToken, cost: cost);
                opened = image.Document;

                // What its pages take of its file again, which can name the same bytes for strip after strip, and what is written
                // around its data, whatever the file's own length, which can be of bytes no page has; or what was read of it
                // where that is more, for frames that gave none. And its pages, with what is reported of them, which memory holds.
                var made = Math.Max(
                    (image.Decoded / DecodedBytesPerMember) + ((image.Again + image.Around) / ImageBytesPerMember),
                    cost.Read / DecodedBytesPerMember) + ((opened.Pages.Count + image.Findings.Count) / FramesPerMember);

                // Known once it is open: counted then the first time, whether it is refused for it or not, since it was made, so
                // that nothing is opened past the bound; and from then on before it is opened.
                _opened += content.Used ? 0 : made;

                if (_opened > _options.MaxMembers)
                {
                    opened.Dispose();
                    opened = null;
                    Release(content);
                    _pastCount++;
                    Attach(frame, member, title, PdfKeptAttachmentReason.PastLimit);
                    return null;
                }

                Add(pages, opened, owned: true, frame.GroupOf(member), member.Name, image);
                (content.Used, content.CountAgain) = (true, Math.Max(opened.Pages.Count, content.Source!.Length / ImageBytesPerMember) + made);
                frame.Unpacked.Add(new PdfUnpackedMember(member, title, new PdfUnpackedPages(opened.Pages.Count, _parts.Count - 1)));
                return null;
            }

            if (content.Nested is null)
            {
                opened = _reader.Open(content.Source!, ownsSource: false, cancellationToken: _cancellationToken);

                if (opened.IsEncrypted)
                {
                    throw new PdfEncryptedException("The member is encrypted.");
                }

                Settle(opened, _monitor);
            }

            if ((content.Nested?.Portfolio ?? opened!.Portfolio) is { } portfolio)
            {
                if (depth > _options.MaxNestingDepth)
                {
                    // Every member that names it is as deep, being of the same portfolio.
                    opened?.Dispose();
                    opened = null;
                    Refuse(
                        PdfKeptAttachmentReason.TooDeep,
                        PdfOperationCode.LimitPortfolioDepth,
                        string.Create(CultureInfo.InvariantCulture, $"is a portfolio nested {CountText.Of(depth, "level", "levels")} deep"),
                        " Raise PdfUnpackOptions.MaxNestingDepth to unpack it.");
                    return null;
                }

                // What it lists is held as long as the plan is, whether its members give pages or not, once for each member that
                // names it, and its index once: bounded over every portfolio, where the reader bounds one.
                var listed = (content.Nested?.Document ?? opened!).Attachments.Count
                    + (portfolio.Weight / CharactersPerMember)
                    + ((opened?.ObjectCount ?? 0) / ObjectsPerMember);

                // Its signatures are looked for within the bound alone: past it, it stays attached, whatever the policy.
                PartSignatures? signatures = null;

                if (_listed + listed <= _options.MaxMembers)
                {
                    signatures = content.Nested?.Signatures ?? Signatures(opened!, _signing);
                    listed += signatures.Fields.Count;
                }

                if (signatures is null || _listed + listed > _options.MaxMembers)
                {
                    opened?.Dispose();
                    opened = null;
                    content.PastMembers = true;
                    Release(content);
                    _pastCount++;
                    Attach(frame, member, title, PdfKeptAttachmentReason.PastLimit);
                    return null;
                }

                // Its signatures cover the file its members come from, which the volume alone has: it is attached as another
                // signed member's is, whatever becomes of its own pages.
                if (signatures.IsSigned || signatures.Certification is not null)
                {
                    frame.Files.Add(new UnpackSettings.File(frame.Document, member.Attachment, member.Key));
                }

                _listed += listed;

                if (opened is not null)
                {
                    // Held until the plan is disposed, for every member that names it.
                    _nested.Add(opened);
                    (content.Nested, content.Used) = ((opened, portfolio, signatures), true);
                    opened = null;
                }

                return Enter(content.Nested!.Value.Document, portfolio, member, title, new OutlineGroup(title, frame.GroupOf(member), LinkedFile.FileNameOf(member.Name)), signatures);
            }

            var part = PdfAssemblyPart.FromFactory(content.File, OptionsOf(frame, member, title));
            Add(part, opened!, owned: true, frame.GroupOf(member), member.Name);
            content.Used = true;
            frame.Unpacked.Add(new PdfUnpackedMember(member, title, new PdfUnpackedPages(opened!.Pages.Count, _parts.Count - 1)));
            return null;
        }
        catch (PdfSignatureInvalidationException exception)
        {
            throw Refused($"The member {Quoted(member)} is", exception);
        }
        catch (PdfImageException exception)
        {
            var damaged = exception.Fault == PdfImageFault.Damaged;
            Refuse(
                damaged ? PdfKeptAttachmentReason.Unreadable : PdfKeptAttachmentReason.Image,
                damaged ? PdfOperationCode.PortfolioMemberUnreadable : PdfOperationCode.PortfolioMemberAttached,
                $"is an image that cannot become a page: {exception.Message.TrimEnd('.')}",
                string.Empty);
            return null;
        }
        catch (Exception exception) when (Refusal(exception) is { } reason)
        {
            var why = Why(exception, empty: exception is ArgumentException && opened is { Pages.Count: 0 });

            // Closed before what it reads is removed from the scratch storage.
            opened?.Dispose();
            opened = null;
            Refuse(
                reason,
                reason == PdfKeptAttachmentReason.Encrypted ? PdfOperationCode.PortfolioMemberEncrypted : PdfOperationCode.PortfolioMemberUnreadable,
                reason == PdfKeptAttachmentReason.Encrypted ? "is encrypted" : $"gives no page: {why}",
                string.Empty);
            return null;
        }
        finally
        {
            opened?.Dispose();
        }

        // Remembered, so that the file is not opened again for each member that names it; what an image refused was decoded to counts.
        void Refuse(PdfKeptAttachmentReason reason, PdfOperationCode code, string what, string advice)
        {
            content.Refused = (reason, code, what, advice);
            _opened += cost.Read / DecodedBytesPerMember;
            Release(content);
            Keep(frame, member, title, reason, code, what, advice);
        }
    }

    /// <summary>
    /// Gives how many members a file counts for where it is unpacked again: its pages, or what its objects hold or its index
    /// where that is more, since the merges add what a catalog lists for each part, and the file is opened for each. Read from
    /// the file opened apart, whose diagnostics are no part's.
    /// </summary>
    private long CountOf(SourceWindow source)
    {
        using var document = _weigher.Open(source, ownsSource: false, cancellationToken: _cancellationToken);
        var held = HeldEntries.Count(document, (_options.MaxMembers + 1L) * EntriesPerMember, ref _monitor);
        return Math.Max(document.Pages.Count, Math.Max(held / EntriesPerMember, document.ObjectCount / ObjectsPerMember));
    }

    /// <summary>Gives the refusal of signed pages, in the words of the unpacking's policy rather than of the assembly's two.</summary>
    private static PdfSignatureInvalidationException Refused(string signed, PdfSignatureInvalidationException exception)
    {
        var field = exception.FieldName is { } name ? $", by the field {name}" : string.Empty;
        var message = $"{signed} {(exception.Permission is null ? "signed" : "certified")}{field}, and a copy of pages carries no signature: PdfSignedMemberPolicy.Refuse refuses it. PdfSignedMemberPolicy.AttachOriginal copies them and attaches the original.";
        return (exception.FieldName, exception.Permission) switch
        {
            ({ } named, { } permission) => new PdfSignatureInvalidationException(message, named, permission),
            ({ } named, null) => new PdfSignatureInvalidationException(message, named),
            (null, { } permission) => new PdfSignatureInvalidationException(message, permission),
            (null, null) => new PdfSignatureInvalidationException(message),
        };
    }

    /// <summary>
    /// Gives why a member whose reading failed with <paramref name="exception"/> stays attached; null where the failure is the
    /// operation's: canceled, a file that cannot be read, a limit the caller asked to throw on.
    /// </summary>
    private PdfKeptAttachmentReason? Refusal(Exception exception) => exception switch
    {
        PdfEncryptedException => PdfKeptAttachmentReason.Encrypted,
        PdfLimitExceededException when !_reader.Options.ThrowOnLimit => PdfKeptAttachmentReason.PastLimit,

        // No object, no page, or one page the tree lists twice.
        PdfFormatException or ArgumentException => PdfKeptAttachmentReason.Unreadable,
        _ => null,
    };

    /// <summary>
    /// Says why a file's pages cannot be taken, for a report that names the file: the assembler's own refusal names a part by its
    /// number and a parameter, which a caller of the unpacking knows nothing of.
    /// </summary>
    private static string Why(Exception exception, bool empty = false) => exception switch
    {
        ArgumentException when empty => "its document has none",
        ArgumentException => "its page tree lists one page twice",
        _ => exception.Message.TrimEnd('.'),
    };

    private PdfAssemblyPartOptions OptionsOf(Frame frame, PdfPortfolioMember member, string title) =>
        PdfAssemblyPartOptions.Default with { Title = title, Names = NamesOf(frame.GroupOf(member), member) };

    /// <summary>
    /// Gives what the links of the other members find <paramref name="member"/> by: its file's name, after those of the folders
    /// of <paramref name="group"/> where whole paths are compared; none past the longest path a system extracts files under.
    /// </summary>
    private string[] NamesOf(OutlineGroup? group, PdfPortfolioMember member)
    {
        if (LinkedFile.FileNameOf(member.Name) is not { } name)
        {
            return [];
        }

        if (!_comparesPaths)
        {
            return [name];
        }

        var folders = new Stack<string>();
        var length = name.Length;

        for (; group is not null; group = group.Parent)
        {
            if (group.Folder is not { } folder || (length += folder.Length + 1) > MaxPath)
            {
                return [];
            }

            folders.Push(folder);
        }

        return [string.Join('/', folders.Append(name))];
    }

    private void Add(PdfAssemblyPart part, PdfDocument document, bool owned, OutlineGroup? group, string name, ImageDocument? image = null)
    {
        _parts.Add(part, document, owned, image);
        _groups.Add(group);
        _names.Add(name);
    }

    /// <summary>
    /// Removes from the scratch storage a file nothing reads. One another member gave pages from is still read; one stored as it
    /// is in a nested portfolio is that portfolio's bytes, which the storage may hold, not its own.
    /// </summary>
    private void Release(Content content)
    {
        if (content is { Used: false, Decoded: true })
        {
            _scratch.Remove(content.Source!);
        }
    }

    /// <summary>Attaches <paramref name="member"/> to the volume, and reports why.</summary>
    private void Keep(Frame frame, PdfPortfolioMember member, string title, PdfKeptAttachmentReason reason, PdfOperationCode code, string what, string advice = "")
    {
        Report(code, $"The member {Quoted(member)} {what}: it stays attached to the volume.{advice}");
        Attach(frame, member, title, reason);
    }

    private void Attach(Frame frame, PdfPortfolioMember member, string title, PdfKeptAttachmentReason reason)
    {
        frame.Unpacked.Add(new PdfUnpackedMember(member, title, new PdfKeptAttachment(reason)));
        frame.Files.Add(new UnpackSettings.File(frame.Document, member.Attachment, member.Key));
        _left.Add((frame.GroupOf(member), member));
    }

    /// <summary>Tells what an embedded file is from its first bytes, and gives where a PDF's are read.</summary>
    private Content ContentOf(PdfDocument document, PdfAttachment attachment)
    {
        if (PdfAttachmentCollection.Content(attachment.FileSpecification) is not { } stream)
        {
            return new Content(Kind.Unreadable) { Fault = "has no embedded file" };
        }

        var id = PdfAttachmentCollection.ContentId(attachment.FileSpecification);

        if (id is { } own && _contents.TryGetValue((document, own), out var known))
        {
            return known;
        }

        var content = Read(document, attachment, stream);

        if (id is { } key)
        {
            _contents.Add((document, key), content);
        }

        return content;
    }

    private Content Read(PdfDocument document, PdfAttachment attachment, PdfStream stream)
    {
        var head = new byte[HeadLength];
        var data = stream.Data;

        // Stored as it is in the portfolio's file: read there. Data a guard cut is not the whole file.
        if (data is { ReadFromSource: true, Position: >= 0, CutByGuard: false, EndHidden: false } && stream.Dictionary.Get(PdfName.Filter) is null or PdfNull)
        {
            var window = new SourceWindow(document.Source, data.Position, data.Length);
            var kind = KindOf(head.AsSpan(0, window.Fill(0, head)), attachment);
            return new Content(kind) { Source = window, MakesPages = MakesPages(kind, head) };
        }

        if (data.CutByGuard || data.EndHidden)
        {
            return new Content(Kind.Unreadable) { Fault = "ends past a guard the portfolio was opened under, which its diagnostics name", PastLimit = true };
        }

        var guard = document.Reader.Guard;
        var bound = guard.Bound(PdfLimit.DecodedStream);
        using var decoded = attachment.OpenRead();
        var given = decoded.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);

        var sniffed = KindOf(head.AsSpan(0, given), attachment);
        var makesPages = MakesPages(sniffed, head);

        if (sniffed != Kind.Pdf && !makesPages)
        {
            return given == 0 && decoded is ForwardStream { Damaged: true } ? new Content(Kind.Unreadable) { Fault = "does not decode" } : new Content(sniffed);
        }

        // Decoded whole by the filters, which cut it at the bound: at the bound, it may be cut.
        SourceWindow? held = null;
        var result = decoded is MemoryStream { Length: var length } && length >= bound
            ? ScratchSpace.Result.PastMember
            : _scratch.TryAdd(head.AsSpan(0, given), decoded, bound, ref _monitor, out held);

        if (result == ScratchSpace.Result.PastMember)
        {
            guard.Reach(PdfLimit.DecodedStream, $"An embedded file decodes to more than {PdfLimitGuard.FormatLength(bound)}: it is not unpacked.", data.Position);
            return new Content(Kind.Unreadable) { Fault = "decodes to more than PdfReaderLimits.MaxDecodedStreamLength admits", PastLimit = true };
        }

        if (result == ScratchSpace.Result.PastScratch)
        {
            return new Content(Kind.PastScratch);
        }

        // What decodes in part would open as a document that lost its end, which nothing would tell from the whole. A stream
        // inflated by pieces says so at its end; a chain of filters is decoded again, for what it met.
        var whole = decoded is not ForwardStream { Damaged: true };

        if (whole && decoded is MemoryStream && data is not AttachmentContent)
        {
            _ = ConformanceClaims.Decode(stream, out whole, document.Diagnostics);
        }

        if (!whole)
        {
            _scratch.Remove(held!);
            return new Content(Kind.Unreadable) { Fault = "does not decode whole" };
        }

        return new Content(sniffed) { Source = held, Decoded = true, MakesPages = makesPages };
    }

    /// <summary>Whether a file is an image the options make pages of, in a format the library reads.</summary>
    private bool MakesPages(Kind kind, ReadOnlySpan<byte> head) =>
        kind == Kind.Image && _options.ImageMembers == PdfImageMemberPolicy.MakePages && ImageDocument.Matches(head);

    /// <summary>
    /// Tells a file by its first bytes: <c>%PDF-</c> at their start, or the mark of an image; a file that says nothing so is a PDF
    /// where its media type or its name does, one damaged or behind other bytes being the reader's to repair. A file that holds
    /// another — a signed message, an archive — is none, whatever its name: its <c>%PDF-</c> is that of the file it holds, whose
    /// pages would stand for it.
    /// </summary>
    private static Kind KindOf(ReadOnlySpan<byte> head, PdfAttachment attachment)
    {
        var start = head is [0xEF, 0xBB, 0xBF, ..] ? head[3..] : head;

        if (start.TrimStart(" \t\r\n\f\0"u8).StartsWith("%PDF-"u8))
        {
            return Kind.Pdf;
        }

        // A CMS message (.p7m), its content type written after a length of a few bytes; a ZIP archive; an OLE file (.doc, .msg).
        if ((head is [0x30, ..] && head[..Math.Min(head.Length, 32)].IndexOf(CmsContentType) >= 0)
            || head is [(byte)'P', (byte)'K', 3, 4, ..]
                or [0xD0, 0xCF, 0x11, 0xE0, ..])
        {
            return Kind.Other;
        }

        // JPEG, PNG, TIFF in both byte orders, a BigTIFF included, JPEG 2000 as a file and as a code stream.
        if (head is [0xFF, 0xD8, 0xFF, ..]
            or [0x89, (byte)'P', (byte)'N', (byte)'G', ..]
            or [(byte)'I', (byte)'I', 42 or 43, 0, ..]
            or [(byte)'M', (byte)'M', 0, 42 or 43, ..]
            or [0, 0, 0, 0x0C, (byte)'j', (byte)'P', ..]
            or [0xFF, 0x4F, 0xFF, 0x51, ..])
        {
            return Kind.Image;
        }

        return string.Equals(attachment.MimeType, "application/pdf", StringComparison.OrdinalIgnoreCase)
            || attachment.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            ? Kind.Pdf
            : Kind.Other;
    }

    /// <summary>Gets the start of the object identifiers a CMS message begins with: 1.2.840.113549.1.7, signed data being its 2.</summary>
    private static ReadOnlySpan<byte> CmsContentType => [0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x07];

    /// <summary>Gives the title of a member's bookmark: the field asked for, its description, its file's name, or its place.</summary>
    private string Title(Frame frame, PdfPortfolioMember member)
    {
        if (_options.TitleField is { } field)
        {
            if (member.Values.TryGetValue(field, out var value) && TextOf(value) is { } text && !string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            Report(PdfOperationCode.PortfolioTitleMissing, $"The member {Quoted(member)} gives no text for the field {Quote(field)}: its bookmark is titled without it.");
        }

        return !string.IsNullOrWhiteSpace(member.Attachment.Description) ? member.Attachment.Description
            : !string.IsNullOrWhiteSpace(member.Name) ? member.Name
            : frame.Next.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Gives a field's value as a title holds it: its prefix, then a number with a period, a date as ISO 8601 has it.</summary>
    private static string TextOf(PdfPortfolioValue value) => value.Prefix + value switch
    {
        PdfPortfolioText text => text.Text,
        PdfPortfolioNumber number => number.Number.ToString(CultureInfo.InvariantCulture),
        PdfPortfolioDate date => date.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
    };

    private static string Quoted(PdfPortfolioMember member) => Quote(member.Name);

    /// <summary>Quotes a text of the file in a message, a long one cut short.</summary>
    private static string Quote(string text) =>
        text.Length <= 200 ? $"\"{text}\"" : $"\"{text.AsSpan(0, char.IsHighSurrogate(text[199]) ? 199 : 200)}…\"";

    private void Report(PdfOperationCode code, string message) => _entries.Add(new PdfOperationEntry(code, message));

    /// <summary>What an embedded file is.</summary>
    private sealed class Content(Kind kind)
    {
        public Kind Kind { get; } = kind;

        /// <summary>Gets why it gives nothing, as the end of a sentence about it.</summary>
        public string Fault { get; init; } = string.Empty;

        /// <summary>Gets a value indicating whether a guard is why.</summary>
        public bool PastLimit { get; init; }

        /// <summary>Gets where the bytes of a PDF, or of an image, are read.</summary>
        public SourceWindow? Source { get; init; }

        /// <summary>Gets a value indicating whether <see cref="Source"/> is what was decoded for it, rather than a stretch of the portfolio's file.</summary>
        public bool Decoded { get; init; }

        /// <summary>Gets or sets how many members it counts for where another names it; null until a second does.</summary>
        public long? CountAgain { get; set; }

        /// <summary>Gets or sets the portfolio it is, held open for every member that names it; null until it was unpacked for one.</summary>
        public (PdfDocument Document, PdfPortfolio Portfolio, PartSignatures Signatures)? Nested { get; set; }

        /// <summary>Gets or sets a value indicating whether it is a portfolio that lists more than the bound left.</summary>
        public bool PastMembers { get; set; }

        /// <summary>Gets what opens it: one instance for every member that names it, by which the assembly knows their parts for one document's.</summary>
        public PdfStreamFactory File => field ??= new PdfStreamFactory(() => new SourceStream(Source!)) { OpenSource = () => Source! };

        /// <summary>Gets a value indicating whether it is an image to make pages of.</summary>
        public bool MakesPages { get; init; }

        /// <summary>Gets or sets a value indicating whether the volume, or a nested portfolio held open, reads it.</summary>
        public bool Used { get; set; }

        /// <summary>Gets or sets why it was refused once opened; null until then.</summary>
        public (PdfKeptAttachmentReason Reason, PdfOperationCode Code, string What, string Advice)? Refused { get; set; }
    }

    /// <summary>A portfolio being unpacked.</summary>
    private sealed class Frame(PdfDocument document, PdfPortfolio portfolio, PdfPortfolioMember? member, string title, OutlineGroup? group, int firstPart)
    {
        public PdfDocument Document { get; } = document;

        public PdfPortfolio Portfolio { get; } = portfolio;

        /// <summary>Gets the member it is of the portfolio that holds it; null for the outermost.</summary>
        public PdfPortfolioMember? Member { get; } = member;

        public string Title { get; } = title;

        /// <summary>Gets the bookmark it is under; null for the outermost, whose members are at the top level.</summary>
        public OutlineGroup? Group { get; } = group;

        /// <summary>Gets the folder a nested one is in, in the portfolio around it; null for none.</summary>
        public OutlineGroup? GroupOutside => Group?.Parent;

        /// <summary>Gets the part its first would be.</summary>
        public int FirstPart { get; } = firstPart;

        /// <summary>Gets the signatures of a nested one, found as it was opened; null for the outermost, whose are looked for only where its pages are left out.</summary>
        public PartSignatures? Signatures { get; init; }

        /// <summary>Gets or sets the next member to take.</summary>
        public int Next { get; set; }

        /// <summary>Gets the bookmark of each folder.</summary>
        public Dictionary<PdfPortfolioFolder, OutlineGroup?> Groups { get; } = new(ReferenceEqualityComparer.Instance);

        public List<PdfUnpackedMember> Unpacked { get; } = [];

        /// <summary>Gets the files of it the volume attaches.</summary>
        public List<UnpackSettings.File> Files { get; } = [];

        public string Named => Member is null ? "the portfolio" : $"the portfolio {Quoted(Member)}";

        public string Where => $"T{Named.AsSpan(1)}";

        public OutlineGroup? GroupOf(PdfPortfolioMember member) => member.Folder is { } folder ? Groups[folder] : Group;
    }
}
