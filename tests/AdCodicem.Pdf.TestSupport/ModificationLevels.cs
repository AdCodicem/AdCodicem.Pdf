using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// The level pyHanko's default difference policy gives what follows a signature, in its names, as the library's classes
/// map to it (M04 slice 7): the expectation <c>build_corpus.py</c> records for each signature, set against our classification.
/// </summary>
public static class ModificationLevels
{
    /// <summary>
    /// Gives the level of <paramref name="changes"/>: <c>NONE</c> for a signature over the newest revision; otherwise
    /// <c>LTA_UPDATES</c> at least — pyHanko approves the cross-reference streams and object streams of any later revision at
    /// that level —, raised by each change's class: a fill or a signature to <c>FORM_FILLING</c>, an annotation to
    /// <c>ANNOTATIONS</c>, any other change to <c>OTHER</c>.
    /// </summary>
    public static string Of(PdfSignatureChanges changes, bool closesLast)
    {
        ArgumentNullException.ThrowIfNull(changes);

        if (closesLast)
        {
            return "NONE";
        }

        var level = 1;

        foreach (var change in changes.Changes)
        {
            level = Math.Max(level, change.Class switch
            {
                PdfChangeClass.FormFill or PdfChangeClass.NewSignature => 2,
                PdfChangeClass.Annotation => 3,
                PdfChangeClass.Other => 4,
                _ => 1,
            });
        }

        return level switch
        {
            1 => "LTA_UPDATES",
            2 => "FORM_FILLING",
            3 => "ANNOTATIONS",
            _ => "OTHER",
        };
    }

    /// <summary>
    /// Tells whether our classification agrees with pyHanko's <paramref name="level"/>: the same level, or, where pyHanko
    /// calls the changes suspicious — a change it cannot explain —, a forbidden change of ours, or one of class
    /// <see cref="PdfChangeClass.Other"/> where no permission forbids it.
    /// </summary>
    public static bool Agree(PdfSignatureChanges changes, bool closesLast, string level)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var ours = Of(changes, closesLast);
        return level == "SUSPICIOUS" ? changes.Verdict == PdfChangeVerdict.ForbiddenChanges || ours == "OTHER" : ours == level;
    }

    /// <summary>Describes <paramref name="changes"/> for an assertion's message: the verdict and every change but the unchanged ones.</summary>
    public static string Describe(PdfSignatureChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var listed = new List<string>();

        foreach (var change in changes.Changes)
        {
            if (change.Class != PdfChangeClass.Unchanged)
            {
                listed.Add(change.ToString());
            }
        }

        return $"{changes.Verdict} [{string.Join(", ", listed)}]";
    }
}
