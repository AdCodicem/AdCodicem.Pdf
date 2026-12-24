namespace AdCodicem.Pdf.Diagnostics;

/// <summary>
/// The values of <see cref="PdfDiagnosticCode"/>'s named codes as constants, for a switch's labels and a test's attributes,
/// which take no value object. Each is documented on its named value.
/// </summary>
internal static class PdfDiagnosticCodes
{
    internal const string HeaderMissing = "header.missing";
    internal const string XRefRebuilt = "xref.rebuilt";
    internal const string XRefOffsetAdjusted = "xref.offset-adjusted";
    internal const string XRefSectionMissing = "xref.section-missing";
    internal const string XRefSectionUnreadable = "xref.section-unreadable";
    internal const string XRefSectionEmpty = "xref.section-empty";
    internal const string XRefChainCycle = "xref.chain-cycle";
    internal const string XRefHybridStreamLost = "xref.hybrid-stream-lost";
    internal const string XRefStreamPassedOver = "xref.stream-passed-over";
    internal const string XRefHybridStreamUnreached = "xref.hybrid-stream-unreached";
    internal const string XRefEntryOutOfRange = "xref.entry-out-of-range";
    internal const string XRefEntryReserved = "xref.entry-reserved";
    internal const string StreamLengthInvalid = "stream.length-invalid";
    internal const string StreamTruncated = "stream.truncated";
    internal const string StreamKeywordWhiteSpace = "stream.keyword-whitespace";
    internal const string StreamSelfReference = "stream.self-reference";
    internal const string ObjectStreamMemberMoved = "object-stream.member-moved";
    internal const string ObjectStreamMemberStream = "object-stream.member-stream";
    internal const string ObjectStreamUnreadable = "object-stream.unreadable";
    internal const string SyntaxUnexpectedToken = "syntax.unexpected-token";
    internal const string SyntaxTruncatedObject = "syntax.truncated-object";
    internal const string SyntaxNumberOutOfRange = "syntax.number-out-of-range";
    internal const string SyntaxHexStringInvalid = "syntax.hex-string-invalid";
    internal const string SyntaxNameEscapeInvalid = "syntax.name-escape-invalid";
    internal const string SyntaxKeyRepeated = "syntax.key-repeated";
    internal const string ObjectRedefined = "object.redefined";
    internal const string ObjectGenerationMismatch = "object.generation-mismatch";
    internal const string ObjectReferenceChainCut = "object.reference-chain-cut";
    internal const string ObjectNumberPastIndex = "object.number-past-index";
    internal const string TrailerRootRecovered = "trailer.root-recovered";
    internal const string TrailerEncryptInvalid = "trailer.encrypt-invalid";
    internal const string TrailerEncryptLate = "trailer.encrypt-late";
    internal const string FilterFailed = "filter.failed";
    internal const string FilterChecksumMismatch = "filter.checksum-mismatch";
    internal const string FilterUnsupported = "filter.unsupported";
    internal const string FilterNameAbbreviated = "filter.name-abbreviated";
    internal const string FilterParametersInvalid = "filter.parameters-invalid";
    internal const string LimitDecodedStream = "limit.decoded-stream";
    internal const string LimitStreamLength = "limit.stream-length";
    internal const string LimitObject = "limit.object";
    internal const string LimitXRefSectionLength = "limit.xref-section-length";
    internal const string LimitXRefSectionCount = "limit.xref-section-count";
    internal const string LimitTrailer = "limit.trailer";
    internal const string LimitIndexEntries = "limit.index-entries";
    internal const string LimitFilterChain = "limit.filter-chain";
    internal const string LimitRebuildReads = "limit.rebuild-reads";
    internal const string LimitObjectStreamDecodes = "limit.object-stream-decodes";
    internal const string LimitContentCheck = "limit.content-check";
    internal const string LimitSignatureClassification = "limit.signature-classification";
    internal const string LimitNestingDepth = "limit.nesting-depth";
    internal const string LimitNestedLoads = "limit.nested-loads";
    internal const string LimitPageLabel = "limit.page-label";
    internal const string LimitProfileDecode = "limit.profile-decode";
    internal const string LimitOutline = "limit.outline";
    internal const string LimitPortfolio = "limit.portfolio";
    internal const string LimitImagePieces = "limit.image-pieces";
    internal const string LimitSplitCatalog = "limit.split-catalog";
    internal const string LimitResourceSearch = "limit.resource-search";
    internal const string WriteCatalogVersionDropped = "write.catalog-version-dropped";
    internal const string WriteVersionRaised = "write.version-raised";
    internal const string WriteVersionUnknown = "write.version-unknown";
    internal const string WriteUnreferencedDropped = "write.unreferenced-dropped";
    internal const string WriteDanglingReference = "write.dangling-reference";
    internal const string WriteLinearizationDropped = "write.linearization-dropped";
    internal const string WriteSignatureInvalidated = "write.signature-invalidated";
    internal const string WriteMetadataMovedToXmp = "write.metadata-moved-to-xmp";
    internal const string WriteMetadataConflict = "write.metadata-conflict";
    internal const string WriteMetadataNotMoved = "write.metadata-not-moved";
    internal const string WriteMetadataSynchronized = "write.metadata-synchronized";
    internal const string WriteConformanceLost = "write.conformance-lost";
    internal const string WritePagesLost = "write.pages-lost";
    internal const string RevisionEndNotFound = "revision.end-not-found";
    internal const string RevisionTrailingBytes = "revision.trailing-bytes";
    internal const string RevisionUnattributedBytes = "revision.unattributed-bytes";
    internal const string PagesRepeatsCut = "pages.repeats-cut";
    internal const string AttachmentRelatedFilesIgnored = "attachment.related-files-ignored";
    internal const string AttachmentTreeEntriesIgnored = "attachment.tree-entries-ignored";
    internal const string NameTreeEntriesIgnored = "names.tree-entries-ignored";
    internal const string OutlineItemsIgnored = "outline.items-ignored";
}
