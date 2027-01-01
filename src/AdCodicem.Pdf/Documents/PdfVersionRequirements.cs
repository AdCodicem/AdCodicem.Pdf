using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The minimum version of PDF each feature a save writes needs (ADR 40), one constant a row, with its source in ISO 32000-2,
/// and the version a save writes: the later of the caller's choice and that minimum, each raise reported.
/// </summary>
/// <remarks>
/// <para>
/// A version is held as ten times its value — 17 for 1.7 — so that versions compare as integers. The rows a later milestone
/// adds go here, with their source: ADR 40 asks each feature to state the version it needs. Associated files add none:
/// ISO 19005-3 brought <c>/AF</c> into PDF 1.7-based files.
/// </para>
/// <para>
/// The version is worked out before the header is written, the first bytes of the file, so a row is read from what the save
/// knows before it writes an object: the version the document declares, its catalog's <c>/Extensions</c>, the sections the
/// save writes, and the caller's own values — the change set's objects, each walked in its direct content, a string of the
/// file's carried into one of them included, as <see cref="PdfDictionary.Clone"/> keeps a scalar as it is: that one counts as
/// the caller's. A UTF-8 text string the file itself holds elsewhere is written as read and raises nothing: a file that declares a version below 2.0 and holds
/// one was invalid as read, which the validator reports, and a rewrite changes nothing the caller did not change.
/// </para>
/// <para>
/// The UTF-8 row over-approximates, on the side of a later version: it counts every object of the change set, one the
/// rewrite then leaves out as unreachable included, since which are reachable is known only once written; and every
/// string whose bytes begin with UTF-8's byte order mark, a byte string of the caller's that happens to begin so included, since
/// whether a string is text depends on where it stands.
/// </para>
/// </remarks>
internal static class PdfVersionRequirements
{
    /// <summary>Page labels (ISO 32000-2, 12.4.2, and Table 29, the catalog's <c>/PageLabels</c>): PDF 1.3.</summary>
    public const int PageLabels = 13;

    /// <summary>Layers (ISO 32000-1, 8.11, optional content): PDF 1.5.</summary>
    public const int OptionalContent = 15;

    /// <summary>A visibility expression, what a content waits on said with and, or and not (ISO 32000-1, 8.11.2.2): PDF 1.6.</summary>
    public const int LayerExpression = 16;

    /// <summary>A watermark annotation (ISO 32000-1, 12.5.6.22): PDF 1.6.</summary>
    public const int WatermarkAnnotation = 16;

    /// <summary>A cross-reference stream (ISO 32000-2, 7.5.8) or an object stream (7.5.7) the save writes: PDF 1.5.</summary>
    public const int CrossReferenceStream = 15;

    /// <summary>A developer extension under the <c>ISO_</c> prefix, ISO/TS 32001 to 32004 among them (7.12): PDF 2.0.</summary>
    public const int IsoExtension = 20;

    /// <summary>A text string encoded in UTF-8, behind its byte order mark (7.9.2.2): PDF 2.0.</summary>
    public const int Utf8TextString = 20;

    /// <summary>The version a document that declares none is written in, as a new document is: PDF 1.7.</summary>
    public const int NewDocument = 17;

    /// <summary>The latest version ISO 32000 defines: PDF 2.0.</summary>
    public const int Latest = 20;

    private static readonly PdfName ExtensionsKey = PdfName.Get("Extensions");

    /// <summary>The byte order mark a UTF-8 text string begins with (ISO 32000-2, 7.9.2.2).</summary>
    private static ReadOnlySpan<byte> Utf8Mark => [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// Works out the version a save of <paramref name="document"/> writes: the later of <paramref name="choice"/> — the
    /// version the document declares, when null — and the minimum the document needs, reporting into
    /// <paramref name="diagnostics"/> a declared version ISO 32000 does not define and each raise.
    /// </summary>
    /// <param name="document">The document saved.</param>
    /// <param name="choice">The caller's choice, or null for the version the document declares.</param>
    /// <param name="crossReferenceStreams">Whether the save writes a cross-reference stream or object streams.</param>
    /// <param name="diagnostics">The save's own record.</param>
    /// <returns>The version written, ten times its value.</returns>
    public static int Resolve(PdfDocument document, PdfOutputVersion? choice, bool crossReferenceStreams, PdfDiagnostics diagnostics) =>
        Resolve(document, choice, crossReferenceStreams, diagnostics, out _);

    /// <summary>
    /// Works out the version a save of <paramref name="document"/> writes, as
    /// <see cref="Resolve(PdfDocument, PdfOutputVersion?, bool, PdfDiagnostics)"/> does, and gives the version the document
    /// declares, as ISO 32000 defines one: what an incremental update, which cannot change the header, raises through the
    /// catalog's <c>/Version</c> when the version written is later.
    /// </summary>
    /// <param name="document">The document saved.</param>
    /// <param name="choice">The caller's choice, or null for the version the document declares.</param>
    /// <param name="crossReferenceStreams">Whether the save writes a cross-reference stream or object streams.</param>
    /// <param name="diagnostics">The save's own record.</param>
    /// <param name="declared">The version the document declares, ten times its value.</param>
    /// <returns>The version written, ten times its value.</returns>
    public static int Resolve(PdfDocument document, PdfOutputVersion? choice, bool crossReferenceStreams, PdfDiagnostics diagnostics, out int declared)
    {
        var minimum = Least(document, crossReferenceStreams, diagnostics, out declared, out var cause);
        var target = choice switch
        {
            PdfOutputVersion.Pdf17 => 17,
            PdfOutputVersion.Pdf20 => 20,
            _ => declared,
        };

        if (minimum <= target)
        {
            return target;
        }

        diagnostics.Add(
            PdfDiagnosticSeverity.Information,
            PdfDiagnosticCode.WriteVersionRaised,
            $"The version written was raised from {Format(target)} to {Format(minimum)}: {cause} needs it.");
        return minimum;
    }

    /// <summary>
    /// Works out the least version a save of <paramref name="document"/> can write, whatever its caller chooses: the later of
    /// the one the document declares and the one what it holds needs, with what needs it, as a message words it. A document
    /// made of parts names it when a part's needs raise its version.
    /// </summary>
    /// <param name="document">The document saved.</param>
    /// <param name="crossReferenceStreams">Whether the save writes a cross-reference stream or object streams.</param>
    /// <param name="diagnostics">Where a declared version ISO 32000 does not define is reported.</param>
    /// <param name="declared">The version the document declares, ten times its value.</param>
    /// <param name="cause">What needs the version: <c>the version the document declares, 1.7,</c>, say.</param>
    /// <returns>The version, ten times its value.</returns>
    public static int Least(PdfDocument document, bool crossReferenceStreams, PdfDiagnostics diagnostics, out int declared, out string cause)
    {
        var catalog = document.Catalog;
        var floor = Declared(document.Version?.Value, catalog, diagnostics);
        declared = floor;
        var minimum = floor;
        cause = $"the version the document declares, {Format(floor)},";

        foreach (var extension in PdfDeveloperExtensions.Read(catalog.GetDictionary(ExtensionsKey)).Extensions)
        {
            if (extension.IsIso)
            {
                Require(ref minimum, ref cause, IsoExtension, string.Create(CultureInfo.InvariantCulture, $"the developer extension ISO_ of level {extension.Level} the catalog's /Extensions names, which PDF 2.0 alone defines,"));
            }
            else if (TryParse(extension.BaseVersion, out var baseVersion) && baseVersion >= 10)
            {
                Require(ref minimum, ref cause, Normalize(baseVersion), string.Create(CultureInfo.InvariantCulture, $"the developer extension {extension.Prefix.Value} of level {extension.Level} the catalog's /Extensions names, on base version {extension.BaseVersion},"));
            }
        }

        if (crossReferenceStreams)
        {
            Require(ref minimum, ref cause, CrossReferenceStream, "the cross-reference stream the save writes");
        }

        if (document.Changes is { } changes)
        {
            if (changes.Required() is { } required)
            {
                Require(ref minimum, ref cause, required.Version, required.Cause);
            }

            // The first object by number that holds one: of the changes, or of the pages a repair attaches again, which the
            // repair looked through as it attached them (#849).
            var first = changes.Reattachment?.FirstUtf8;

            foreach (var change in document.WrittenChanges())
            {
                if (first is { } page && page.Number < change.Id.Number)
                {
                    break;
                }

                if ((changes.Reattachment?.Shared(change.Id.Number) ?? change.Value) is { } value && HoldsUtf8Text(value))
                {
                    first = change.Id;
                    break;
                }
            }

            if (first is { } holder)
            {
                Require(ref minimum, ref cause, Utf8TextString, string.Create(CultureInfo.InvariantCulture, $"the UTF-8 text string in object {holder.Number} {holder.Generation}, which the caller set,"));
            }
        }

        return minimum;
    }

    /// <summary>Formats a version held as ten times its value, such as <c>1.7</c> for 17.</summary>
    public static string Format(int version) => string.Create(CultureInfo.InvariantCulture, $"{version / 10}.{version % 10}");

    /// <summary>Reads a version written as one digit, a period and one digit, as ten times its value.</summary>
    public static bool TryParse(string? text, out int version)
    {
        version = 0;

        if (text is not [>= '0' and <= '9', '.', >= '0' and <= '9'])
        {
            return false;
        }

        version = ((text[0] - '0') * 10) + (text[2] - '0');
        return true;
    }

    /// <summary>
    /// The version a declared one ISO 32000 does not define is read as: one between 1.7 and 2.0 as 1.7, one above 2.0 as
    /// 2.0, one below 1.0 as a document that declares none, in 1.7; a defined one as it is.
    /// </summary>
    public static int Normalize(int version) => version switch
    {
        < 10 => NewDocument,
        > Latest => Latest,
        > 17 and < Latest => 17,
        _ => version,
    };

    /// <summary>
    /// The version the document declares — the later of <paramref name="declared"/>, worked out as the document opened, and
    /// the <c>/Version</c> of <paramref name="catalog"/>, the change set's where the caller changed it; the catalog's alone
    /// when the header names none —, read as ISO 32000 defines one, and reported when it names none it defines.
    /// </summary>
    private static int Declared(string? declared, PdfDictionary? catalog, PdfDiagnostics diagnostics)
    {
        var current = catalog.GetName(PdfName.Version)?.Value is [>= '0' and <= '9', '.', >= '0' and <= '9'] written ? written : null;

        if (declared is null && current is not null)
        {
            // A header that names no version leaves the catalog's the one declaration the document makes: dropping it would
            // write a document below the version it declares.
            diagnostics.Warn(
                PdfDiagnosticCode.WriteVersionUnknown,
                $"The document's header names no version: the {current} its catalog's /Version names was taken.");
            declared = current;
        }
        else if (declared is not null && current is not null && string.CompareOrdinal(current, declared) > 0)
        {
            declared = current;
        }

        if (!TryParse(declared, out var version))
        {
            diagnostics.Warn(
                PdfDiagnosticCode.WriteVersionUnknown,
                $"The document declares no version — its header names none, nor its catalog —: it was written as a new document is, in {Format(NewDocument)}.");
            return NewDocument;
        }

        var normalized = Normalize(version);

        if (normalized != version)
        {
            diagnostics.Warn(
                PdfDiagnosticCode.WriteVersionUnknown,
                $"The document declares the version {declared}, which ISO 32000 does not define: it was read as {Format(normalized)}.");
        }

        return normalized;
    }

    /// <summary>Raises <paramref name="minimum"/> to <paramref name="version"/> when it is later, <paramref name="why"/> its cause.</summary>
    private static void Require(ref int minimum, ref string cause, int version, string why)
    {
        if (version > minimum)
        {
            minimum = version;
            cause = why;
        }
    }

    /// <summary>
    /// Whether <paramref name="value"/>'s direct content — the value, the entries and items of its containers, a stream's
    /// dictionary — holds a string whose bytes begin with UTF-8's byte order mark. References are not followed: what they
    /// name is the file's, or another change of the set's. A container met twice — a value of the caller's that holds
    /// itself — is walked once.
    /// </summary>
    internal static bool HoldsUtf8Text(PdfObject value)
    {
        var pending = new Stack<PdfObject>();
        var seen = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
        pending.Push(value);

        while (pending.TryPop(out var current))
        {
            switch (current)
            {
                case PdfString text when text.Bytes.Span.StartsWith(Utf8Mark):
                    return true;
                case PdfStream stream:
                    pending.Push(stream.Dictionary);
                    break;
                case PdfDictionary dictionary when seen.Add(dictionary):
                    foreach (var (_, entry) in dictionary)
                    {
                        pending.Push(entry);
                    }

                    break;
                case PdfArray array when seen.Add(array):
                    foreach (var item in array)
                    {
                        pending.Push(item);
                    }

                    break;
            }
        }

        return false;
    }
}
