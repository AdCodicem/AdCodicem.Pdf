using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf attachments FILE list|extract|add|remove</c>: M06's attachments API — the files a document carries at every
/// level, listed, written out, attached or taken out —, the edits saved as a full rewrite or an incremental update.
/// </summary>
internal sealed class AttachmentsCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-attachments-1.json";

    // A file name written out is cut to this many bytes in UTF-8, its extension kept, under the 255 bytes ext4 and APFS
    // allow and the 255 UTF-16 units of NTFS.
    private const int MaxFileNameBytes = 240;

    private static readonly ToolOption Output =
        new("--output", "add, remove: the file to write, which may be FILE; extract: the directory to write the files in.", "OUT", "-o");
    private static readonly ToolOption Key = new("--key", "add: the key of the file in the document; its name by default.", "KEY");
    private static readonly ToolOption Rename = new("--rename", "add: take the first free key, as name~2, where the key is taken.");
    private static readonly ToolOption Mime =
        new("--mime", "add: the media type of the file, as text/xml, which a document claiming PDF/A-3 or PDF/A-4 asks for.", "TYPE");
    private static readonly ToolOption Description = new("--description", "add: a description of the file.", "TEXT") { TakesEmpty = true };
    private static readonly ToolOption Relationship =
        new("--relationship", "add: associate the file, as Source, Data, Alternative, Supplement or Unspecified.", "NAME");
    private static readonly ToolOption Page = new("--page", "add: attach the files to page N rather than to the document.", "N");
    private static readonly ToolOption PdfA =
        new("--pdfa", "add: vouch that the files are PDF/A themselves, which a document claiming PDF/A-2 or PDF/A-4 asks.");
    private static readonly ToolOption Incremental = new("--incremental", "add, remove: save as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "add, remove: write the edit even where it voids a signature.");

    private static readonly ToolOption[] AddOptions = [Key, Rename, Mime, Description, Relationship, Page, PdfA];

    private static readonly ToolOption[] EditOptions = [OutputFile.Overwrite, Incremental, AllowInvalidating];

    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <inheritdoc/>
    public string Name => "attachments";

    /// <inheritdoc/>
    public string Summary => "List, extract, attach or remove the files a document carries.";

    /// <inheritdoc/>
    public string Synopsis => "attachments FILE list | extract [N...] -o DIR | add PATH... -o OUT | remove N... -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, OutputFile.OverwriteBut("FILE needs no asking, a file to attach is never replaced", "add, remove: replace"), Key, Rename, Mime, Description, Relationship, Page, PdfA, Incremental, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        if (arguments.Positionals.Count < 2)
        {
            throw new ToolUsageException(arguments.Positionals.Count == 0
                ? "Missing arguments: FILE, then the action."
                : "Missing argument: the action, list, extract, add or remove.");
        }

        var input = arguments.Positionals[0];
        var action = ActionOf(arguments.Positionals[1]);
        var rest = Rest(arguments.Positionals);
        RefuseStrayOptions(arguments, action);
        var json = arguments.Has(ToolOption.Json.Name);
        var unbounded = arguments.Has(ToolOption.NoLimits.Name);

        switch (action)
        {
            case AttachmentAction.List:
                if (rest.Length > 0)
                {
                    throw new ToolUsageException($"Unexpected argument '{rest[0].Printable()}': list takes none.");
                }

                return List(input, unbounded, console, json);
            case AttachmentAction.Extract:
                return Extract(input, unbounded, rest, arguments.Required(Output), console, json);
            default:
                return Edit(input, action, rest, arguments, console, json, cancellationToken);
        }
    }

    /// <summary>
    /// The name a file is written under in a directory, from <paramref name="fileName"/>, which the document's author
    /// wrote: its last path segment, every character a file system refuses replaced by <c>_</c>, a device name of Windows
    /// prefixed, cut to <see cref="MaxFileNameBytes"/> in UTF-8, and <c>attachment-N</c> for nothing left.
    /// </summary>
    internal static string SafeFileName(string fileName, int number)
    {
        var start = fileName.LastIndexOfAny(['/', '\\']) + 1;
        var builder = new StringBuilder(fileName.Length - start);

        foreach (var character in fileName.AsSpan(start))
        {
            builder.Append(char.IsControl(character) || character is ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : character);
        }

        // Windows drops trailing dots and spaces, which would make two names one.
        var name = builder.ToString().TrimEnd('.', ' ').Trim();

        if (Encoding.UTF8.GetByteCount(name) > MaxFileNameBytes)
        {
            var extension = Path.GetExtension(name);
            extension = extension.Length <= 20 ? extension : string.Empty;
            name = string.Concat(Cut(name.AsSpan(0, name.Length - extension.Length), MaxFileNameBytes - Encoding.UTF8.GetByteCount(extension)), extension);
        }

        if (name.Length == 0 || name.All(character => character == '.'))
        {
            return $"attachment-{number}";
        }

        var stem = name.IndexOf('.', StringComparison.Ordinal) is var dot and >= 0 ? name[..dot] : name;

        return Array.Exists(ReservedNames, reserved => string.Equals(reserved, stem.TrimEnd(), StringComparison.OrdinalIgnoreCase)) ? $"_{name}" : name;
    }

    /// <summary>The longest start of <paramref name="text"/> that takes at most <paramref name="bytes"/> in UTF-8, whole characters only.</summary>
    private static ReadOnlySpan<char> Cut(ReadOnlySpan<char> text, int bytes)
    {
        var length = 0;

        foreach (var rune in text.EnumerateRunes())
        {
            bytes -= rune.Utf8SequenceLength;

            if (bytes < 0)
            {
                break;
            }

            length += rune.Utf16SequenceLength;
        }

        return text[..length];
    }

    private static string[] Rest(IReadOnlyList<string> positionals)
    {
        var rest = new string[positionals.Count - 2];

        for (var at = 0; at < rest.Length; at++)
        {
            rest[at] = positionals[at + 2];
        }

        return rest;
    }

    private ToolExitCode List(string input, bool unbounded, ToolConsole console, bool json)
    {
        using var document = opener.Open(input, allowEncrypted: false, unbounded);
        var listed = ListOf(document);

        if (json)
        {
            console.WriteJson((listed, document.Diagnostics), static (writer, state) =>
            {
                writer.WriteStartObject();
                writer.WriteString("$schema", SchemaUri);
                writer.WriteString("action", "list");
                WriteAttachments(writer, "attachments", state.listed, numbered: true);
                writer.WriteDiagnostics("diagnostics", state.Diagnostics);
                writer.WriteEndObject();
            });
        }
        else
        {
            var writer = console.Out;
            writer.WriteLine($"{Count(listed.Length)} in {input.Printable()}{(listed.Length > 0 ? ":" : ".")}");

            for (var at = 0; at < listed.Length; at++)
            {
                writer.WriteLine($"  {at + 1,3}  {Describe(listed[at])}");
            }

            writer.WriteDiagnosticLines(document.Diagnostics);
        }

        return ToolExitCode.Success;
    }

    private ToolExitCode Extract(string input, bool unbounded, string[] numbers, string directory, ToolConsole console, bool json)
    {
        using var document = opener.Open(input, allowEncrypted: false, unbounded);
        var listed = ListOf(document);
        var named = numbers.Length == 0 ? All(listed.Length) : Resolve(numbers, listed.Length);
        var written = new List<(int Number, string Path, long Bytes)>(named.Count);
        var skipped = new List<int>();
        var targets = Targets(listed, named, directory, skipped);

        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ToolOutputException($"{directory}: {exception.Message}", exception);
        }

        foreach (var (number, target) in targets)
        {
            written.Add((number, target, Write(listed[number - 1].OpenRead, target)));
        }

        if (json)
        {
            console.WriteJson((listed, written, skipped, document.Diagnostics), static (writer, state) =>
            {
                writer.WriteStartObject();
                writer.WriteString("$schema", SchemaUri);
                writer.WriteString("action", "extract");
                writer.WriteStartArray("files");

                foreach (var (number, path, bytes) in state.written)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("number", number);
                    writer.WriteString("fileName", state.listed[number - 1].FileName);
                    writer.WriteString("writtenAs", Path.GetFileName(path));
                    writer.WriteNumber("bytes", bytes);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteStartArray("skipped");

                foreach (var number in state.skipped)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("number", number);
                    writer.WriteString("fileName", state.listed[number - 1].FileName);
                    writer.WriteString("reason", "notEmbedded");
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteDiagnostics("diagnostics", state.Diagnostics);
                writer.WriteEndObject();
            });
        }
        else
        {
            var writer = console.Out;
            writer.WriteLine($"Extracted {Count(written.Count)} into {directory.Printable()}{(written.Count + skipped.Count > 0 ? ":" : ".")}");

            foreach (var (number, path, bytes) in written)
            {
                writer.WriteLine($"  {number,3}  {Path.GetFileName(path).Printable()}, {bytes} bytes");
            }

            foreach (var number in skipped)
            {
                writer.WriteLine($"  {number,3}  {listed[number - 1].FileName.Printable()}: skipped, the document names the file but does not embed it");
            }

            writer.WriteDiagnosticLines(document.Diagnostics);
        }

        return ToolExitCode.Success;
    }

    /// <summary>
    /// Where each attachment named is written: a name of its own in <paramref name="directory"/>, made unique among the
    /// others as <c>name~2.ext</c>, and refused when a file holds it already; the ones with no bytes go to
    /// <paramref name="skipped"/>.
    /// </summary>
    private static List<(int Number, string Path)> Targets(PdfAttachment[] listed, List<int> named, string directory, List<int> skipped)
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new List<(int, string)>(named.Count);

        foreach (var index in named)
        {
            var attachment = listed[index];

            if (!attachment.HasContent)
            {
                skipped.Add(index + 1);
                continue;
            }

            var name = SafeFileName(attachment.FileName, index + 1);
            var unique = name;

            for (var copy = 2; !taken.Add(unique); copy++)
            {
                unique = $"{Path.GetFileNameWithoutExtension(name)}~{copy}{Path.GetExtension(name)}";
            }

            var path = Path.Combine(directory, unique);

            if (File.Exists(path) || Directory.Exists(path))
            {
                throw new ToolOutputException($"{path}: the file exists already; nothing was extracted.");
            }

            targets.Add((index + 1, path));
        }

        return targets;
    }

    /// <summary>Writes what <paramref name="content"/> opens to <paramref name="path"/>, a file made for it and deleted if it cannot be written whole.</summary>
    internal static long Write(Func<Stream> content, string path)
    {
        FileStream? target = null;

        try
        {
            using (target = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var source = content())
            {
                source.CopyTo(target);
                return target.Length;
            }
        }
        // The last is what .NET on Linux throws for a file longer than its file system holds.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            // Only a file this run created is deleted: CreateNew refuses one that exists.
            if (target is not null)
            {
                File.Delete(path);
            }

            throw new ToolOutputException($"{path}: {exception.WithoutParameter()}", exception);
        }
    }

    private ToolExitCode Edit(string input, AttachmentAction action, string[] rest, ToolArguments arguments, ToolConsole console, bool json, CancellationToken cancellationToken)
    {
        if (rest.Length == 0)
        {
            throw new ToolUsageException(action == AttachmentAction.Add
                ? "Missing argument: the files to attach."
                : "Missing argument: the numbers of the files to remove, as list shows them.");
        }

        var output = arguments.Required(Output);

        // The document may be written over itself, as an edit; a file to attach may not be lost to it.
        if (action == AttachmentAction.Add && !OutputFile.SameFile(input, output) && rest.Any(path => OutputFile.SameFile(path, output)))
        {
            throw new ToolUsageException($"{output}: is a file to attach, which the document would replace.");
        }

        var specs = action == AttachmentAction.Add ? Specs(rest, arguments) : [];
        var options = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
        };
        using var file = OutputFile.For(output, arguments, console, input);
        EditResult result;

        using (var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name)))
        {
            DocumentOpener.Settle(document);
            var before = ListOf(document);
            var page = arguments.Value(Page.Name) is { } number ? PageOf(number, document.Pages.Count) : (PdfPageIndex?)null;
            var edited = action == AttachmentAction.Add
                ? Add(document.Attachments, specs, page, input)
                : Remove(document.Attachments, before, Resolve(rest, before.Length));
            var saved = DocumentSaver.Save(document, file, options, input, cancellationToken);
            result = new EditResult(action, edited, before.Length, document.Attachments.Count, saved);
        }

        file.Commit();

        if (json)
        {
            console.WriteJson(result, static (writer, result) =>
            {
                writer.WriteStartObject();
                writer.WriteString("$schema", SchemaUri);
                writer.WriteString("action", result.Action.ToCamelCase());
                WriteAttachments(writer, "attachments", result.Edited, numbered: false);
                writer.WriteStartObject("count");
                writer.WriteNumber("before", result.Before);
                writer.WriteNumber("after", result.After);
                writer.WriteEndObject();
                writer.WriteString("mode", result.Saved.Mode.ToCamelCase());
                writer.WriteString("version", result.Saved.Version.Value);
                writer.WriteNumber("bytesWritten", result.Saved.BytesWritten);
                writer.WriteOperationEntries("report", result.Saved.Report);
                writer.WriteDiagnostics("diagnostics", result.Saved.Diagnostics);
                writer.WriteEndObject();
            });
        }
        else
        {
            var writer = console.Out;
            var verb = action == AttachmentAction.Add ? "Attached" : "Removed";
            var mode = result.Saved.Mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite";
            writer.WriteLine($"{verb} {Count(result.Edited.Length)} into {output.Printable()}: {Count(result.After)}, {mode}, {result.Saved.BytesWritten} bytes.");

            foreach (var attachment in result.Edited)
            {
                writer.WriteLine($"       {Describe(attachment)}");
            }

            writer.WriteCountsByCode(result.Saved.Report);
        }

        return ToolExitCode.Success;
    }

    private static PdfAttachmentSpec[] Specs(string[] paths, ToolArguments arguments)
    {
        var key = arguments.Value(Key.Name);

        if (key is not null && paths.Length > 1)
        {
            throw new ToolUsageException($"Option '{Key.Name}' names one file's key: attach one file with it.");
        }

        var relationship = arguments.Value(Relationship.Name) is { } name
            ? PdfAssociatedFileRelationship.TryCreate(name, out var related)
                ? related
                : throw new ToolUsageException($"Invalid relationship '{name.Printable()}': a name such as Source, Data, Alternative, Supplement or Unspecified.")
            : (PdfAssociatedFileRelationship?)null;
        var specs = new PdfAttachmentSpec[paths.Length];

        for (var at = 0; at < paths.Length; at++)
        {
            var path = paths[at];

            if (!File.Exists(path))
            {
                throw new ToolInputException($"{path}: no such file.");
            }

            PdfAttachmentSpec spec;

            try
            {
                spec = new PdfAttachmentSpec(Path.GetFileName(path), () => File.OpenRead(path))
                {
                    Key = key,
                    Description = arguments.Value(Description.Name),
                    Relationship = relationship,
                    IsPdfA = arguments.Has(PdfA.Name),
                    Collision = arguments.Has(Rename.Name) ? PdfAttachmentCollision.Rename : PdfAttachmentCollision.Refuse,
                };
            }
            catch (ArgumentException)
            {
                throw new ToolUsageException($"{(key ?? path).Printable()}: no PDF text string can hold it.");
            }

            specs[at] = arguments.Value(Mime.Name) is { } mime ? WithMediaType(spec, mime) : spec;
        }

        return specs;
    }

    private static PdfAttachmentSpec WithMediaType(PdfAttachmentSpec spec, string mime)
    {
        try
        {
            return spec with { MimeType = mime };
        }
        catch (ArgumentException)
        {
            throw new ToolUsageException($"Invalid media type '{mime.Printable()}': a type and a subtype separated by a slash, as text/xml.");
        }
    }

    private static PdfAttachment[] Add(IPdfAttachmentCollection attachments, PdfAttachmentSpec[] specs, PdfPageIndex? page, string input)
    {
        var added = new PdfAttachment[specs.Length];

        for (var at = 0; at < specs.Length; at++)
        {
            try
            {
                added[at] = page is { } index ? attachments.Add(index, specs[at]) : attachments.Add(specs[at]);
            }
            catch (InvalidOperationException exception)
            {
                throw new ToolInputException($"{input}: {exception.Message} Run adpdf repair first.", exception);
            }
            catch (ArgumentException)
            {
                var key = specs[at].Key ?? specs[at].FileName;
                throw new ToolUsageException($"{input}: the document holds a file under the key {key.Printable()} already: pass {Key.Name} for another key, or {Rename.Name}.");
            }
        }

        return added;
    }

    private static PdfAttachment[] Remove(IPdfAttachmentCollection attachments, PdfAttachment[] listed, List<int> named)
    {
        var removed = new PdfAttachment[named.Count];

        for (var at = 0; at < removed.Length; at++)
        {
            removed[at] = listed[named[at]];

            try
            {
                attachments.Remove(removed[at]);
            }
            catch (ArgumentException exception)
            {
                if (!LeftWithAnother(removed.AsSpan(0, at), removed[at]))
                {
                    throw new ToolInputException(
                        $"attachment {named[at] + 1} is no longer found once those named before it are removed: remove one at a time, and list between.", exception);
                }
            }
        }

        return removed;
    }

    /// <summary>Tells whether <paramref name="attachment"/> is a file of an annotation that left its page with a file already removed, as a pin does, which PDF/A-3 has listed at two levels.</summary>
    private static bool LeftWithAnother(ReadOnlySpan<PdfAttachment> removed, PdfAttachment attachment)
    {
        foreach (var other in removed)
        {
            if (attachment.Annotation is { } pin && other.Annotation == pin)
            {
                return true;
            }
        }

        return false;
    }

    private static PdfAttachment[] ListOf(IPdfDocument document)
    {
        // The opener refuses an encrypted document, the one whose listing throws.
        return [.. document.Attachments];
    }

    /// <summary>The attachments the numbers name, counted from 1 as <c>list</c> shows them, as indexes, in the order written, each once.</summary>
    private static List<int> Resolve(string[] numbers, int count)
    {
        var named = new List<int>(numbers.Length);
        var seen = new bool[count];

        foreach (var text in numbers)
        {
            if (text.Length == 0 || text[0] is < '0' or > '9'
                || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number == 0)
            {
                throw new ToolUsageException($"Invalid attachment number '{text.Printable()}': a number from 1, as list shows it.");
            }

            if (number > count)
            {
                throw new ToolUsageException(count == 0
                    ? $"Invalid attachment number '{text}': the document carries no file."
                    : $"Invalid attachment number '{text}': the document carries {Count(count)}.");
            }

            if (!seen[number - 1])
            {
                seen[number - 1] = true;
                named.Add(number - 1);
            }
        }

        return named;
    }

    private static List<int> All(int count)
    {
        var all = new List<int>(count);

        for (var index = 0; index < count; index++)
        {
            all.Add(index);
        }

        return all;
    }

    private static PdfPageIndex PageOf(string value, int count) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= count
            ? (PdfPageIndex)(number - 1)
            : throw new ToolUsageException($"Invalid page '{value.Printable()}': a page number from 1 to {count}.");

    private static void RefuseStrayOptions(ToolArguments arguments, AttachmentAction action)
    {
        if (action is not AttachmentAction.Add)
        {
            Refuse(AddOptions, "add");
        }

        if (action is AttachmentAction.List or AttachmentAction.Extract)
        {
            Refuse(EditOptions, "add and remove");
        }

        if (action == AttachmentAction.List && arguments.Has(Output.Name))
        {
            throw new ToolUsageException($"Option '{Output.Name}' goes with extract, add and remove only.");
        }

        if (arguments.Has(Page.Name) && (arguments.Has(Key.Name) || arguments.Has(Rename.Name)))
        {
            throw new ToolUsageException($"A page's files have no key: '{Page.Name}' goes without '{Key.Name}' and '{Rename.Name}'.");
        }

        void Refuse(ToolOption[] options, string owners)
        {
            foreach (var option in options)
            {
                if (arguments.Has(option.Name))
                {
                    throw new ToolUsageException($"Option '{option.Name}' goes with {owners} only.");
                }
            }
        }
    }

    private static AttachmentAction ActionOf(string value) => value switch
    {
        "list" => AttachmentAction.List,
        "extract" => AttachmentAction.Extract,
        "add" => AttachmentAction.Add,
        "remove" => AttachmentAction.Remove,
        _ => throw new ToolUsageException($"Unknown action '{value.Printable()}': list, extract, add or remove."),
    };

    private static string Count(int count) => count == 1 ? "1 attachment" : $"{count} attachments";

    /// <summary>One attachment on one line: where it is held, its key and name, then what the document says of it.</summary>
    private static string Describe(PdfAttachment attachment)
    {
        var builder = new StringBuilder();
        var place = attachment.Level switch
        {
            PdfAttachmentLevel.Document => "document",
            PdfAttachmentLevel.Page => $"page {attachment.Page!.Value.Value + 1}",
            _ when attachment.Annotation is null => $"annotation on page {attachment.Page!.Value.Value + 1}",
            _ => $"annotation {attachment.Annotation!.Value.Number} {attachment.Annotation.Value.Generation} on page {attachment.Page!.Value.Value + 1}",
        };
        builder.Append(place).Append(": ").Append(attachment.FileName.Printable());

        if (attachment.Key is { } key && key != attachment.FileName)
        {
            builder.Append(" (key ").Append(key.Printable()).Append(')');
        }

        var details = new List<string>(4);

        if (attachment.MimeType is { } mime)
        {
            details.Add(mime.Printable());
        }

        if (attachment.Size is { } size)
        {
            details.Add($"{size} bytes");
        }

        if (attachment.IsAssociated)
        {
            details.Add(attachment.Relationship is { } relationship ? $"associated as {relationship.Value.Printable()}" : "associated");
        }

        if (!attachment.HasContent)
        {
            details.Add("not embedded");
        }

        if (details.Count > 0)
        {
            builder.Append(", ").AppendJoin(", ", details);
        }

        return builder.ToString();
    }

    /// <summary>The attachments, numbered from 1 as <c>list</c> shows them when <paramref name="numbered"/> is set.</summary>
    private static void WriteAttachments(Utf8JsonWriter writer, string name, PdfAttachment[] attachments, bool numbered)
    {
        writer.WriteStartArray(name);

        for (var at = 0; at < attachments.Length; at++)
        {
            var attachment = attachments[at];
            writer.WriteStartObject();

            if (numbered)
            {
                writer.WriteNumber("number", at + 1);
            }

            writer.WriteString("level", attachment.Level.ToCamelCase());

            if (attachment.Page is { } page)
            {
                writer.WriteNumber("pageIndex", page);
            }

            if (attachment.Annotation is { } annotation)
            {
                writer.WriteObjectId("annotation", annotation);
            }

            if (attachment.Key is { } key)
            {
                writer.WriteString("key", key);
            }

            writer.WriteString("fileName", attachment.FileName);

            if (attachment.Description is { } description)
            {
                writer.WriteString("description", description);
            }

            if (attachment.MimeType is { } mime)
            {
                writer.WriteString("mimeType", mime);
            }

            if (attachment.Size is { } size)
            {
                writer.WriteNumber("size", size);
            }

            if (attachment.CreationDate is { } created)
            {
                writer.WriteString("creationDate", created);
            }

            if (attachment.ModificationDate is { } modified)
            {
                writer.WriteString("modificationDate", modified);
            }

            if (!attachment.CheckSum.IsEmpty)
            {
                writer.WriteString("checkSum", Convert.ToHexStringLower(attachment.CheckSum.Span));
            }

            writer.WriteBoolean("associated", attachment.IsAssociated);

            if (attachment.Relationship is { } relationship)
            {
                writer.WriteString("relationship", relationship.Value);
            }

            writer.WriteBoolean("embedded", attachment.HasContent);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private enum AttachmentAction
    {
        List,
        Extract,
        Add,
        Remove,
    }

    private sealed record EditResult(AttachmentAction Action, PdfAttachment[] Edited, int Before, int After, PdfSaveResult Saved);
}
