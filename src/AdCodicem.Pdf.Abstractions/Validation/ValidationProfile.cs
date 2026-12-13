using System.Collections.ObjectModel;
using System.Globalization;

namespace AdCodicem.Pdf.Validation;

/// <summary>An ordered set of validation rules, with a name and a version.</summary>
/// <remarks>
/// The library provides the profiles; callers cannot yet assemble their own, nor write rules. The
/// <see cref="Structural"/> profile holds for any PDF, whatever it claims to conform to; the PDF/A and PDF/UA
/// profiles arrive with the <c>AdCodicem.Pdf.Conformance</c> package. A profile describes its rules by their identifiers:
/// the rules themselves are the validator's, in <c>AdCodicem.Pdf</c> (ADR 64).
/// </remarks>
public sealed class ValidationProfile
{
    /// <summary>Initializes a profile.</summary>
    /// <param name="name">The profile's name.</param>
    /// <param name="version">The profile's version, one or more.</param>
    /// <param name="ruleIds">The identifiers of its rules, in the order they run, each once.</param>
    /// <param name="contentRuleIds">The identifiers of those that decode stream data, in the same order.</param>
    /// <param name="ruleSet">
    /// The rules themselves, which the validator reads, or null for a profile whose rules the validator knows by the
    /// profile itself.
    /// </param>
    internal ValidationProfile(string name, int version, IReadOnlyList<string> ruleIds, IReadOnlyList<string> contentRuleIds, object? ruleSet = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentNullException.ThrowIfNull(ruleIds);
        ArgumentNullException.ThrowIfNull(contentRuleIds);

        var distinct = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ruleIds)
        {
            if (!distinct.Add(id))
            {
                throw new ArgumentException($"The rule '{id}' appears twice in the profile '{name}'.", nameof(ruleIds));
            }
        }

        Name = name;
        Version = version;
        RuleIds = new ReadOnlyCollection<string>([.. ruleIds]);
        ContentRuleIds = new ReadOnlyCollection<string>([.. contentRuleIds]);
        RuleSet = ruleSet;
    }

    /// <summary>
    /// Gets the structural profile: the rules that hold for any PDF, whatever it claims to conform to.
    /// </summary>
    public static ValidationProfile Structural { get; } = new(
        "structural",
        1,
        [
            PdfValidationRuleIds.FileHeaderMissing,
            PdfValidationRuleIds.FileHeaderOffset,
            PdfValidationRuleIds.FileHeaderVersionInvalid,
            PdfValidationRuleIds.FileEofMissing,
            PdfValidationRuleIds.FileStartXRefMissing,
            PdfValidationRuleIds.FileStartXRefWrong,
            PdfValidationRuleIds.FileTrailerMissing,
            PdfValidationRuleIds.FileTrailerMalformed,
            PdfValidationRuleIds.FileRootInvalid,
            PdfValidationRuleIds.FileRootDirect,
            PdfValidationRuleIds.FileSizeWrong,
            PdfValidationRuleIds.FileTrailerValueWrong,
            PdfValidationRuleIds.XRefSectionMalformed,
            PdfValidationRuleIds.XRefEntryTypeReserved,
            PdfValidationRuleIds.XRefSectionNotFound,
            PdfValidationRuleIds.XRefSectionShifted,
            PdfValidationRuleIds.XRefSectionUnconfirmed,
            PdfValidationRuleIds.XRefSubsectionMissing,
            PdfValidationRuleIds.XRefEntryWidthWrong,
            PdfValidationRuleIds.XRefChainLoop,
            PdfValidationRuleIds.XRefChainEmpty,
            PdfValidationRuleIds.XRefHybridStreamWrong,
            PdfValidationRuleIds.XRefHybridStreamStale,
            PdfValidationRuleIds.XRefEntryBroken,
            PdfValidationRuleIds.XRefEntryShifted,
            PdfValidationRuleIds.XRefEntryUnconfirmed,
            PdfValidationRuleIds.XRefGenerationMismatch,
            PdfValidationRuleIds.XRefObjectStreamCircular,
            PdfValidationRuleIds.XRefObjectStreamBroken,
            PdfValidationRuleIds.XRefObjectStreamValueWrong,
            PdfValidationRuleIds.XRefOffsetImprecise,
            PdfValidationRuleIds.XRefObjectPastSize,
            PdfValidationRuleIds.XRefCheckedInPart,
            PdfValidationRuleIds.ObjectReferenceMissing,
            PdfValidationRuleIds.ObjectReferenceChainUnresolved,
            PdfValidationRuleIds.ObjectEndObjMissing,
            PdfValidationRuleIds.ObjectNameNullCharacter,
            PdfValidationRuleIds.ObjectKeyMissing,
            PdfValidationRuleIds.ObjectValueTypeWrong,
            PdfValidationRuleIds.ObjectTypeValueWrong,
            PdfValidationRuleIds.ObjectKeyDeprecated,
            PdfValidationRuleIds.PageTreeCycle,
            PdfValidationRuleIds.PageTreeNodeRepeated,
            PdfValidationRuleIds.PageTreeKidsMissing,
            PdfValidationRuleIds.PageTreeKidInvalid,
            PdfValidationRuleIds.PageTreeCountMismatch,
            PdfValidationRuleIds.PageTreeParentWrong,
            PdfValidationRuleIds.PageTreeMediaBoxInvalid,
            PdfValidationRuleIds.PageTreeResourcesMissing,
            PdfValidationRuleIds.PageTreePageOrphaned,
            PdfValidationRuleIds.StreamLengthWrong,
            PdfValidationRuleIds.StreamEndStreamMissing,
            PdfValidationRuleIds.StreamEndUnconfirmed,
            PdfValidationRuleIds.StreamKeywordEolWrong,
            PdfValidationRuleIds.StreamDecodeParmsMismatch,
            PdfValidationRuleIds.StreamImageEntryWrong,
            PdfValidationRuleIds.StreamDataLost,
            PdfValidationRuleIds.StreamDataMalformed,
            PdfValidationRuleIds.StreamCheckedInPart,
            PdfValidationRuleIds.AnnotationWidgetFieldMissing,
            PdfValidationRuleIds.DestinationTargetInvalid,
            PdfValidationRuleIds.DestinationNameUnresolved,
            PdfValidationRuleIds.MetadataIdMissing,
            PdfValidationRuleIds.MetadataIdInvalid,
            PdfValidationRuleIds.MetadataDateMalformed,
            PdfValidationRuleIds.SecurityEncryptionInvalid,
            PdfValidationRuleIds.SecurityEncryptionIncoherent,
            PdfValidationRuleIds.SecurityPermissionsInvalid,
            PdfValidationRuleIds.SecurityHandlerUnknown,
            PdfValidationRuleIds.FontSubtypeInvalid,
            PdfValidationRuleIds.FontMetricsMissing,
            PdfValidationRuleIds.FontWidthsMismatch,
            PdfValidationRuleIds.FontDescriptorMismatch,
            PdfValidationRuleIds.FontEncodingInvalid,
            PdfValidationRuleIds.FontNotEmbedded,
            PdfValidationRuleIds.FontUnicodeUnmapped,
            PdfValidationRuleIds.SignatureByteRangeMalformed,
            PdfValidationRuleIds.SignatureGapNotContents,
            PdfValidationRuleIds.SignatureRevisionPartiallyCovered,
            PdfValidationRuleIds.SignatureDictionaryInObjectStream,
            PdfValidationRuleIds.SignatureUnsignedPlaceholder,
            PdfValidationRuleIds.SignaturePermissionsMalformed,
            PdfValidationRuleIds.SignatureForbiddenChange,
            PdfValidationRuleIds.SignatureUnexplainedChange,
            PdfValidationRuleIds.SignatureCheckedInPart,
        ],
        [
            PdfValidationRuleIds.StreamDataLost,
            PdfValidationRuleIds.StreamDataMalformed,
            PdfValidationRuleIds.StreamCheckedInPart,
            PdfValidationRuleIds.SignatureForbiddenChange,
            PdfValidationRuleIds.SignatureUnexplainedChange,
            PdfValidationRuleIds.SignatureCheckedInPart,
        ]);

    /// <summary>Gets the profile's name, as reports carry it.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the profile's version. A stable release that changes what the profile reports increments it;
    /// previews do not.
    /// </summary>
    public int Version { get; }

    /// <summary>Gets the identifiers of the rules the profile runs, in the order it runs them.</summary>
    public IReadOnlyList<string> RuleIds { get; }

    /// <summary>
    /// Gets the identifiers of the profile's content rules, in the order it runs them: those that decode stream data, which
    /// <see cref="PdfValidatorOptions.IncludeContentRules"/> leaves out (ADR 57). The structural profile's are
    /// <c>stream.data-lost</c>, <c>stream.data-malformed</c> and <c>stream.checked-in-part</c>, which decode every reachable
    /// stream, and <c>signature.forbidden-change</c> and <c>signature.unexplained-change</c>, whose classification decodes a
    /// stream a later revision rewrites under the same filters, with <c>signature.checked-in-part</c>, which says what they
    /// left.
    /// </summary>
    public IReadOnlyList<string> ContentRuleIds { get; }

    /// <summary>
    /// Gets the rules themselves, which only the validator reads, or null where the validator knows them by the profile.
    /// </summary>
    internal object? RuleSet { get; }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name} {Version}");
}
