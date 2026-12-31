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
    internal ValidationProfile(string name, int version, IReadOnlyList<PdfValidationRuleId> ruleIds, IReadOnlyList<PdfValidationRuleId> contentRuleIds, object? ruleSet = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentNullException.ThrowIfNull(ruleIds);
        ArgumentNullException.ThrowIfNull(contentRuleIds);

        var distinct = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ruleIds)
        {
            if (!distinct.Add(id.Value))
            {
                throw new ArgumentException($"The rule '{id}' appears twice in the profile '{name}'.", nameof(ruleIds));
            }
        }

        Name = name;
        Version = version;
        RuleIds = new ReadOnlyCollection<PdfValidationRuleId>([.. ruleIds]);
        ContentRuleIds = new ReadOnlyCollection<PdfValidationRuleId>([.. contentRuleIds]);
        RuleSet = ruleSet;
    }

    /// <summary>
    /// Gets the structural profile: the rules that hold for any PDF, whatever it claims to conform to.
    /// </summary>
    public static ValidationProfile Structural { get; } = new(
        "structural",
        1,
        [
            PdfValidationRuleId.FileHeaderMissing,
            PdfValidationRuleId.FileHeaderOffset,
            PdfValidationRuleId.FileHeaderVersionInvalid,
            PdfValidationRuleId.FileEofMissing,
            PdfValidationRuleId.FileStartXRefMissing,
            PdfValidationRuleId.FileStartXRefWrong,
            PdfValidationRuleId.FileTrailerMissing,
            PdfValidationRuleId.FileTrailerMalformed,
            PdfValidationRuleId.FileRootInvalid,
            PdfValidationRuleId.FileRootDirect,
            PdfValidationRuleId.FileSizeWrong,
            PdfValidationRuleId.FileTrailerValueWrong,
            PdfValidationRuleId.XRefSectionMalformed,
            PdfValidationRuleId.XRefEntryTypeReserved,
            PdfValidationRuleId.XRefSectionNotFound,
            PdfValidationRuleId.XRefSectionShifted,
            PdfValidationRuleId.XRefSectionUnconfirmed,
            PdfValidationRuleId.XRefSubsectionMissing,
            PdfValidationRuleId.XRefEntryWidthWrong,
            PdfValidationRuleId.XRefChainLoop,
            PdfValidationRuleId.XRefChainEmpty,
            PdfValidationRuleId.XRefHybridStreamWrong,
            PdfValidationRuleId.XRefHybridStreamStale,
            PdfValidationRuleId.XRefEntryBroken,
            PdfValidationRuleId.XRefEntryShifted,
            PdfValidationRuleId.XRefEntryUnconfirmed,
            PdfValidationRuleId.XRefGenerationMismatch,
            PdfValidationRuleId.XRefObjectStreamCircular,
            PdfValidationRuleId.XRefObjectStreamBroken,
            PdfValidationRuleId.XRefObjectStreamValueWrong,
            PdfValidationRuleId.XRefOffsetImprecise,
            PdfValidationRuleId.XRefObjectPastSize,
            PdfValidationRuleId.XRefCheckedInPart,
            PdfValidationRuleId.ObjectReferenceMissing,
            PdfValidationRuleId.ObjectReferenceChainUnresolved,
            PdfValidationRuleId.ObjectEndObjMissing,
            PdfValidationRuleId.ObjectNameNullCharacter,
            PdfValidationRuleId.ObjectKeyMissing,
            PdfValidationRuleId.ObjectValueTypeWrong,
            PdfValidationRuleId.ObjectTypeValueWrong,
            PdfValidationRuleId.ObjectKeyDeprecated,
            PdfValidationRuleId.PageTreeCycle,
            PdfValidationRuleId.PageTreeNodeRepeated,
            PdfValidationRuleId.PageTreeKidsMissing,
            PdfValidationRuleId.PageTreeKidInvalid,
            PdfValidationRuleId.PageTreeCountMismatch,
            PdfValidationRuleId.PageTreeParentWrong,
            PdfValidationRuleId.PageTreeMediaBoxInvalid,
            PdfValidationRuleId.PageTreeResourcesMissing,
            PdfValidationRuleId.PageTreePageOrphaned,
            PdfValidationRuleId.StreamLengthWrong,
            PdfValidationRuleId.StreamEndStreamMissing,
            PdfValidationRuleId.StreamEndUnconfirmed,
            PdfValidationRuleId.StreamKeywordEolWrong,
            PdfValidationRuleId.StreamDecodeParmsMismatch,
            PdfValidationRuleId.StreamImageEntryWrong,
            PdfValidationRuleId.StreamDataLost,
            PdfValidationRuleId.StreamDataMalformed,
            PdfValidationRuleId.StreamCheckedInPart,
            PdfValidationRuleId.AnnotationWidgetFieldMissing,
            PdfValidationRuleId.LayerGroupUndeclared,
            PdfValidationRuleId.LayerConfigurationUnknownGroup,
            PdfValidationRuleId.LayerGroupUnused,
            PdfValidationRuleId.AnnotationReplyCycle,
            PdfValidationRuleId.AnnotationPopupParentMismatch,
            PdfValidationRuleId.DestinationTargetInvalid,
            PdfValidationRuleId.DestinationNameUnresolved,
            PdfValidationRuleId.MetadataIdMissing,
            PdfValidationRuleId.MetadataIdInvalid,
            PdfValidationRuleId.MetadataDateMalformed,
            PdfValidationRuleId.SecurityEncryptionInvalid,
            PdfValidationRuleId.SecurityEncryptionIncoherent,
            PdfValidationRuleId.SecurityPermissionsInvalid,
            PdfValidationRuleId.SecurityHandlerUnknown,
            PdfValidationRuleId.FontSubtypeInvalid,
            PdfValidationRuleId.FontMetricsMissing,
            PdfValidationRuleId.FontWidthsMismatch,
            PdfValidationRuleId.FontDescriptorMismatch,
            PdfValidationRuleId.FontEncodingInvalid,
            PdfValidationRuleId.FontNotEmbedded,
            PdfValidationRuleId.FontUnicodeUnmapped,
            PdfValidationRuleId.SignatureByteRangeMalformed,
            PdfValidationRuleId.SignatureGapNotContents,
            PdfValidationRuleId.SignatureRevisionPartiallyCovered,
            PdfValidationRuleId.SignatureDictionaryInObjectStream,
            PdfValidationRuleId.SignatureUnsignedPlaceholder,
            PdfValidationRuleId.SignaturePermissionsMalformed,
            PdfValidationRuleId.SignatureForbiddenChange,
            PdfValidationRuleId.SignatureUnexplainedChange,
            PdfValidationRuleId.SignatureCheckedInPart,
        ],
        [
            PdfValidationRuleId.StreamDataLost,
            PdfValidationRuleId.StreamDataMalformed,
            PdfValidationRuleId.StreamCheckedInPart,
            PdfValidationRuleId.SignatureForbiddenChange,
            PdfValidationRuleId.SignatureUnexplainedChange,
            PdfValidationRuleId.SignatureCheckedInPart,
        ]);

    /// <summary>Gets the profile's name, as reports carry it.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the profile's version. A stable release that changes what the profile reports increments it;
    /// previews do not.
    /// </summary>
    public int Version { get; }

    /// <summary>Gets the identifiers of the rules the profile runs, in the order it runs them.</summary>
    public IReadOnlyList<PdfValidationRuleId> RuleIds { get; }

    /// <summary>
    /// Gets the identifiers of the profile's content rules, in the order it runs them: those that decode stream data, which
    /// <see cref="PdfValidatorOptions.IncludeContentRules"/> leaves out (ADR 57). The structural profile's are
    /// <c>stream.data-lost</c>, <c>stream.data-malformed</c> and <c>stream.checked-in-part</c>, which decode every reachable
    /// stream, and <c>signature.forbidden-change</c> and <c>signature.unexplained-change</c>, whose classification decodes a
    /// stream a later revision rewrites under the same filters, with <c>signature.checked-in-part</c>, which says what they
    /// left.
    /// </summary>
    public IReadOnlyList<PdfValidationRuleId> ContentRuleIds { get; }

    /// <summary>
    /// Gets the rules themselves, which only the validator reads, or null where the validator knows them by the profile.
    /// </summary>
    internal object? RuleSet { get; }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name} {Version}");
}
