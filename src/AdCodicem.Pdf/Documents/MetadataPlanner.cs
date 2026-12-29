using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Works out what a full rewrite writes of the document's two forms of metadata — the document information dictionary and
/// the XMP packet of the catalog's <c>/Metadata</c> — for the nine entries the dictionary has an XMP equivalent for (ADR 40;
/// M03, *PDF 2.0 output*).
/// </summary>
/// <remarks>
/// <para>
/// In <b>PDF 2.0 output</b>, which deprecates every entry of the dictionary but the two dates, the seven others are carried
/// into the packet and removed from the dictionary; the dates stay, and the packet is given those it lacks. XMP is
/// authoritative: a value the packet holds that differs from the dictionary's wins, and the difference is reported — the
/// dictionary's date taking the packet's. The exception is what the caller changed, entry by entry, as 1.7 output brings
/// it in step: an entry of the dictionary given a value other than the file's leads the packet, where the caller did not
/// change that property of the packet; one the file held and the caller removed takes the packet's value out — so a
/// dictionary removed whole takes the nine values it held out of the packet too. A dictionary left with nothing is not
/// written. A document claiming PDF/A-1, 2 or 3, which those parts write in a 1.n file, no longer conforms, reported
/// <see cref="PdfDiagnosticCode.WriteConformanceLost"/>: the packet's <c>pdfaid</c> properties are kept as written, and are
/// now false.
/// </para>
/// <para>
/// In <b>1.7 output</b> — any version below 2.0 — nothing changes unless the change set touches one of the two forms: then
/// the other is brought in step for the nine entries, entry by entry: what the caller changed in one form — a value other
/// than the file's, or an entry of <c>/Info</c> the file held with a value taken out — leads the other, which takes the
/// value or loses it (#643); a property taken out of the packet does not, a caller who writes a new packet rarely meaning
/// to drop what <c>/Info</c> holds; where they changed an entry in both forms, XMP leads, the difference reported. An entry neither form's edit touched is given to the form that lacks it, and
/// where the two disagree, XMP wins, reported as a conflict. A round trip touches neither, and a file whose two forms
/// disagree keeps its disagreement.
/// </para>
/// <para>
/// An empty value carries nothing, in either form: an empty text of <c>/Info</c> is never added to the packet, and an empty
/// value of the packet — an empty <c>rdf:li</c>, an empty array, an empty property element; not one of white space, which
/// is text — is read as no value, so that
/// it never displaces a value of <c>/Info</c>, never conflicts with one and is never given to <c>/Info</c>; where
/// <c>/Info</c> holds a value, it takes the empty one's place. A value <c>/Info</c> gives the packet replaces only what the
/// packet read of the property: a language alternative keeps its items in other languages, the value written as its
/// <c>x-default</c> item and in any item that held the value replaced, and <c>dc:creator</c>, held as more than one item, is written item by item, <c>/Author</c>'s value
/// split at each <c>"; "</c>, as the reader joins them (<see cref="XmpPacketWriter.Edit"/>); an entry an assembly's
/// information gives replaces the base part's in every language. An entry cleared or removed
/// takes the whole property out, its other languages with it, which would otherwise read as its value.
/// </para>
/// <para>
/// A packet that does not parse — not well-formed, a document type declared, not text in its encoding, no <c>rdf:RDF</c>
/// to add to — changes nothing: the dictionary keeps its entries, reported (<see cref="PdfDiagnosticCode.WriteMetadataNotMoved"/>).
/// So does an entry that holds no value of its kind, or text XML cannot hold. A guard the packet's decoding reaches is
/// reported under its own <c>limit.*</c> code, which names the <see cref="PdfReaderLimits"/> property that lifts it — and
/// so is one the decoding of the file's own packet reaches, which the caller replaced: that packet then tells none of the
/// caller's properties apart, and theirs is edited all the same. A
/// document without a packet is given one when there is something to put in it, its stream uncompressed, as PDF/A asks.
/// </para>
/// </remarks>
internal static class MetadataPlanner
{
    private static readonly PdfName MetadataType = PdfName.Get("Metadata");
    private static readonly PdfName Xml = PdfName.Get("XML");

    /// <summary>The stream entries a packet written by the library does not keep: it is written uncompressed, in the file.</summary>
    private static readonly PdfName[] StreamEntriesDropped =
        [PdfName.Length, PdfName.Filter, PdfName.DecodeParms, PdfName.Get("DL"), PdfName.Get("F"), PdfName.Get("FFilter"), PdfName.Get("FDecodeParms")];

    /// <summary>Works out the plan for a full rewrite of <paramref name="document"/> in <paramref name="version"/>, reporting into <paramref name="diagnostics"/>.</summary>
    /// <param name="document">The document saved.</param>
    /// <param name="version">The version written, ten times its value.</param>
    /// <param name="diagnostics">The save's own record.</param>
    public static MetadataPlan Plan(PdfDocument document, int version, PdfDiagnostics diagnostics)
    {
        var pdf20 = version >= PdfVersionRequirements.Latest;
        var trailer = document.Trailer;
        var catalog = document.Catalog!;
        var changes = document.Changes;

        var infoTouched = changes is not null
            && (changes.InfoChanged || (trailer.GetRaw(PdfName.Info) is PdfReference info && changes.Holds(info.Id.Number)));
        var metadataEntry = catalog.GetRaw(PdfName.Metadata);
        var xmpTouched = changes is not null
            && (metadataEntry is PdfReference metadata
                ? changes.Holds(metadata.Id.Number)
                : metadataEntry is PdfStream && trailer.GetRaw(PdfName.Root) is PdfReference root && changes.Holds(root.Id.Number));

        if (!pdf20 && !infoTouched && !xmpTouched)
        {
            return MetadataPlan.None;
        }

        var infoDictionary = InfoOf(trailer);
        var stream = metadataEntry.Resolved() as PdfStream;
        XmpPacket? packet = null;

        if (stream is not null)
        {
            // A packet whose data does not decode whole — a filter failed, left it encoded or a guard cut it — may read as
            // well-formed and lack its end: it is not edited.
            var decoding = new PdfDiagnostics();
            var start = decoding.GetMark();
            var bytes = PdfFilterPipeline.Decode(stream, decoding, out var leftEncoded, out var cutByGuard);
            var reason = "its data does not decode whole";

            // The claim is read from these bytes as the save's cross-reference output reads it (PdfAClaim), in a packet that
            // does not parse too: the stream is decoded once here.
            if (pdf20 && PdfAClaim.Part(bytes.Span) is var part and >= 1 and <= 3)
            {
                diagnostics.Add(
                    PdfDiagnosticSeverity.ConformanceLoss,
                    PdfDiagnosticCode.WriteConformanceLost,
                    string.Create(CultureInfo.InvariantCulture, $"The document claims PDF/A-{part}, whose files are PDF 1.n: written in 2.0, as asked, it no longer conforms, though its metadata still makes the claim."));
            }

            packet = leftEncoded || cutByGuard || Faulted(decoding) ? null : XmpPacketReader.Read(bytes.Span, out reason);
            KeepGuardReports(decoding, start, diagnostics);

            if (packet is null)
            {
                ReportUnread(infoDictionary, pdf20, reason, diagnostics);
                return MetadataPlan.None;
            }
        }

        // The file's own /Info, the change set left aside, tells an entry the caller changed from one they carried over.
        // Each entry's value is read now, the change set aside: one the caller set again unchanged — a dictionary cloned and
        // edited elsewhere — is no change of theirs, and a reference in it would read the change set's object later.
        // An entry the file held with a value — readable or not, but for an empty text, which carries none — is one whose
        // removal is the caller's.
        var fileValues = new string?[XmpPropertyInfo.All.Count];
        var fileHeld = new bool[XmpPropertyInfo.All.Count];

        if (infoTouched)
        {
            document.BeginFileRead();

            try
            {
                var fileTrailer = document.Trailer;
                ReadFileInfo(fileTrailer, fileValues, fileHeld);
            }
            finally
            {
                document.EndFileRead();
            }
        }

        // The file's own packet, likewise, tells a property the caller changed in the packet from one they carried over.
        var filePacketValues = new string?[XmpPropertyInfo.All.Count];

        if (xmpTouched)
        {
            document.BeginFileRead();

            try
            {
                ReadFilePacket(document.Catalog, filePacketValues, diagnostics);
            }
            finally
            {
                document.EndFileRead();
            }
        }

        var state = new State(pdf20, infoTouched, xmpTouched, infoDictionary, fileValues, fileHeld, filePacketValues, packet);

        foreach (var property in XmpPropertyInfo.All)
        {
            state.Settle(property);
        }

        return state.Finish(stream, metadataEntry, diagnostics);
    }

    /// <summary>
    /// Gives the metadata stream that holds <paramref name="packet"/>, uncompressed, with the entries of <paramref name="stream"/>,
    /// the one it takes the place of, that do not say how its data is encoded.
    /// </summary>
    internal static PdfStream Written(byte[] packet, PdfStream? stream = null)
    {
        var dictionary = new PdfDictionary();

        if (stream is not null)
        {
            foreach (var (key, value) in stream.Dictionary)
            {
                if (Array.IndexOf(StreamEntriesDropped, key) < 0)
                {
                    dictionary.Set(key, value);
                }
            }
        }

        dictionary.Set(PdfName.Type, MetadataType);
        dictionary.Set(PdfName.Subtype, Xml);
        return new PdfStream(dictionary, PdfStreamData.FromMemory(packet));
    }

    /// <summary>
    /// Gives the two forms of the metadata of a new document (ADR 40), settled as those of a file whose <c>/Info</c> held
    /// <paramref name="information"/> are: both in 1.7, the packet and the two dates of the dictionary in 2.0. Each is null where nothing is
    /// left for it. Nothing is reported, as nothing is moved: no file held the entries PDF 2.0 deprecates.
    /// </summary>
    public static (PdfDictionary? Info, PdfStream? Packet) New(PdfDocumentInformation information, bool pdf20)
    {
        var info = Info(information);
        var settled = Settle(pdf20, info, fileInfo: null, infoTouched: false, packet: null, filePacket: null, xmpTouched: false, new PdfDiagnostics());
        var written = settled.InfoReplaced ? settled.Info : info;
        return (written is { Count: > 0 } ? written : null, settled.EditsPacket ? Written(XmpPacketWriter.Create(settled.Added)) : null);
    }

    /// <summary>
    /// Settles the nine entries for a document made of parts (M06; #1037), as <see cref="Plan"/> settles them for a full
    /// rewrite: the base part's <c>/Info</c> and packet stand for the file's, <paramref name="info"/> for the dictionary the
    /// caller set, <paramref name="packet"/> for the packet they set, reporting into <paramref name="diagnostics"/>. The
    /// caller's dictionary replaces the base part's whole: each entry it gives is a change, whatever value the base part
    /// held, and an entry the base part's packet holds counts as one the file held, so that an entry the caller leaves out
    /// is taken out of the packet too, and one they give replaces the packet's property in every language, unless
    /// <paramref name="packet"/> changed it.
    /// </summary>
    /// <param name="pdf20">Whether the document is written in PDF 2.0.</param>
    /// <param name="info">The dictionary the document is written with: the caller's, or the base part's.</param>
    /// <param name="fileInfo">The base part's <c>/Info</c>, which tells what entries the base part held; read where <paramref name="infoTouched"/>.</param>
    /// <param name="infoTouched">Whether <paramref name="info"/> is the caller's.</param>
    /// <param name="packet">The packet the document's metadata is written from: the caller's, or the base part's; null for none.</param>
    /// <param name="filePacket">
    /// The base part's packet, null for none: it tells what the caller's packet changes, where <paramref name="xmpTouched"/>,
    /// and what the file held that the caller's dictionary leaves out, where <paramref name="infoTouched"/>.
    /// </param>
    /// <param name="xmpTouched">Whether <paramref name="packet"/> is the caller's.</param>
    /// <param name="diagnostics">The write's own record.</param>
    public static MetadataSettlement Settle(
        bool pdf20,
        PdfDictionary? info,
        PdfDictionary? fileInfo,
        bool infoTouched,
        XmpPacket? packet,
        XmpPacket? filePacket,
        bool xmpTouched,
        PdfDiagnostics diagnostics)
    {
        var fileValues = new string?[XmpPropertyInfo.All.Count];
        var fileHeld = new bool[XmpPropertyInfo.All.Count];

        if (infoTouched)
        {
            ReadInfo(fileInfo, fileValues, fileHeld);

            foreach (var property in XmpPropertyInfo.All)
            {
                // The base part's packet holds the property where it holds any text of it (HoldsText): the caller's
                // dictionary, which replaces the base part's whole, takes it out where it leaves the entry out.
                fileHeld[(int)property.Property] |= filePacket is not null && HoldsText(filePacket, property.Property);
            }

            // Each entry the caller's dictionary gives is theirs, whatever either form of the base part held: none of the base
            // part's values is kept to compare, so that the settling reads every entry given as a change the packet takes.
            Array.Clear(fileValues);
        }

        // The caller's packet changed a property where it holds any text of it that the base part's packet does not hold
        // alike: in any language and at any place, not its first value alone.
        var packetChanged = new bool[XmpPropertyInfo.All.Count];

        if (xmpTouched && packet is not null)
        {
            foreach (var property in XmpPropertyInfo.All)
            {
                packetChanged[(int)property.Property] = HoldsText(packet, property.Property) && !HeldAlike(filePacket, packet, property.Property);
            }
        }

        var state = new State(pdf20, infoTouched, xmpTouched, info, fileValues, fileHeld, new string?[XmpPropertyInfo.All.Count], packet)
        {
            PacketChanged = packetChanged,
        };

        foreach (var property in XmpPropertyInfo.All)
        {
            state.Settle(property);
        }

        return state.Settled(diagnostics);
    }

    /// <summary>
    /// Whether <paramref name="packet"/> holds <paramref name="property"/> with any text: in a form the library does not read,
    /// in its value, or in an item of another language — an empty value alone carrying nothing. A property that stands at
    /// more than one place counts as held, as the reader reads the value of one alone.
    /// </summary>
    private static bool HoldsText(XmpPacket packet, XmpProperty property)
    {
        if (!packet.Has(property))
        {
            return false;
        }

        if (packet.ValueOf(property) is not "" || packet.SpansOf(property).Count > 1)
        {
            return true;
        }

        foreach (var item in packet.OtherLanguagesOf(property))
        {
            if (item.Text.Length > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="filePacket"/> holds <paramref name="property"/> as <paramref name="packet"/>, which holds it,
    /// holds it: as many places; where both read it, the same value and the same items in other languages
    /// (<see cref="SameLanguages"/>), their other places written alike, character for character; where either does
    /// not, every place written alike.
    /// </summary>
    private static bool HeldAlike(XmpPacket? filePacket, XmpPacket packet, XmpProperty property)
    {
        if (filePacket is null)
        {
            return false;
        }

        var places = filePacket.SpansOf(property);
        var others = packet.SpansOf(property);

        if (places.Count != others.Count)
        {
            return false;
        }

        var read = filePacket.ValueOf(property) is not null && packet.ValueOf(property) is not null;

        if (read && (filePacket.ValueOf(property) != packet.ValueOf(property)
            || !SameLanguages(filePacket.OtherLanguagesOf(property), packet.OtherLanguagesOf(property))))
        {
            return false;
        }

        for (var i = 0; i < places.Count; i++)
        {
            // The place both values come from, compared above.
            if (read && i == filePacket.ReadAt(property) && i == packet.ReadAt(property))
            {
                continue;
            }

            if (!filePacket.Text.AsSpan(places[i].Start, places[i].End - places[i].Start)
                .SequenceEqual(packet.Text.AsSpan(others[i].Start, others[i].End - others[i].Start)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether <paramref name="items"/> and <paramref name="others"/> hold the same items in the same order: each language
    /// alike but for case, as BCP 47 tells languages apart, and each text alike.
    /// </summary>
    private static bool SameLanguages(IReadOnlyList<XmpLanguageItem> items, IReadOnlyList<XmpLanguageItem> others)
    {
        if (items.Count != others.Count)
        {
            return false;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (!string.Equals(items[i].Language, others[i].Language, StringComparison.OrdinalIgnoreCase) || items[i].Text != others[i].Text)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gives the document information dictionary <paramref name="trailer"/> names, or null: none where it names the catalog,
    /// as only a damaged file has it, which is no information dictionary to trim — the catalog would be written as the
    /// trimmed copy (<see cref="PdfDocument.SetInfo"/> refuses it alike).
    /// </summary>
    public static PdfDictionary? InfoOf(PdfDictionary trailer) =>
        trailer.GetRaw(PdfName.Info) is PdfReference infoReference && trailer.GetRaw(PdfName.Root) is PdfReference root
            && infoReference.Id.Number == root.Id.Number
                ? null
                : trailer.Get(PdfName.Info) as PdfDictionary;

    /// <summary>
    /// Gives the document information dictionary <paramref name="information"/> describes: each entry it gives, as a save
    /// writes it — a text string, a date to the second with its offset —, in the order of the nine entries.
    /// </summary>
    public static PdfDictionary Info(PdfDocumentInformation information)
    {
        var info = new PdfDictionary();
        Set(info, XmpProperty.Title, information.Title);
        Set(info, XmpProperty.Author, information.Author);
        Set(info, XmpProperty.Subject, information.Subject);
        Set(info, XmpProperty.Keywords, information.Keywords);
        Set(info, XmpProperty.Creator, information.Creator);
        Set(info, XmpProperty.Producer, information.Producer);
        Set(info, XmpProperty.CreationDate, information.CreationDate is { } created ? MetadataDate.Of(created).ToPdf() : null);
        Set(info, XmpProperty.ModDate, information.ModificationDate is { } modified ? MetadataDate.Of(modified).ToPdf() : null);
        return info;

        static void Set(PdfDictionary info, XmpProperty property, string? text)
        {
            if (text is not null)
            {
                info.Set(XmpPropertyInfo.All[(int)property].Key, PdfString.FromText(text));
            }
        }
    }

    /// <summary>
    /// Reads the file's own <c>/Info</c> — none where it names the catalog, as only a damaged file has it — into
    /// <paramref name="values"/> and <paramref name="held"/>, as <see cref="ReadInfo"/> reads a dictionary.
    /// </summary>
    /// <remarks>
    /// A guard the read of the trailer's <c>/Info</c> reaches under <see cref="PdfReaderOptions.ThrowOnLimit"/> is not the
    /// save's to throw, as none <see cref="ReadInfo"/> reaches is: no entry reads as held. The trailer is read before,
    /// outside the catch, as every read of it is.
    /// </remarks>
    private static void ReadFileInfo(PdfDictionary trailer, string?[] values, bool[] held)
    {
        PdfDictionary? fileInfo;

        try
        {
            fileInfo = InfoOf(trailer);
        }
        catch (PdfLimitExceededException)
        {
            return;
        }

        ReadInfo(fileInfo, values, held);
    }

    /// <summary>
    /// Reads <paramref name="fileInfo"/>, the file's own <c>/Info</c>, into <paramref name="values"/>, each entry's value as
    /// its XMP property would hold it, and <paramref name="held"/>, whether the file held the entry with a value: readable or
    /// not, but for an empty text — a date's, or a byte order mark alone, included —, which carries none.
    /// </summary>
    /// <remarks>
    /// A guard the read reaches under <see cref="PdfReaderOptions.ThrowOnLimit"/> is not the save's to throw: the dictionary
    /// is read only to tell the caller's edits apart: an entry not read counts as changed where the caller's dictionary holds
    /// it, and as not held where they removed it, so that removal is not taken as theirs.
    /// </remarks>
    private static void ReadInfo(PdfDictionary? fileInfo, string?[] values, bool[] held)
    {
        try
        {
            foreach (var property in XmpPropertyInfo.All)
            {
                var value = fileInfo.Get(property.Key);
                var read = value is not null && TryReadInfo(property, value, out var text, out _) ? text : null;
                values[(int)property.Property] = read;
                held[(int)property.Property] = value is not null and not PdfNull && read is not "" && !(value is PdfString emptyText && emptyText.ToText().Length == 0);
            }
        }
        catch (PdfLimitExceededException)
        {
            // What was read stands; the rest reads as not held, its values as unknown.
        }
    }

    /// <summary>
    /// Reads the file's own packet, the one the catalog's <c>/Metadata</c> names in the file, into <paramref name="values"/>
    /// — none where its data does not decode whole or does not parse, as the save's own reading refuses it.
    /// </summary>
    /// <remarks>
    /// A guard the reading of the packet's object or its decoding reaches under <see cref="PdfReaderOptions.ThrowOnLimit"/> is
    /// not the save's to throw: the save no longer writes that packet, and every property of the caller's then reads as
    /// changed. The catalog is read before, outside the catch, as every read of it is. A guard reached otherwise is reported
    /// into <paramref name="diagnostics"/>, the save's.
    /// </remarks>
    private static void ReadFilePacket(PdfDictionary? catalog, string?[] values, PdfDiagnostics diagnostics)
    {
        try
        {
            if (catalog.Get(PdfName.Metadata) is not PdfStream stream)
            {
                return;
            }

            var decoding = new PdfDiagnostics();
            var start = decoding.GetMark();
            var bytes = PdfFilterPipeline.Decode(stream, decoding, out var leftEncoded, out var cutByGuard);
            var refused = leftEncoded || cutByGuard || Faulted(decoding);
            KeepGuardReports(decoding, start, diagnostics);

            if (refused || XmpPacketReader.Read(bytes.Span, out _) is not { } packet)
            {
                return;
            }

            foreach (var property in XmpPropertyInfo.All)
            {
                values[(int)property.Property] = packet.ValueOf(property.Property);
            }
        }
        catch (PdfLimitExceededException)
        {
            // The packet reads as none.
        }
    }

    /// <summary>
    /// Moves into <paramref name="diagnostics"/>, the save's, the reports of the guards a decoding of a packet reached —
    /// each under its <c>limit.*</c> code, naming the <see cref="PdfReaderLimits"/> property that lifts it (invariant 12) —,
    /// and drops the rest of what it met: the save says what it does with a packet that does not decode whole.
    /// </summary>
    private static void KeepGuardReports(PdfDiagnostics decoding, PdfDiagnosticsMark start, PdfDiagnostics diagnostics) =>
        decoding.MoveTo(
            diagnostics,
            start,
            0,
            static (diagnostic, _) => diagnostic.Code.IsLimit,
            static (code, _) => code.IsLimit);

    /// <summary>
    /// Whether decoding reported a fault in the data — a warning or worse —, not a repair of data that decoded whole, such as
    /// a Flate stream with no checksum.
    /// </summary>
    private static bool Faulted(PdfDiagnostics decoding)
    {
        foreach (var diagnostic in decoding)
        {
            if (diagnostic.Severity >= PdfDiagnosticSeverity.Warning)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports a packet that does not parse, which leaves the dictionary as it is.</summary>
    public static void ReportUnread(PdfDictionary? info, bool pdf20, string reason, PdfDiagnostics diagnostics)
    {
        var keys = new List<string>();

        foreach (var property in XmpPropertyInfo.All)
        {
            if (info?.ContainsKey(property.Key) == true && (!pdf20 || !property.StaysInInfo))
            {
                keys.Add($"/{property.Key.Value}");
            }
        }

        if (keys.Count == 0 && pdf20)
        {
            return;
        }

        diagnostics.Warn(
            PdfDiagnosticCode.WriteMetadataNotMoved,
            pdf20
                ? $"The packet of the catalog's /Metadata cannot be added to — {reason} —: /Info keeps {string.Join(", ", keys)}, which PDF 2.0 deprecates, rather than lose them."
                : $"The packet of the catalog's /Metadata cannot be added to — {reason} —: the edited metadata was not brought in step with the other form.");
    }

    /// <summary>The value an entry of the dictionary holds, as its XMP property would: text, a name's text, a date.</summary>
    private static bool TryReadInfo(XmpPropertyInfo property, PdfObject value, out string text, out MetadataDate date)
    {
        date = default;
        text = string.Empty;

        switch (property.Property, value)
        {
            case (XmpProperty.Trapped, PdfName { Value: "True" or "False" or "Unknown" } name):
                text = name.Value;
                return true;
            case (XmpProperty.Trapped, PdfBoolean boolean):
                // PDF 1.3 wrote /Trapped as a boolean.
                text = boolean.Value ? "True" : "False";
                return true;
            case (XmpProperty.Trapped, _):
                return false;
            case (_, PdfString pdfString) when property.Form == XmpValueForm.Date:
                text = pdfString.ToText();
                return MetadataDate.TryParsePdf(text, out date);
            case (_, PdfString pdfString):
                text = pdfString.ToText();
                return XmpPacketWriter.IsRepresentable(text);
            default:
                return false;
        }
    }

    /// <summary>The value the dictionary is given for an XMP property's <paramref name="text"/>, or null when it holds none of its kind.</summary>
    private static PdfObject? InfoValue(XmpPropertyInfo property, string text) => property.Property switch
    {
        XmpProperty.Trapped => text.Trim() is "True" or "False" or "Unknown" ? PdfName.Get(text.Trim()) : null,
        _ when property.Form == XmpValueForm.Date => MetadataDate.TryParseXmp(text.Trim(), out var date) ? PdfString.FromText(date.ToPdf()) : null,
        // XML holds no lone surrogate — the packet's decoder throws on one, the reader refuses a reference to one —, which
        // FromText would refuse.
        _ => PdfString.FromText(text),
    };

    /// <summary>The settling of each entry, and what it leaves to write.</summary>
    private sealed class State(bool pdf20, bool infoTouched, bool xmpTouched, PdfDictionary? info, string?[] fileValues, bool[] fileHeld, string?[] filePacketValues, XmpPacket? packet)
    {
        private readonly List<XmpEdit> _added = [];
        private readonly List<XmpSpan> _removed = [];
        private readonly Dictionary<PdfName, PdfObject?> _infoChanges = [];
        private readonly List<string> _moved = [];
        private readonly List<string> _emptied = [];
        private readonly List<string> _superseded = [];
        private readonly List<string> _synchronized = [];
        private readonly List<string> _notMoved = [];
        private readonly List<string> _conflicts = [];

        /// <summary>
        /// Gets, for a document made of parts, whether the caller's packet changed each property, told from the whole
        /// property (<see cref="HeldAlike"/>); null for a document's save, which compares the value of each.
        /// </summary>
        public bool[]? PacketChanged { get; init; }

        public void Settle(XmpPropertyInfo property)
        {
            var key = $"/{property.Key.Value}";
            var raw = info.Get(property.Key);
            var inInfo = raw is not null && raw is not PdfNull;
            var readable = TryReadInfo(property, raw ?? PdfNull.Instance, out var infoText, out var infoDate);

            if (inInfo && !readable)
            {
                // An entry that holds no value of its kind, or text XML cannot hold, stays where it is.
                _notMoved.Add(key);
                return;
            }

            // An empty value of the packet — an empty item, array or element — carries nothing, as an empty text of /Info does:
            // the packet is read as lacking the property, which /Info's value fills, its place replaced.
            var xmpText = packet?.ValueOf(property.Property);
            var inXmp = packet?.Has(property.Property) == true && xmpText is not "";
            var xmpDate = default(MetadataDate);
            var xmpReadable = xmpText is not null && (property.Form != XmpValueForm.Date || MetadataDate.TryParseXmp(xmpText.Trim(), out xmpDate));
            var equal = inInfo && xmpReadable && property.Form switch
            {
                XmpValueForm.Date => infoDate.SameMoment(xmpDate),
                _ when property.Property == XmpProperty.Trapped => infoText == xmpText!.Trim(),
                _ => infoText == xmpText,
            };
            var drop = pdf20 && !property.StaysInInfo;

            // An empty text carries nothing, which XMP readers read as no value: it is never added to the packet.
            var empty = inInfo && infoText.Length == 0 && property.Form != XmpValueForm.Date;

            // The caller changed this entry of /Info: its value is not the one the file held — a date naming another moment,
            // however written —, or they removed one the file held with a value.
            var fileValue = fileValues[(int)property.Property];
            var changed = infoTouched && (!inInfo
                ? fileHeld[(int)property.Property]
                : property.Form == XmpValueForm.Date && fileValue is not null && MetadataDate.TryParsePdf(fileValue, out var fileDate)
                    ? !infoDate.SameMoment(fileDate)
                    : fileValue != infoText);

            // The caller changed this property of the packet: it holds a value other than the file's packet held — for a
            // document made of parts, any text the base part's packet does not hold alike. A property taken out of the
            // packet is no change that leads: a caller who writes a new packet rarely means to drop the title, which /Info
            // gives the packet again.
            var xmpChanged = xmpTouched && (PacketChanged?[(int)property.Property] ?? (inXmp && filePacketValues[(int)property.Property] != xmpText));

            // An empty value leads nothing, changed or not: /Info's value takes its place below, the packet's other
            // languages kept, unless an assembly's information replaces a property the caller's packet left alone, and its
            // other places, which XMP does not admit, taken out with it.
            if (inInfo && xmpChanged && inXmp)
            {
                // The caller changed this property of the packet: the dictionary takes its value — XMP leading where the caller
                // changed the entry in both forms, a difference between their two edits reported.
                if (!equal)
                {
                    // A property rewritten into a form the library does not read holds no value /Info can take: the two
                    // forms disagree, which is said, as where the caller changed the entry in both — emptied included. An
                    // empty entry the caller left, which holds no value, is no disagreement, as where neither form changed.
                    if (!xmpReadable && !(empty && !changed))
                    {
                        _conflicts.Add($"{key} differs from {property.QualifiedName}, held in a form the library does not read");
                    }
                    else if (changed)
                    {
                        _conflicts.Add($"{key} differs from {property.QualifiedName}, both changed");
                    }

                    SetInfoFromXmp(property, key, xmpReadable ? xmpText : null, drop);
                }

                // In 2.0, the dictionary's value the packet's superseded is no value carried.
                Drop(property, key, drop, empty ? _emptied : equal ? _moved : _superseded);
                return;
            }

            if (inInfo && (changed || !inXmp))
            {
                // The packet takes the dictionary's value: it lacks it, or the caller changed this entry over a packet left alone. An empty
                // text the caller set — one the file's /Info did not hold — clears the packet's value, as it is how a caller
                // clears an entry; one carried over from the file changes nothing.
                var cleared = empty && changed;
                var spans = !empty || cleared ? packet?.SpansOf(property.Property) ?? [] : [];

                // Text the packet holds past an empty value is cleared with it. Where the caller's packet is what gave
                // that text, the two edits disagree, and the packet leads, as over an entry left out.
                var clearsText = cleared && packet is not null && HoldsText(packet, property.Property);

                if (clearsText && xmpChanged)
                {
                    _conflicts.Add($"{key} cleared, {property.QualifiedName} changed");
                    Drop(property, key, drop, _emptied);
                    return;
                }

                // An assembly's information replaces the base part's whole, translations included, but for a property the
                // caller's own packet changed.
                var whole = PacketChanged is not null && infoTouched && !xmpChanged;
                var replacesText = whole && !empty && packet is not null
                    && (spans.Count > 1 || packet.OtherLanguagesOf(property.Property).Count > 0
                        || (property.Form == XmpValueForm.LanguageAlternative && packet.ItemCountOf(property.Property) > 1));

                if ((!equal || clearsText || replacesText) && (!empty || spans.Count > 0))
                {
                    foreach (var span in spans)
                    {
                        _removed.Add(span);
                    }

                    if (!empty)
                    {
                        _added.Add(new(property, property.Form == XmpValueForm.Date ? infoDate.ToXmp() : infoText, whole));
                    }

                    if (!pdf20 || property.StaysInInfo || changed)
                    {
                        _synchronized.Add(empty ? $"{property.QualifiedName} cleared as {key} is" : $"{key} to {property.QualifiedName}");
                    }
                }

                Drop(property, key, drop, empty ? _emptied : _moved);
                return;
            }

            if (inInfo)
            {
                // The packet holds the property, and wins: an empty text, which holds no value, is no conflict. In 2.0, the
                // dictionary's value the packet's superseded is no value carried.
                if (!equal)
                {
                    if (!empty)
                    {
                        _conflicts.Add(xmpReadable
                            ? $"{key} differs from {property.QualifiedName}"
                            : $"{key} differs from {property.QualifiedName}, held in a form the library does not read");
                    }

                    SetInfoFromXmp(property, key, xmpReadable ? xmpText : null, drop);
                }

                Drop(property, key, drop, empty ? _emptied : equal ? _moved : _superseded);
                return;
            }

            if (changed && xmpChanged)
            {
                // The caller removed the entry from /Info and changed the property in the packet: the packet's value is kept —
                // and given to /Info in 1.7 below. Two edits that disagree, but for a deprecated entry removed in 2.0, which
                // the save removes anyway.
                if (!pdf20 || property.StaysInInfo)
                {
                    _conflicts.Add($"{key} removed, {property.QualifiedName} changed");
                }
            }
            else if (changed)
            {
                // The caller removed the entry the file held: the packet's value is taken out too (#643).
                var spans = packet?.SpansOf(property.Property) ?? [];

                foreach (var span in spans)
                {
                    _removed.Add(span);
                }

                if (spans.Count > 0)
                {
                    _synchronized.Add($"{property.QualifiedName} removed as {key} is");
                }

                return;
            }

            if (inXmp && xmpReadable && !pdf20)
            {
                // In 1.7 output, the dictionary lacks the entry the packet holds: it is given it.
                SetInfoFromXmp(property, key, xmpText, drop: false);
            }
        }

        private void Drop(XmpPropertyInfo property, string key, bool drop, List<string> into)
        {
            if (drop)
            {
                _infoChanges[property.Key] = null;
                into.Add(key);
            }
        }

        private void SetInfoFromXmp(XmpPropertyInfo property, string key, string? text, bool drop)
        {
            if (drop || text is null)
            {
                return;
            }

            if (InfoValue(property, text) is { } value)
            {
                _infoChanges[property.Key] = value;
                _synchronized.Add($"{property.QualifiedName} to {key}");
            }
            else
            {
                _notMoved.Add(property.QualifiedName);
            }
        }

        public MetadataPlan Finish(PdfStream? stream, PdfObject? metadataEntry, PdfDiagnostics diagnostics)
        {
            var settled = Settled(diagnostics);
            var unwritten = new HashSet<int>(SeededComparer.Instance);

            foreach (var (key, _) in _infoChanges)
            {
                if (info.GetRaw(key) is PdfReference value)
                {
                    _ = unwritten.Add(value.Id.Number);
                }
            }

            if (!settled.EditsPacket)
            {
                return settled.InfoReplaced ? new MetadataPlan(true, settled.Info, unwritten) : MetadataPlan.None;
            }

            var bytes = packet is null ? XmpPacketWriter.Create(settled.Added) : XmpPacketWriter.Edit(packet, settled.Removed, settled.Added);
            var target = stream is not null && metadataEntry is PdfReference reference ? reference.Target() : default;

            if (stream?.Dictionary.GetRaw(PdfName.Length) is PdfReference length)
            {
                _ = unwritten.Add(length.Id.Number);
            }

            return new MetadataPlan(settled.InfoReplaced, settled.Info, unwritten, Written(bytes, stream), target);
        }

        /// <summary>
        /// Reports what the settling did into <paramref name="diagnostics"/>, and gives what it leaves to write: the
        /// dictionary, where an entry changed — null where it is left with nothing —, and the packet's edits.
        /// </summary>
        public MetadataSettlement Settled(PdfDiagnostics diagnostics)
        {
            Report(diagnostics);

            var infoReplaced = _infoChanges.Count > 0;
            PdfDictionary? newInfo = null;

            if (infoReplaced)
            {
                newInfo = new PdfDictionary();

                if (info is not null)
                {
                    foreach (var (key, value) in info)
                    {
                        if (!_infoChanges.ContainsKey(key))
                        {
                            newInfo.Set(key, value);
                        }
                    }
                }

                foreach (var (key, value) in _infoChanges)
                {
                    if (value is not null)
                    {
                        newInfo.Set(key, value);
                    }
                }

                // A dictionary left with nothing is no dictionary to write: PDF 2.0 needs none.
                newInfo = newInfo.Count > 0 ? newInfo : null;
            }

            _added.Sort(static (left, right) => left.Property.Property.CompareTo(right.Property.Property));
            return new MetadataSettlement(infoReplaced, newInfo, _removed, _added);
        }

        private void Report(PdfDiagnostics diagnostics)
        {
            if (_superseded.Count > 0)
            {
                diagnostics.Add(
                    PdfDiagnosticSeverity.Information,
                    PdfDiagnosticCode.WriteMetadataMovedToXmp,
                    _superseded.Count == 1
                        ? $"PDF 2.0 deprecates {List(_superseded)} in /Info: the packet's value superseded it, and it was removed from /Info."
                        : $"PDF 2.0 deprecates {List(_superseded)} in /Info: the packet's values superseded them, and they were removed from /Info.");
            }

            if (_emptied.Count > 0)
            {
                diagnostics.Add(
                    PdfDiagnosticSeverity.Information,
                    PdfDiagnosticCode.WriteMetadataMovedToXmp,
                    $"PDF 2.0 deprecates {List(_emptied)} in /Info, which {(_emptied.Count == 1 ? "holds" : "hold")} an empty text, which carries nothing: {(_emptied.Count == 1 ? "it was" : "they were")} removed from /Info.");
            }

            if (_moved.Count > 0)
            {
                diagnostics.Add(
                    PdfDiagnosticSeverity.Information,
                    PdfDiagnosticCode.WriteMetadataMovedToXmp,
                    $"PDF 2.0 deprecates {List(_moved)} in /Info: {(_moved.Count == 1 ? "it was" : "they were")} carried into the XMP metadata, and removed from /Info.");
            }

            foreach (var conflict in _conflicts)
            {
                diagnostics.Warn(
                    PdfDiagnosticCode.WriteMetadataConflict,
                    $"{conflict}: the XMP metadata, which is authoritative, was kept{(pdf20 ? string.Empty : ", and /Info given its value where it could hold it")}.");
            }

            if (_synchronized.Count > 0)
            {
                diagnostics.Add(
                    PdfDiagnosticSeverity.Information,
                    PdfDiagnosticCode.WriteMetadataSynchronized,
                    $"The metadata was brought in step with the other form: {List(_synchronized)}.");
            }

            if (_notMoved.Count > 0)
            {
                diagnostics.Warn(
                    PdfDiagnosticCode.WriteMetadataNotMoved,
                    $"{List(_notMoved)} {(_notMoved.Count == 1 ? "holds" : "hold")} no value of {(_notMoved.Count == 1 ? "its" : "their")} kind, or text XML cannot hold: {(_notMoved.Count == 1 ? "it was" : "they were")} left where {(_notMoved.Count == 1 ? "it stands" : "they stand")}.");
            }
        }

        private static string List(List<string> items) => items.Count switch
        {
            1 => items[0],
            _ => string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", items.GetRange(0, items.Count - 1))} and {items[^1]}"),
        };
    }
}
