using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SecurityEncryptionIncoherent"/>: the values the encryption dictionary gives, each one
/// ISO 32000 defines, agree with each other.
/// </summary>
/// <remarks>
/// <para>
/// Judged, each where its values are ones ISO 32000 defines (<see cref="EncryptionInvalidRule"/>): the standard security
/// handler's <c>/R</c> against <c>/V</c> (Table 21) — revision 2 for a <c>/V</c> below 2, revision 3 for a <c>/V</c> of 1 to
/// 3, revision 4 for a <c>/V</c> of 4, revisions 5 and 6 for a <c>/V</c> of 5, revision 7 for a <c>/V</c> of 6 (ISO/TS
/// 32003) —; a <c>/V</c> of 1, which encrypts with a 40-bit key, against a <c>/Length</c> other than 40 (Table 20); from a
/// <c>/V</c> of 4, each of <c>/StmF</c>, <c>/StrF</c> and <c>/EFF</c> against <c>/CF</c>: it names <c>/Identity</c> or a
/// crypt filter <c>/CF</c> gives (7.6.5); a crypt filter one of them names, against <c>/V</c>: <c>/AESV3</c> needs a
/// <c>/V</c> of 5 or more, whose 256-bit key it uses, and a <c>/V</c> of 5 or more uses <c>/None</c>, <c>/AESV3</c> or
/// <c>/AESV4</c>, not <c>/V2</c> or <c>/AESV2</c> (ISO 32000-2, Table 25); and, from revision 5, <c>/OE</c>, <c>/UE</c> and
/// <c>/Perms</c>, which that revision requires (ISO 32000-2, Table 21), present.
/// </para>
/// <para>
/// A reader that meets such values decrypts the document as one of them says, or not at all: the document reads as
/// written only once decrypted. The fault is the file's, and the structure reads all the same: a warning (ADR 45). One
/// finding per disagreement.
/// </para>
/// </remarks>
internal sealed class EncryptionIncoherentRule : IValidationRule
{
    private static readonly PdfName StmF = PdfName.Get("StmF");
    private static readonly PdfName StrF = PdfName.Get("StrF");
    private static readonly PdfName Eff = PdfName.Get("EFF");
    private static readonly PdfName Cfm = PdfName.Get("CFM");

    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SecurityEncryptionIncoherent;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        if (EncryptionDictionary.Find(context) is not { Dictionary: { } dictionary } encryption)
        {
            return;
        }

        var subject = encryption.Subject;
        var version = encryption.Version;

        if (encryption.Revision is { } revision && version is { } given && !Pairs(given, revision))
        {
            Report(context, encryption, Invariant($"{subject} gives /V {given} and /R {revision}, where /V {given} asks for {Revisions(given)} of the standard security handler."));
        }

        // Revision 2 is for a /V below 2 that sets none of the permissions revision 3 brings, bits 9 to 12 of /P (Table 21).
        if (encryption.Revision == 2 && encryption.Integer(EncryptionDictionary.P) is { } permissions and >= int.MinValue and <= uint.MaxValue &&
            (unchecked((uint)permissions) & 0xF00) != 0xF00)
        {
            Report(context, encryption, Invariant($"{subject} gives /R 2 and /P {permissions}, which clears some of bits 9 to 12: restrictions only revision 3 or later expresses (Table 21)."));
        }

        if (version == 1 && encryption.Integer(PdfName.Length) is { } length and not 40)
        {
            Report(context, encryption, Invariant($"{subject} gives /V 1, which encrypts with a 40-bit key, and /Length {length}."));
        }

        if (version >= 4)
        {
            var filters = encryption.Value(dictionary, EncryptionDictionary.CF) as PdfDictionary;

            foreach (var key in (ReadOnlySpan<PdfName>)[StmF, StrF, Eff])
            {
                CheckFilter(context, encryption, subject, key, filters, version.Value);
            }
        }

        if (encryption.Revision >= 5)
        {
            foreach (var key in (ReadOnlySpan<PdfName>)[PdfName.Get("OE"), PdfName.Get("UE"), PdfName.Get("Perms")])
            {
                if (encryption.Lacks(dictionary, key))
                {
                    Report(context, encryption, Invariant($"{subject} gives /R {encryption.Revision} and no {IO.FileQuote.Name(key)}, which that revision of the standard security handler requires."));
                }
            }
        }
    }

    /// <summary>
    /// Judges the crypt filter <paramref name="key"/> — <c>/StmF</c>, <c>/StrF</c> or <c>/EFF</c> — names against
    /// <paramref name="filters"/>, the dictionary's <c>/CF</c>, and the method of the one it names against <paramref name="version"/>.
    /// </summary>
    private void CheckFilter(ValidationContext context, EncryptionDictionary encryption, string subject, PdfName key, PdfDictionary? filters, long version)
    {
        if (encryption.Name(key) is not { } name || name.Value == "Identity")
        {
            return;
        }

        // A /CF a guard cut or left out may give the filter past the cut.
        if (filters is null && !encryption.Lacks(encryption.Dictionary!, EncryptionDictionary.CF))
        {
            return;
        }

        if (encryption.Value(filters, name) is not PdfDictionary filter)
        {
            Report(context, encryption, $"{subject} names the crypt filter {IO.FileQuote.Name(name)} under {IO.FileQuote.Name(key)}, which its /CF does not give.");
            return;
        }

        // A method ISO 32000 does not define is security.encryption-invalid's alone.
        if (encryption.Name(filter, Cfm) is not { } named || !EncryptionInvalidRule.IsMethod(named, encryption.Pdf20))
        {
            return;
        }

        var method = named.Value;
        var fits = method switch
        {
            "AESV4" => version >= 6,
            "AESV3" => version >= 5,
            "V2" or "AESV2" => version < 5,
            _ => true,
        };

        if (!fits)
        {
            Report(context, encryption, Invariant($"{subject} gives /V {version} and names under {IO.FileQuote.Name(key)} the crypt filter {IO.FileQuote.Name(name)}, whose method /{method} {Mismatch(method)}."));
        }
    }

    /// <summary>Says why a method does not fit the <c>/V</c> it is used under.</summary>
    private static string Mismatch(string method) => method switch
    {
        "AESV4" => "is ISO/TS 32003's, which a /V of 6 uses",
        "AESV3" => "uses a 256-bit key, which only a /V of 5 or more gives",
        _ => "a /V of 5 or more does not use",
    };

    private void Report(ValidationContext context, EncryptionDictionary encryption, string message)
    {
        // One finding per disagreement, as many as the dictionary names crypt filters: past the report's room, counted (#168).
        if (context.HasRoomFor(this))
        {
            context.Report(this, encryption.Location, message, "Write the encryption dictionary as ISO 32000 defines it, which only its writer can: the document is decrypted with it.");
        }
    }

    /// <summary>Determines whether revision <paramref name="revision"/> of the standard security handler goes with <c>/V</c> <paramref name="version"/> (Table 21).</summary>
    private static bool Pairs(long version, long revision) => revision switch
    {
        2 => version < 2,
        3 => version <= 3,
        4 => version == 4,
        5 or 6 => version == 5,
        _ => version == 6,
    };

    /// <summary>Names the revisions <c>/V</c> <paramref name="version"/> goes with.</summary>
    private static string Revisions(long version) => version switch
    {
        1 => "revision 2 or 3",
        2 or 3 => "revision 3",
        4 => "revision 4",
        5 => "revision 5 or 6",
        _ => "revision 7",
    };

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
